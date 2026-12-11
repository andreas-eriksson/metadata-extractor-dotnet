// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using MetadataExtractor.Formats.Exif;
using MetadataExtractor.Formats.Jxl;
using MetadataExtractor.Formats.Xmp;
using MetadataExtractor.Util;

namespace MetadataExtractor.Tests.Formats.Jxl;

// The files in this suite are generated here, so they only exercise the layout as understood from the specification and ExifTool.
public sealed class JxlReaderTest
{
    private static IReadOnlyList<Directory> Read(byte[] bytes, FileType expected)
    {
        using var stream = new MemoryStream(bytes);
        Assert.Equal(expected, FileTypeDetector.DetectFileType(stream));
        return ImageMetadataReader.ReadMetadata(stream);
    }

    private static byte[] Concat(params byte[][] parts) => parts.SelectMany(p => p).ToArray();

    private static byte[] Spaces(int length)
    {
        var bytes = new byte[length];
        for (var i = 0; i < bytes.Length; i++)
            bytes[i] = (byte)' ';
        return bytes;
    }

    private static byte[] Ascii(string text) => Encoding.ASCII.GetBytes(text);

    private static byte[] UInt32Be(uint value)
    {
        var bytes = new byte[4];
        BinaryPrimitives.WriteUInt32BigEndian(bytes, value);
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

    // 64x64, ratio 1:1, with an orientation of 6
    private static byte[] JxlCodestream()
    {
        var bits = new List<int>();
        void Write(int value, int count)
        {
            for (var i = 0; i < count; i++)
                bits.Add((value >> i) & 1);
        }

        Write(1, 1); // small
        Write(64 / 8 - 1, 5); // height
        Write(1, 3); // ratio 1:1
        Write(0, 1); // all_default
        Write(1, 1); // extra_fields
        Write(6 - 1, 3); // orientation
        var bytes = new byte[(bits.Count + 7) / 8 + 4];
        for (var i = 0; i < bits.Count; i++)
            bytes[i / 8] |= (byte)(bits[i] << (i % 8));
        return Concat([0xFF, 0x0A], bytes);
    }

    [Fact]
    public void ReadsBareJxlCodestream()
    {
        var directory = Assert.Single(Read(JxlCodestream(), FileType.Jxl).OfType<JxlDirectory>());

        Assert.Equal(64, directory.GetInt32(JxlDirectory.TagImageWidth));
        Assert.Equal(64, directory.GetInt32(JxlDirectory.TagImageHeight));
        Assert.Equal(6, directory.GetInt32(JxlDirectory.TagOrientation));
    }

    [Fact]
    public void ReadsJxlContainerWithExifAndXmp()
    {
        const string Xmp = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:format>image/jxl</dc:format></rdf:Description></rdf:RDF></x:xmpmeta>";
        var jxl = Concat(
            [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A],
            Box("ftyp", Ascii("jxl "), new byte[8]),
            Box("Exif", UInt32Be(0), Tiff("jxl writer")),
            Box("xml ", Ascii(Xmp)),
            Box("jxlc", JxlCodestream()));

        var directories = Read(jxl, FileType.Jxl);

        var directory = Assert.Single(directories.OfType<JxlDirectory>());
        Assert.Equal(64, directory.GetInt32(JxlDirectory.TagImageWidth));
        Assert.Equal(6, directory.GetInt32(JxlDirectory.TagOrientation));
        Assert.Equal("jxl writer", Assert.Single(directories.OfType<ExifIfd0Directory>()).GetString(ExifDirectoryBase.TagSoftware));
        Assert.Single(directories.OfType<XmpDirectory>());
    }

    [Fact]
    public void LimitsTheTotalSizeOfJxlMetadataBoxes()
    {
        const string Xmp = "<x:xmpmeta xmlns:x=\"adobe:ns:meta/\"><rdf:RDF xmlns:rdf=\"http://www.w3.org/1999/02/22-rdf-syntax-ns#\"><rdf:Description xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><dc:format>image/jxl</dc:format></rdf:Description></rdf:RDF></x:xmpmeta>";
        var xmp = Ascii(Xmp);
        var padded = Spaces(40 * 1024 * 1024);
        xmp.CopyTo(padded, 0);

        // Each box is within the limit, but the two together are not.
        var signature = new byte[] { 0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A };
        var jxl = Concat(signature, Box("xml ", padded), Box("xml ", padded), Box("jxlc", JxlCodestream()));

        var directories = Read(jxl, FileType.Jxl);

        Assert.Single(directories.OfType<XmpDirectory>());
    }

    [Fact]
    public void ReadsJxlCodestreamHeaderSplitOverPartialBoxes()
    {
        var codestream = JxlCodestream();
        var jxl = Concat(
            [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A],
            Box("ftyp", Ascii("jxl "), new byte[8]),
            Box("jxlp", UInt32Be(0), codestream.Take(2).ToArray()),
            Box("jxlp", UInt32Be(0x80000001), codestream.Skip(2).ToArray()));

        var directory = Assert.Single(Read(jxl, FileType.Jxl).OfType<JxlDirectory>());

        Assert.Equal(64, directory.GetInt32(JxlDirectory.TagImageWidth));
        Assert.Equal(64, directory.GetInt32(JxlDirectory.TagImageHeight));
        Assert.Equal(6, directory.GetInt32(JxlDirectory.TagOrientation));
    }
}
