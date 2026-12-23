using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Sledge2Resonite.Content;

/// <summary>
/// Reads files from a Valve package ("pak01_dir.vpk" and its "pak01_000.vpk" ... data files), version 1 and 2.
/// Only the directory tree is read when the archive is opened, file data is read on demand.
/// </summary>
/// <remarks>
/// Layout of the directory file: a header (12 bytes for version 1, 28 for version 2), the tree, then file data that
/// is stored in the directory file itself (archive index 0x7FFF). Other archive indexes name a data file next to the
/// directory file. The tree is three nested lists of null terminated strings: extension, folder, file name, each
/// list ended by an empty string, and a space stands for an empty part. Checksums are not verified.
/// </remarks>
internal sealed class VpkArchive : IContentProvider
{
    private const uint Signature = 0x55AA1234;
    private const ushort EmbeddedArchive = 0x7FFF;
    private const ushort EntryTerminator = 0xFFFF;
    private const string DirectorySuffix = "_dir.vpk";

    private readonly string directoryFile;
    private readonly long dataStart;
    private readonly Dictionary<string, Entry> entries = [];
    private readonly Dictionary<int, string> archiveFiles = [];

    private readonly record struct Entry(ushort ArchiveIndex, uint Offset, uint Length, byte[] Preload);

    private VpkArchive(string directoryFile)
    {
        this.directoryFile = directoryFile;

        using var stream = new FileStream(directoryFile, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 16);
        using var reader = new BinaryReader(stream, Encoding.Latin1);

        if (reader.ReadUInt32() != Signature)
        {
            throw new InvalidDataException("not a VPK file");
        }

        uint version = reader.ReadUInt32();
        uint treeSize = reader.ReadUInt32();
        int headerSize;
        switch (version)
        {
            case 1:
                headerSize = 12;
                break;
            case 2:
                headerSize = 28;
                break;
            default:
                throw new InvalidDataException($"unsupported VPK version {version}");
        }

        if (headerSize + (long)treeSize > stream.Length)
        {
            throw new InvalidDataException("the directory tree is larger than the file");
        }

        dataStart = headerSize + (long)treeSize;
        stream.Position = headerSize;
        ReadTree(reader);
    }

    public string Description => "VPK " + directoryFile;

    public int Count => entries.Count;

    /// <summary>All file paths in the archive, normalised.</summary>
    public IEnumerable<string> Paths => entries.Keys;

    /// <summary>Opens the archive, or returns null (and logs why) when it cannot be read.</summary>
    public static VpkArchive TryOpen(string path)
    {
        try
        {
            return new VpkArchive(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            ModLog.Error($"Reading VPK {path} failed: {ex.Message}");
            return null;
        }
    }

    public bool Exists(string path) => entries.ContainsKey(ContentPath.Normalize(path));

    public Stream Open(string path)
    {
        if (!entries.TryGetValue(ContentPath.Normalize(path), out Entry entry))
        {
            return null;
        }

        try
        {
            return new MemoryStream(ReadAll(entry), writable: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or OverflowException)
        {
            ModLog.Error($"Reading {path} from {directoryFile} failed: {ex.Message}");
            return null;
        }
    }

    private void ReadTree(BinaryReader reader)
    {
        while (true)
        {
            string extension = ReadString(reader);
            if (extension.Length == 0)
            {
                return;
            }

            ReadFolders(reader, extension);
        }
    }

    private void ReadFolders(BinaryReader reader, string extension)
    {
        while (true)
        {
            string folder = ReadString(reader);
            if (folder.Length == 0)
            {
                return;
            }

            ReadFiles(reader, folder, extension);
        }
    }

    private void ReadFiles(BinaryReader reader, string folder, string extension)
    {
        while (true)
        {
            string name = ReadString(reader);
            if (name.Length == 0)
            {
                return;
            }

            Entry entry = ReadEntry(reader);
            entries[ContentPath.Normalize(BuildPath(folder, name, extension))] = entry;
        }
    }

    private static Entry ReadEntry(BinaryReader reader)
    {
        reader.ReadUInt32(); // CRC
        ushort preloadBytes = reader.ReadUInt16();
        ushort archiveIndex = reader.ReadUInt16();
        uint offset = reader.ReadUInt32();
        uint length = reader.ReadUInt32();
        if (reader.ReadUInt16() != EntryTerminator)
        {
            throw new InvalidDataException("damaged directory tree");
        }

        byte[] preload = preloadBytes == 0 ? [] : reader.ReadBytes(preloadBytes);
        if (preload.Length != preloadBytes)
        {
            throw new InvalidDataException("directory tree ends early");
        }

        return new Entry(archiveIndex, offset, length, preload);
    }

    private static string BuildPath(string folder, string name, string extension)
    {
        string path = folder == " " ? string.Empty : folder + Path.AltDirectorySeparatorChar;
        path += name == " " ? string.Empty : name;
        return extension == " " ? path : path + "." + extension;
    }

    private static string ReadString(BinaryReader reader)
    {
        var builder = new StringBuilder();
        while (true)
        {
            byte value = reader.ReadByte(); // throws EndOfStreamException (an IOException) at the end of a damaged file
            if (value == 0)
            {
                return builder.ToString();
            }

            builder.Append((char)value);
        }
    }

    private byte[] ReadAll(Entry entry)
    {
        var data = new byte[checked(entry.Preload.Length + (int)entry.Length)];
        Array.Copy(entry.Preload, data, entry.Preload.Length);
        if (entry.Length == 0)
        {
            return data;
        }

        string file;
        long offset;
        if (entry.ArchiveIndex == EmbeddedArchive)
        {
            file = directoryFile;
            offset = dataStart + entry.Offset;
        }
        else
        {
            file = FindArchiveFile(entry.ArchiveIndex);
            offset = entry.Offset;
        }

        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        stream.Position = offset;
        stream.ReadExactly(data, entry.Preload.Length, (int)entry.Length);
        return data;
    }

    private string FindArchiveFile(int index)
    {
        lock (archiveFiles)
        {
            if (archiveFiles.TryGetValue(index, out string cached))
            {
                return cached;
            }

            if (!directoryFile.EndsWith(DirectorySuffix, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"archive {index} is needed but the file name has no \"{DirectorySuffix}\" ending");
            }

            string baseName = directoryFile[..^DirectorySuffix.Length];
            string wanted = $"{baseName}_{index:D3}.vpk";
            string found = TexturePathResolver.FindExistingPathIgnoreCase(wanted)
                ?? throw new FileNotFoundException("data file of the archive is missing", wanted);

            archiveFiles[index] = found;
            return found;
        }
    }
}
