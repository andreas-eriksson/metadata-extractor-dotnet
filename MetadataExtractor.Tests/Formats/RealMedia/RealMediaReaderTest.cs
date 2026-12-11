// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using MetadataExtractor.Formats.RealMedia;
using MetadataExtractor.Util;

namespace MetadataExtractor.Tests.Formats.RealMedia;

// The files in this suite are generated here, so they only exercise the layout as understood from the specification and ExifTool.
public sealed class RealMediaReaderTest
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

    [Fact]
    public void ReadsRealMediaContentDescription()
    {
        static byte[] Field(string text) => Concat(UInt16Be(text.Length), Ascii(text));

        var content = Concat(UInt16Be(0), Field("Title"), Field("Author"), Field("(c) Someone"), Field("Comment"));
        var real = Concat(Ascii(".RMF"), UInt32Be(8), Ascii("CONT"), UInt32Be((uint)content.Length + 8), content);

        var directory = Assert.Single(Read(real, FileType.RealMedia).OfType<RealMediaDirectory>());

        Assert.Equal("Title", directory.GetString(RealMediaDirectory.TagTitle));
        Assert.Equal("Author", directory.GetString(RealMediaDirectory.TagAuthor));
        Assert.Equal("(c) Someone", directory.GetString(RealMediaDirectory.TagCopyright));
        Assert.Equal("Comment", directory.GetString(RealMediaDirectory.TagComment));
    }

    [Fact]
    public void TruncatedFilesDoNotThrow()
    {
        var (bytes, type) = (Concat(Ascii(".RMF"), UInt32Be(8), Ascii("CONT"), UInt32Be(100)), FileType.RealMedia);

        Assert.NotEmpty(Read(bytes, type));
    }
}
