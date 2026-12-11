// Copyright (c) Drew Noakes and contributors. All Rights Reserved. Licensed under the Apache License, Version 2.0. See LICENSE in the project root for license information.

using System.Text;
using MetadataExtractor.IO;

namespace MetadataExtractor.Formats.RealMedia;

/// <summary>Reads title, author, copyright and comment from the <c>CONT</c> chunk of RealMedia files (rm, rmvb).</summary>
public static class RealMediaMetadataReader
{
    private const int MaxChunks = 100;
    private const int MaxChunkSize = 64 * 1024;
    private static readonly Encoding _latin1 = Encoding.GetEncoding("iso-8859-1");

    /// <exception cref="IOException"/>
    public static IReadOnlyList<Directory> ReadMetadata(Stream stream)
    {
        var directory = new RealMediaDirectory();

        try
        {
            stream.Position = 0;
            var reader = new SequentialStreamReader(stream);
            var end = stream.Length;
            for (var i = 0; i < MaxChunks && end - reader.Position >= 8; i++)
            {
                var start = reader.Position;
                var id = reader.GetString(4, Encoding.ASCII);
                var size = reader.GetUInt32();
                if (size < 8 || id == "DATA")
                    break;

                if (id == "CONT" && size - 8 <= MaxChunkSize && start + size <= end)
                {
                    ReadContent(directory, reader.GetBytes((int)size - 8));
                    break;
                }

                if (start + size > end)
                    break;

                reader.Skip(size - 8);
            }
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or OverflowException or FormatException or InvalidDataException or IndexOutOfRangeException)
        {
            directory.AddError("Unable to read the RealMedia content description: " + ex.Message);
        }

        return [directory];
    }

    // Object version (2), then title, author, copyright and comment, each with a 2 byte length.
    private static void ReadContent(RealMediaDirectory directory, byte[] data)
    {
        int[] tags = [RealMediaDirectory.TagTitle, RealMediaDirectory.TagAuthor, RealMediaDirectory.TagCopyright, RealMediaDirectory.TagComment];
        var reader = new SequentialStreamReader(new MemoryStream(data));
        reader.Skip(2);
        foreach (var tag in tags)
        {
            if (data.Length - reader.Position < 2)
                return;

            int length = reader.GetUInt16();
            if (data.Length - reader.Position < length)
                return;

            var text = reader.GetString(length, _latin1);
            if (text.Length != 0)
                directory.Set(tag, text);
        }
    }
}
