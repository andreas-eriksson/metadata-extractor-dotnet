// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Buffers.Binary;
using System.Text;
using MetadataExtractor.Formats.Tiff;
using MetadataExtractor.Formats.Xmp;
using MetadataExtractor.IO;

namespace MetadataExtractor.Formats.Jxl;

/// <summary>Reads JPEG XL files, either a bare codestream or a codestream in an ISO BMFF container.</summary>
/// <remarks>
/// Reads the image size and orientation from the codestream header, and the Exif and XMP boxes of containers.
/// Boxes may be stored as is (<c>Exif</c>, <c>xml </c>) or Brotli compressed in a <c>brob</c> box, which starts with the type of the compressed box.
/// Brotli compressed boxes are only read on .NET 8 and later.
/// </remarks>
public static class JxlMetadataReader
{
    private const int MaxBoxes = 1000;
    private const int MaxHeaderLength = 64;
    private const int MaxMetadataLength = 64 * 1024 * 1024; // for all Exif and XMP boxes of a file together, compressed and decompressed

    private static readonly byte[] _containerSignature = [0x00, 0x00, 0x00, 0x0C, 0x4A, 0x58, 0x4C, 0x20, 0x0D, 0x0A, 0x87, 0x0A];
    private static readonly byte[] _codestreamSignature = [0xFF, 0x0A];

    // Width / height ratios of the codestream size header, indexed by the ratio field minus one.
    private static readonly (int Numerator, int Denominator)[] _ratios = [(1, 1), (12, 10), (4, 3), (3, 2), (16, 9), (5, 4), (2, 1)];

    /// <exception cref="IOException"/>
    public static IReadOnlyList<Directory> ReadMetadata(Stream stream)
    {
        var directory = new JxlDirectory();
        var exifDirectories = new List<Directory>();
        var xmpDirectories = new List<Directory>();

        try
        {
            stream.Position = 0;
            var end = stream.Length;
            var header = new SequentialStreamReader(stream).GetBytes((int)Math.Min(MaxHeaderLength, end));
            var read = header.Length;
            var isContainer = read >= _containerSignature.Length && header.AsSpan(0, _containerSignature.Length).SequenceEqual(_containerSignature);

            if (!isContainer)
            {
                ReadCodestreamHeader(directory, header.AsSpan(0, read));
                return [directory];
            }

            stream.Position = 0;
            var reader = new SequentialStreamReader(stream);
            var remaining = MaxMetadataLength;
            var exifFound = false;

            // The codestream header may be split over several partial codestream boxes, so the start of the codestream is collected from all of them.
            var codestream = new byte[MaxHeaderLength];
            var codestreamLength = 0;

            for (var i = 0; i < MaxBoxes && end - reader.Position >= 8; i++)
            {
                var start = reader.Position;
                long size = reader.GetUInt32();
                var type = reader.GetString(4, Encoding.ASCII);
                long headerLength = 8;
                if (size == 0)
                {
                    size = end - start;
                }
                else if (size == 1)
                {
                    size = (long)Math.Min(reader.GetUInt64(), long.MaxValue);
                    headerLength = 16;
                }

                if (size < headerLength)
                    break;

                var length = Math.Min(size, end - start) - headerLength;
                long consumed = 0;

                if (type is "jxlc" or "jxlp")
                {
                    // A partial codestream box starts with a 4 byte index, which is followed by the codestream.
                    var skip = type == "jxlp" ? 4 : 0;
                    if (codestreamLength < codestream.Length && length > skip)
                    {
                        reader.Skip(skip);
                        var wanted = (int)Math.Min(codestream.Length - codestreamLength, length - skip);
                        reader.GetBytes(codestream, codestreamLength, wanted);
                        codestreamLength += wanted;
                        consumed = skip + wanted;
                    }
                }
                else if (type is "Exif" or "xml " or "brob" && length <= remaining)
                {
                    var data = reader.GetBytes((int)length);
                    consumed = length;
                    remaining -= (int)length;

                    if (type == "brob")
                    {
                        // The compressed box starts with the type of the box that was compressed.
                        type = length >= 4 ? Encoding.ASCII.GetString(data, 0, 4) : "";
                        data = type is "Exif" or "xml " ? Decompress(data, 4, remaining) : null;
                        if (data is not null)
                            remaining -= data.Length;
                    }

                    if (data is not null && type == "Exif" && !exifFound)
                    {
                        // The box starts with the offset from the end of the offset field to the TIFF header.
                        if (data.Length >= 4)
                        {
                            var tiffStart = 4L + BinaryPrimitives.ReadUInt32BigEndian(data);
                            if (tiffStart < data.Length)
                            {
                                exifFound = true;
                                exifDirectories.AddRange(TiffMetadataReader.ReadMetadata(new MemoryStream(data, (int)tiffStart, data.Length - (int)tiffStart)));
                            }
                        }
                    }
                    else if (data is not null && type == "xml ")
                    {
                        xmpDirectories.Add(new XmpReader().Extract(data));
                    }
                }

                if (size > length + headerLength)
                    break; // the box extends beyond the end of the file

                reader.Skip(length - consumed);
            }

            ReadCodestreamHeader(directory, codestream.AsSpan(0, codestreamLength));
        }
        catch (Exception ex) when (ex is EndOfStreamException or ArgumentException or OverflowException or FormatException or InvalidDataException or IndexOutOfRangeException or TiffProcessingException or ImageProcessingException)
        {
            directory.AddError("Unable to read the JPEG XL file: " + ex.Message);
        }

        return [directory, .. exifDirectories, .. xmpDirectories];
    }

