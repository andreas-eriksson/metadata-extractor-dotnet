// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Text;
using MetadataExtractor.Formats.Exif.Makernotes;
using MetadataExtractor.IO;

namespace MetadataExtractor.Formats.Exif;

/// <summary>Tests for the serial numbers of maker notes, using small synthetic TIFF files.</summary>
public sealed class MakernoteSerialNumberTest
{
    [Theory]
    [InlineData("ABCDEFGH12345678", "(ABCDEFGH)12345678")]
    [InlineData("\u0001\u0002\u0003\u0004\u0005\u0006\u0007\u00080123456\u00ff", "0102030405060708303132333435 36ff")]
    public void ReadsRicohSerialNumber(string raw, string expected)
    {
        var serial = Latin1(raw);
        var bytes = Build(bigEndian: false, "RICOH", "Caplio", note: offset =>
        {
            // "Ricoh" header, then a big endian IFD with offsets relative to the note
            var w = new W(bigEndian: true);
            w.Bytes(Encoding.ASCII.GetBytes("Ricoh\0\0\0"));
            w.U16(1);
            w.Entry(0x0005, 7, 16, 8 + 2 + 12 + 4);
            w.U32(0);
            w.Bytes(serial);
            return w.ToArray();
        });

        var ricoh = Assert.Single(Read(bytes).OfType<RicohMakernoteDirectory>());
        Assert.Equal(expected.Replace(" ", ""), ricoh.GetDescription(RicohMakernoteDirectory.TagSerialNumber));
    }

    [Theory]
    [CombinatorialData]
    public void ReadsMotorolaSerialNumber(bool bigEndian)
    {
        var bytes = Build(bigEndian: false, "motorola", "XT1068", note: offset =>
        {
            var w = new W(bigEndian);
            w.Bytes(Encoding.ASCII.GetBytes("MOT\0"), new byte[4]);
            w.U16(1);
            w.Entry(0x5501, 2, 7, 8 + 2 + 12 + 4);
            w.U32(0);
            w.Bytes(Encoding.ASCII.GetBytes("ZY32ABC\0"));
            return w.ToArray();
        });

        var motorola = Assert.Single(Read(bytes).OfType<MotorolaMakernoteDirectory>());
        Assert.Equal("ZY32ABC", motorola.GetString(MotorolaMakernoteDirectory.TagSerialNumber));
    }

    [Fact]
    public void ReadsKodakType7SerialNumber()
    {
        var bytes = Build(bigEndian: false, "EASTMAN KODAK COMPANY", "CX7530", note: _ => Encoding.ASCII.GetBytes("KABCD12E3456 \0\0\0\0\0\0"));

        var kodak = Assert.Single(Read(bytes).OfType<KodakType7MakernoteDirectory>());
        Assert.Equal("KABCD12E3456", kodak.GetString(KodakType7MakernoteDirectory.TagSerialNumber));
    }

    [Fact]
    public void IgnoresKodakNoteWithoutSerialNumber()
    {
        var bytes = Build(bigEndian: false, "EASTMAN KODAK COMPANY", "CX7530", note: _ => Encoding.ASCII.GetBytes("nothing to see here at all"));

        Assert.Empty(Read(bytes).OfType<KodakType7MakernoteDirectory>());
    }

    [Fact]
    public void ReadsKodakKdcSerialNumber()
    {
        var bytes = Build(bigEndian: false, "EASTMAN KODAK COMPANY", "DCS Pro", note: null, kdcSerial: "KDC123456");

        var kdc = Assert.Single(Read(bytes).OfType<KodakKdcDirectory>());
        Assert.Equal("KDC123456", kdc.GetString(KodakKdcDirectory.TagSerialNumber));
    }

    [Theory]
    [CombinatorialData]
    public void ReadsSamsungSerialNumberWithOffsetsRelativeToNote(bool bigEndian)
    {
        var bytes = Build(bigEndian, "SAMSUNG", "EX2F", note: offset =>
        {
            var w = new W(bigEndian);
            w.U16(1);
            w.Entry(0xA002, 2, 11, 2 + 12 + 4);
            w.U32(0);
            w.Bytes(Encoding.ASCII.GetBytes("0B6A3CDE12\0"));
            return w.ToArray();
        });

        var samsung = Assert.Single(Read(bytes).OfType<SamsungType2MakernoteDirectory>());
        Assert.Equal("0B6A3CDE12", samsung.GetString(SamsungType2MakernoteDirectory.TagSerialNumber));
    }

