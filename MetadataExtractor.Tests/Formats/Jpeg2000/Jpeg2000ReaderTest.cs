// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Jpeg2000;
using MetadataExtractor.Util;

namespace MetadataExtractor.Tests.Formats.Jpeg2000;

// The files in this suite are generated here, so they only exercise the layout as understood from the specification and ExifTool.
public sealed class Jpeg2000ReaderTest
{
    private static IReadOnlyList<Directory> Read(byte[] bytes, FileType expected)
    {
        using var stream = new MemoryStream(bytes);
        Assert.Equal(expected, FileTypeDetector.DetectFileType(stream));
        return ImageMetadataReader.ReadMetadata(stream);
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] UInt32Be(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
        return bytes;
    }

    private static byte[] UInt16Be(int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16BigEndian(bytes, (ushort)value);
        return bytes;
    }

    private static byte[] UInt32Le(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
        return bytes;
    }

    private static byte[] UInt16Le(int value)
    {
        var bytes = new byte[2];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, (ushort)value);
        return bytes;
    }

    private static byte[] Box(string type, params byte[][] content)
    {
        var body = Concat(content);
        return Concat(UInt32Be((uint)(body.Length + 8)), Ascii(type), body);
    }

    // A little-endian TIFF with a single Software tag
    private static byte[] Tiff(string software)
    {
        var text = Ascii(software + "\0");
        return Concat(
            Ascii("II"), UInt16Le(42), UInt32Le(8),
            UInt16Le(1), UInt16Le(0x0131), UInt16Le(2), UInt32Le((uint)text.Length), UInt32Le(8 + 2 + 12 + 4),
            UInt32Le(0), text);
    }

    [Fact]
    public void ReadsJpeg2000SizeAndExif()
    {
        var signature = Box("jP  ", [0x0D, 0x0A, 0x87, 0x0A]);
        var header = Box("jp2h", Box("ihdr", UInt32Be(480), UInt32Be(640), UInt16Be(3), [7, 7, 0, 0]));
        var exif = Box("uuid", Ascii("JpgTiffExif->JP2"), Ascii("Exif\0\0"), Tiff("jp2 writer"));
        var jp2 = Concat(signature, header, exif);

        var directories = Read(jp2, FileType.Jp2);

        var directory = Assert.Single(directories.OfType<Jpeg2000Directory>());
        Assert.Equal(640, directory.GetInt32(Jpeg2000Directory.TagImageWidth));
        Assert.Equal(480, directory.GetInt32(Jpeg2000Directory.TagImageHeight));
        Assert.Equal("jp2 writer", Assert.Single(directories.OfType<ExifIfd0Directory>()).GetString(ExifDirectoryBase.TagSoftware));
    }

    [Fact]
    public void ReadsJpeg2000CodestreamSizeAndComment()
    {
        var comment = Ascii("made by test");
        var siz = Concat(UInt16Be(41), UInt16Be(0), UInt32Be(1032), UInt32Be(776), UInt32Be(8), UInt32Be(8), new byte[21]);
        var com = Concat([0xFF, 0x64], UInt16Be(comment.Length + 4), UInt16Be(1), comment);
        var j2k = Concat([0xFF, 0x4F, 0xFF, 0x51], siz, com, [0xFF, 0x90, 0, 10]);

        var directory = Assert.Single(Read(j2k, FileType.Jp2).OfType<Jpeg2000Directory>());

        Assert.Equal(1024, directory.GetInt32(Jpeg2000Directory.TagImageWidth));
        Assert.Equal(768, directory.GetInt32(Jpeg2000Directory.TagImageHeight));
        Assert.Equal("made by test", directory.GetString(Jpeg2000Directory.TagComment));
    }

    // Returns at most one byte for every read
    private sealed class OneByteAtATimeStream(byte[] bytes) : MemoryStream(bytes)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, Math.Min(count, 1));
    }

    [Fact]
    public void ReadsJpeg2000CommentFromStreamThatReturnsPartialReads()
    {
        var comment = Ascii("made by test");
        var siz = Concat(UInt16Be(41), UInt16Be(0), UInt32Be(1032), UInt32Be(776), UInt32Be(8), UInt32Be(8), new byte[21]);
        var com = Concat([0xFF, 0x64], UInt16Be(comment.Length + 4), UInt16Be(1), comment);
        var j2k = Concat([0xFF, 0x4F, 0xFF, 0x51], siz, com, [0xFF, 0x90, 0, 10]);

        using var stream = new OneByteAtATimeStream(j2k);
        var directory = Assert.Single(Jpeg2000MetadataReader.ReadMetadata(stream).OfType<Jpeg2000Directory>());

        Assert.Equal("made by test", directory.GetString(Jpeg2000Directory.TagComment));
    }

    [Fact]
    public void TruncatedFilesDoNotThrow()
    {
        var (bytes, type) = (Concat([0xFF, 0x4F, 0xFF, 0x51], new byte[6]), FileType.Jp2);

        Assert.NotEmpty(Read(bytes, type));
    }
}
