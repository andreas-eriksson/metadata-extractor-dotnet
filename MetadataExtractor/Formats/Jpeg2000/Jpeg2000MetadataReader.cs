// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Text;
using MetadataExtractor.Formats.Tiff;
using MetadataExtractor.IO;

namespace MetadataExtractor.Formats.Jpeg2000;

/// <summary>Reads JPEG 2000 (jp2) files and raw codestreams (j2c, jpc).</summary>
/// <remarks>Reads the image size, the comment of codestreams and the Exif block of jp2 files.</remarks>
public static class Jpeg2000MetadataReader
{
    private const int MaxBoxes = 50;
    private const int MaxComments = 20;
    private const int MaxExifLength = 16 * 1024 * 1024;
    private const int MaxHeaderBoxLength = 1024 * 1024;
    private const ushort StartOfTile = 0xFF90;
    private const ushort CommentMarker = 0xFF64;
    private static readonly byte[] _codestreamSignature = [0xFF, 0x4F, 0xFF, 0x51];
    private static readonly Encoding _latin1 = Encoding.GetEncoding("iso-8859-1");
    private static readonly byte[] _exifUuid = Encoding.ASCII.GetBytes("JpgTiffExif->JP2");

    /// <exception cref="IOException"/>
    public static IReadOnlyList<Directory> ReadMetadata(Stream stream)
    {
        var directory = new Jpeg2000Directory();
        var directories = new List<Directory> { directory };

        try
        {
            stream.Position = 0;
            var end = stream.Length;
            var codestream = new SequentialStreamReader(stream);
            if (codestream.GetBytes(4).AsSpan().SequenceEqual(_codestreamSignature))
            {
                // SIZ marker segment: marker (already read), Lsiz(2), Rsiz(2), Xsiz(4), Ysiz(4), XOsiz(4), YOsiz(4)
                var segmentLength = codestream.GetUInt16();
                codestream.Skip(2);
                var xsiz = codestream.GetUInt32();
                var ysiz = codestream.GetUInt32();
                var xosiz = codestream.GetUInt32();
                var yosiz = codestream.GetUInt32();
                SetSize(directory, (long)xsiz - xosiz, (long)ysiz - yosiz);
                codestream.Skip(Math.Max(0, segmentLength - 20));
                ReadComments(codestream, end, directory);
                return directories;
            }

            // JP2 box structure: the size is in the JP2 Header box > Image Header box ("ihdr": height, width).
            stream.Position = 0;
            var reader = new SequentialStreamReader(stream);
            var sizeFound = false;
            for (var i = 0; i < MaxBoxes && end - reader.Position >= 8; i++)
            {
                var start = reader.Position;
                long size = reader.GetUInt32();
                var type = reader.GetString(4, Encoding.ASCII);
                var headerSize = 8;
                if (size == 0)
                {
                    size = end - start;
                }
                else if (size == 1)
                {
                    size = (long)Math.Min(reader.GetUInt64(), long.MaxValue);
                    headerSize = 16;
                }

                if (size < headerSize)
                    break;

                var length = Math.Min(size, end - start) - headerSize;
                var consumed = 0L;
                if (type == "jp2h" && !sizeFound)
                {
                    sizeFound = true;
                    if (length <= MaxHeaderBoxLength)
                    {
                        ReadHeaderBox(reader.GetBytes((int)length), directory);
                        consumed = length;
                    }
                }
                else if (type == "uuid" && length > _exifUuid.Length && length <= MaxExifLength)
                {
                    var payload = reader.GetBytes((int)length);
                    consumed = length;
                    if (payload.AsSpan(0, _exifUuid.Length).SequenceEqual(_exifUuid))
                    {
                        var offset = _exifUuid.Length;
                        if (payload.Length >= offset + 6 && payload[offset] == 'E' && payload[offset + 1] == 'x' && payload[offset + 2] == 'i' && payload[offset + 3] == 'f' && payload[offset + 4] == 0 && payload[offset + 5] == 0)
                            offset += 6;
                        directories.AddRange(TiffMetadataReader.ReadMetadata(new MemoryStream(payload, offset, payload.Length - offset)));
                        break;
                    }
                }

                if (size >= end - start)
                    break;

                reader.Skip(length - consumed);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or FormatException or InvalidDataException or IndexOutOfRangeException or TiffProcessingException or ImageProcessingException)
        {
            directory.AddError("Unable to read the JPEG 2000 file: " + ex.Message);
        }

        return directories;
    }

    private static void ReadHeaderBox(byte[] data, Jpeg2000Directory directory)
    {
        var reader = new SequentialStreamReader(new MemoryStream(data));
        while (data.Length - reader.Position >= 8)
        {
            var size = reader.GetUInt32();
            if (size < 8)
                return;

            if (reader.GetString(4, Encoding.ASCII) == "ihdr" && size >= 8 + 8)
            {
                var height = reader.GetUInt32();
                var width = reader.GetUInt32();
                SetSize(directory, width, height);
                return;
            }

            if (!reader.TrySkip(size - 8))
                return;
        }
    }

    private static void SetSize(Jpeg2000Directory directory, long width, long height)
    {
        if (width is > 0 and < int.MaxValue && height is > 0 and < int.MaxValue)
        {
            directory.Set(Jpeg2000Directory.TagImageWidth, (int)width);
            directory.Set(Jpeg2000Directory.TagImageHeight, (int)height);
        }
    }

    // COM marker segments of the main header: marker, Lcom (includes itself), Rcom (1 = Latin text), the text.
    private static void ReadComments(SequentialStreamReader reader, long end, Jpeg2000Directory directory)
    {
        for (var i = 0; i < MaxComments * 10 && end - reader.Position >= 2; i++)
        {
            var marker = reader.GetUInt16();
            if (marker == StartOfTile || marker < 0xFF30)
                return;

            // Markers 0xFF30..0xFF3F have no segment.
            if (marker <= 0xFF3F)
                continue;

            if (end - reader.Position < 2)
                return;

            var length = reader.GetUInt16() - 2;
            if (length < 0)
                return;

            if (marker == CommentMarker && length > 2)
            {
                reader.Skip(2); // Rcom
                var text = reader.GetString(length - 2, _latin1).TrimEnd('\0');
                if (text.Length != 0 && !directory.ContainsTag(Jpeg2000Directory.TagComment))
                    directory.Set(Jpeg2000Directory.TagComment, text);
            }
            else
            {
                reader.Skip(length);
            }
        }
    }
}