    [Theory]
    [InlineData("Canon EOS 5D", "A12345B", "A12345B")]
    [InlineData("Canon EOS 5D Mark II", "ZZ_9876", "ZZ_9876")]
    [InlineData("Canon EOS 40D", "A12345B", null)]
    [InlineData("Canon EOS 5D", "A1", null)]
    public void ReadsCanonInternalSerialNumber(string model, string value, string? expected)
    {
        var bytes = Build(bigEndian: false, "Canon", model, note: offset =>
        {
            // Absolute offsets. The serial is at offset 9 of the 16 byte block.
            var w = new W(bigEndian: false);
            w.U16(1);
            w.Entry(0x0096, 7, 16, offset + 2 + 12 + 4);
            w.U32(0);
            var block = new byte[16];
            Encoding.ASCII.GetBytes(value).CopyTo(block, 9);
            w.Bytes(block);
            return w.ToArray();
        });

        var canon = Assert.Single(Read(bytes).OfType<CanonMakernoteDirectory>());
        Assert.Equal(expected, canon.GetString(CanonMakernoteDirectory.TagInternalSerialNumber));
    }

    private static byte[] Latin1(string value) => Encoding.GetEncoding("iso-8859-1").GetBytes(value);

    private static List<Directory> Read(byte[] bytes) => new ExifReader().Extract(new ByteArrayReader(bytes), exifStartOffset: 0).ToList();

    /// <summary>Builds a little endian or big endian TIFF with Make, Model and a Exif IFD that holds the maker note.</summary>
    private static byte[] Build(bool bigEndian, string make, string model, Func<int, byte[]>? note, string? kdcSerial = null)
    {
        var w = new W(bigEndian);
        var makeBytes = Encoding.ASCII.GetBytes(make + "\0");
        var modelBytes = Encoding.ASCII.GetBytes(model + "\0");
        var kdcBytes = kdcSerial is null ? null : Encoding.ASCII.GetBytes(kdcSerial + "\0");

        var entries = 2 + (note is null ? 0 : 1) + (kdcBytes is null ? 0 : 1);
        var makeOffset = 8 + 2 + entries * 12 + 4;
        var modelOffset = makeOffset + makeBytes.Length;
        var exifOffset = modelOffset + modelBytes.Length;
        var kdcIfdOffset = exifOffset + (note is null ? 0 : 2 + 12 + 4);
        var kdcValueOffset = kdcIfdOffset + 2 + 12 + 4;
        var noteOffset = kdcBytes is null ? exifOffset + 2 + 12 + 4 : 0;
        var noteBytes = note?.Invoke(noteOffset);

        w.Bytes(bigEndian ? new[] { (byte)'M', (byte)'M' } : new[] { (byte)'I', (byte)'I' });
        w.U16(42);
        w.U32(8);

        w.U16(entries);
        w.Entry(0x010F, 2, makeBytes.Length, makeOffset);
        w.Entry(0x0110, 2, modelBytes.Length, modelOffset);
        if (noteBytes is not null)
            w.Entry(0x8769, 4, 1, exifOffset);
        if (kdcBytes is not null)
            w.Entry(0xFE00, 4, 1, kdcIfdOffset);
        w.U32(0);
        w.Bytes(makeBytes);
        w.Bytes(modelBytes);

        if (noteBytes is not null)
        {
            w.U16(1);
            w.Entry(0x927C, 7, noteBytes.Length, noteOffset);
            w.U32(0);
            w.Bytes(noteBytes);
        }

        if (kdcBytes is not null)
        {
            w.U16(1);
            w.Entry(0xFA00, 2, kdcBytes.Length, kdcValueOffset);
            w.U32(0);
            w.Bytes(kdcBytes);
        }

        return w.ToArray();
    }

    private sealed class W(bool bigEndian)
    {
        private readonly MemoryStream _stream = new();

        public void Bytes(params byte[][] values)
        {
            foreach (var value in values)
                _stream.Write(value, 0, value.Length);
        }

        public void U16(int value) => Bytes(bigEndian ? new[] { (byte)(value >> 8), (byte)value } : new[] { (byte)value, (byte)(value >> 8) });

        public void U32(int value)
        {
            if (bigEndian) { U16(value >> 16); U16(value & 0xffff); }
            else { U16(value & 0xffff); U16(value >> 16); }
        }

        public void Entry(int tag, int type, int count, int value)
        {
            U16(tag); U16(type); U32(count); U32(value);
        }

        public byte[] ToArray() => _stream.ToArray();
    }
}