    // Returns null for data that is not valid Brotli or expands to more than the maximum length.
    private static byte[]? Decompress(byte[] compressed, int offset, long maxLength)
    {
#if NET
        try
        {
            using var input = new System.IO.Compression.BrotliStream(new MemoryStream(compressed, offset, compressed.Length - offset), System.IO.Compression.CompressionMode.Decompress);
            using var output = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            while ((read = input.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (output.Length + read > maxLength)
                    return null;
                output.Write(buffer, 0, read);
            }

            return output.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or InvalidOperationException)
        {
            return null;
        }
#else
        return null;
#endif
    }

    private static void ReadCodestreamHeader(JxlDirectory directory, ReadOnlySpan<byte> codestream)
    {
        if (!codestream.StartsWith(_codestreamSignature) || !TryReadHeader(codestream.Slice(_codestreamSignature.Length), out var width, out var height, out var orientation))
            return;

        if (width is > 0 and < int.MaxValue && height is > 0 and < int.MaxValue)
        {
            directory.Set(JxlDirectory.TagImageWidth, (int)width);
            directory.Set(JxlDirectory.TagImageHeight, (int)height);
        }

        directory.Set(JxlDirectory.TagOrientation, orientation);
    }

    // Reads the size header and the start of the image metadata of the codestream (after the signature).
    private static bool TryReadHeader(ReadOnlySpan<byte> data, out long width, out long height, out int orientation)
    {
        var bits = new BitReader(data);
        var small = bits.Read(1) == 1;
        height = small ? (bits.Read(5) + 1) * 8 : bits.Read(SizeBits(bits.Read(2))) + 1;
        var ratio = (int)bits.Read(3);
        if (ratio == 0)
        {
            width = small ? (bits.Read(5) + 1) * 8 : bits.Read(SizeBits(bits.Read(2))) + 1;
        }
        else
        {
            var (numerator, denominator) = _ratios[ratio - 1];
            width = height * numerator / denominator;
        }

        // Image metadata: all_default, then extra_fields, which holds the orientation (minus one).
        orientation = 1;
        var allDefault = bits.Read(1) == 1;
        if (!allDefault && bits.Read(1) == 1)
            orientation = (int)bits.Read(3) + 1;

        return !bits.Overrun;
    }

    private static int SizeBits(long selector) => selector switch { 0 => 9, 1 => 13, 2 => 18, _ => 30 };

    // Reads bits starting with the least significant bit of each byte.
    private ref struct BitReader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;
        private int _position;

        public bool Overrun { get; private set; }

        public long Read(int count)
        {
            long value = 0;
            for (var i = 0; i < count; i++, _position++)
            {
                var index = _position >> 3;
                if (index >= _data.Length)
                {
                    Overrun = true;
                    return 0;
                }

                value |= (long)((_data[index] >> (_position & 7)) & 1) << i;
            }

            return value;
        }
    }
}
