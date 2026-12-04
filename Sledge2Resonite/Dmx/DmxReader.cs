using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace Sledge2Resonite.Dmx;

/// <summary>The file is not a DMX file this reader understands. The message says where it went wrong.</summary>
internal sealed class DmxFormatException : Exception
{
    public DmxFormatException(string message) : base(message)
    {
    }
}

/// <summary>
/// What differs between the versions of the binary encoding. All version dependent decisions are in this one place, so
/// a wrong assumption is a one line fix. **Written from memory of Valve's format and of the `datamodel` library, not yet
/// checked against a real .pcf file**: version 2 (Source 2013 games) and 5 (CS:GO, Portal 2) are the ones in use. The tests only
/// check that the reader and a test writer agree.
/// </summary>
internal readonly record struct DmxEncoding(
    int Version,
    bool HasStringTable,
    bool StringCountIsInt,
    bool StringIndexIsInt,
    bool ElementNamesInTable,
    bool StringValuesInTable)
{
    public const int MinVersion = 1;
    public const int MaxVersion = 5;

    public static DmxEncoding For(int version) => new(
        Version: version,
        HasStringTable: version >= 2,
        StringCountIsInt: version >= 4,
        StringIndexIsInt: version >= 5,
        ElementNamesInTable: version >= 4,
        StringValuesInTable: version >= 4);
}

/// <summary>
/// Reads the binary encoding of DMX files (the container of Source's particle files, .pcf). Text (keyvalues2) encodings
/// are refused. The whole file is read from a byte array and every length is checked against what is left, so a broken
/// or hostile file ends in a <see cref="DmxFormatException"/> and not in a huge allocation or an index error.
/// </summary>
internal static class DmxReader
{
    private static readonly Regex HeaderPattern = new(
        @"<!--\s*dmx\s+encoding\s+(\w+)\s+(\d+)\s+format\s+(\w+)\s+(\d+)\s*-->", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private const int MaxHeaderLength = 256;

    public static DmxFile Read(byte[] data)
    {
        if (data == null)
        {
            throw new ArgumentNullException(nameof(data));
        }

        var cursor = new Cursor(data);
        string header = cursor.ReadHeader();
        Match match = HeaderPattern.Match(header);
        if (!match.Success)
        {
            throw new DmxFormatException("Not a DMX file: the header line is missing");
        }

        string encodingName = match.Groups[1].Value.ToLowerInvariant();
        int version = int.Parse(match.Groups[2].Value);
        string format = match.Groups[3].Value.ToLowerInvariant();
        int formatVersion = int.Parse(match.Groups[4].Value);

        if (encodingName != "binary")
        {
            throw new DmxFormatException($"The DMX encoding \"{encodingName}\" is not supported, only binary");
        }

        if (version < DmxEncoding.MinVersion || version > DmxEncoding.MaxVersion)
        {
            throw new DmxFormatException($"The binary DMX version {version} is not supported (versions {DmxEncoding.MinVersion} to {DmxEncoding.MaxVersion} are)");
        }

        DmxEncoding encoding = DmxEncoding.For(version);
        var reader = new BodyReader(cursor, encoding);
        IReadOnlyList<DmxElement> elements = reader.ReadElements();
        return new DmxFile(encodingName, version, format, formatVersion, elements);
    }

    public static DmxFile Read(Stream stream)
    {
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return Read(copy.ToArray());
    }

    /// <summary>A position in a byte array with checked reads.</summary>
    private sealed class Cursor
    {
        private readonly byte[] data;

        public Cursor(byte[] data)
        {
            this.data = data;
        }

        public int Position { get; private set; }

        public int Remaining => data.Length - Position;

        public string ReadHeader()
        {
            int start = Position;
            while (Position < data.Length && data[Position] != 0)
            {
                Position++;
                if (Position - start > MaxHeaderLength)
                {
                    throw new DmxFormatException("Not a DMX file: the header line is too long");
                }
            }

            if (Position >= data.Length)
            {
                throw new DmxFormatException("Not a DMX file: the header line has no end");
            }

            string header = Encoding.ASCII.GetString(data, start, Position - start);
            Position++; // the terminating zero
            return header;
        }

        public void Need(int count)
        {
            if (count < 0 || count > Remaining)
            {
                throw new DmxFormatException($"The file ends early: {count} bytes wanted at offset {Position}, {Remaining} left");
            }
        }

        public byte ReadByte()
        {
            Need(1);
            return data[Position++];
        }

        public short ReadInt16()
        {
            Need(2);
            short value = BitConverter.ToInt16(data, Position);
            Position += 2;
            return value;
        }

        public int ReadInt32()
        {
            Need(4);
            int value = BitConverter.ToInt32(data, Position);
            Position += 4;
            return value;
        }

        public float ReadSingle()
        {
            Need(4);
            float value = BitConverter.ToSingle(data, Position);
            Position += 4;
            return value;
        }

        public byte[] ReadBytes(int count)
        {
            Need(count);
            var bytes = new byte[count];
            Buffer.BlockCopy(data, Position, bytes, 0, count);
            Position += count;
            return bytes;
        }

        /// <summary>A zero terminated UTF-8 string.</summary>
        public string ReadCString()
        {
            int start = Position;
            while (Position < data.Length && data[Position] != 0)
            {
                Position++;
            }

            if (Position >= data.Length)
            {
                throw new DmxFormatException($"A string at offset {start} has no end");
            }

            string value = Encoding.UTF8.GetString(data, start, Position - start);
            Position++;
            return value;
        }
    }

    private sealed class BodyReader
    {
        private readonly Cursor cursor;
        private readonly DmxEncoding encoding;
        private string[] strings = Array.Empty<string>();

        public BodyReader(Cursor cursor, DmxEncoding encoding)
        {
            this.cursor = cursor;
            this.encoding = encoding;
        }

        public IReadOnlyList<DmxElement> ReadElements()
        {
            if (encoding.HasStringTable)
            {
                int count = encoding.StringCountIsInt ? cursor.ReadInt32() : cursor.ReadInt16();
                CheckCount(count, 1, "strings");
                strings = new string[count];
                for (int i = 0; i < count; i++)
                {
                    strings[i] = cursor.ReadCString();
                }
            }

            int elementCount = cursor.ReadInt32();
            CheckCount(elementCount, 16 + 2, "elements");

            // Pass 1: type, name and id of every element, so references (by index) can be resolved while reading attributes.
            var elements = new DmxElement[elementCount];
            for (int i = 0; i < elementCount; i++)
            {
                string type = ReadTableString();
                string name = encoding.ElementNamesInTable ? ReadTableString() : cursor.ReadCString();
                elements[i] = new DmxElement(type, name, new Guid(cursor.ReadBytes(16)));
            }

            // Pass 2: the attributes of every element.
            for (int i = 0; i < elementCount; i++)
            {
                int attributeCount = cursor.ReadInt32();
                CheckCount(attributeCount, 3, "attributes");
                for (int a = 0; a < attributeCount; a++)
                {
                    elements[i].Add(ReadAttribute(elements));
                }
            }

            return elements;
        }

        private DmxAttribute ReadAttribute(DmxElement[] elements)
        {
            string name = ReadTableString();
            byte rawType = cursor.ReadByte();
            bool isArray = rawType > DmxAttributeTypes.ArrayOffset;
            var type = (DmxAttributeType)(isArray ? rawType - DmxAttributeTypes.ArrayOffset : rawType);
            if (type == DmxAttributeType.Unknown || (int)type > (int)DmxAttributeType.Matrix)
            {
                throw new DmxFormatException($"The attribute \"{name}\" has the unknown type {rawType} (offset {cursor.Position})");
            }

            if (!isArray)
            {
                return new DmxAttribute(name, type, false, ReadValue(type, elements, inArray: false));
            }

            int count = cursor.ReadInt32();
            CheckCount(count, 1, "array items");
            var items = new List<object>(count);
            for (int i = 0; i < count; i++)
            {
                items.Add(ReadValue(type, elements, inArray: true));
            }

            return new DmxAttribute(name, type, true, items);
        }

        private object ReadValue(DmxAttributeType type, DmxElement[] elements, bool inArray)
        {
            switch (type)
            {
                case DmxAttributeType.Element:
                {
                    int index = cursor.ReadInt32();
                    if (index == -1)
                    {
                        return null;
                    }

                    if (index == -2)
                    {
                        // A reference to an element in another file, written as the text of its id. Nothing to resolve here.
                        cursor.ReadCString();
                        return null;
                    }

                    if (index < 0 || index >= elements.Length)
                    {
                        throw new DmxFormatException($"An element reference ({index}) is outside the {elements.Length} elements of the file");
                    }

                    return elements[index];
                }

                case DmxAttributeType.Int:
                    return cursor.ReadInt32();
                case DmxAttributeType.Float:
                    return cursor.ReadSingle();
                case DmxAttributeType.Bool:
                    return cursor.ReadByte() != 0;
                case DmxAttributeType.String:
                    // The value of a lone string attribute is in the string table from version 4 on, the items of an array never are.
                    return encoding.StringValuesInTable && !inArray ? ReadTableString() : cursor.ReadCString();
                case DmxAttributeType.Binary:
                {
                    int length = cursor.ReadInt32();
                    return cursor.ReadBytes(length);
                }

                case DmxAttributeType.Time:
                    // Version 1 has an object id (16 bytes) in this place, which no particle file uses.
                    return encoding.Version == 1 ? cursor.ReadBytes(16) : cursor.ReadInt32() / 10000f;
                case DmxAttributeType.Color:
                    return new DmxColor(cursor.ReadByte(), cursor.ReadByte(), cursor.ReadByte(), cursor.ReadByte());
                case DmxAttributeType.Vector2:
                    return ReadFloats(2);
                case DmxAttributeType.Vector3:
                case DmxAttributeType.QAngle:
                    return ReadFloats(3);
                case DmxAttributeType.Vector4:
                case DmxAttributeType.Quaternion:
                    return ReadFloats(4);
                case DmxAttributeType.Matrix:
                    return ReadFloats(16);
                default:
                    throw new DmxFormatException($"The attribute type {type} cannot be read");
            }
        }

        private float[] ReadFloats(int count)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++)
            {
                values[i] = cursor.ReadSingle();
            }

            return values;
        }

        /// <summary>A string from the string table, or an inline string in version 1 files, which have no table.</summary>
        private string ReadTableString()
        {
            if (!encoding.HasStringTable)
            {
                return cursor.ReadCString();
            }

            int index = encoding.StringIndexIsInt ? cursor.ReadInt32() : cursor.ReadInt16();
            if (index == -1)
            {
                return string.Empty;
            }

            if (index < 0 || index >= strings.Length)
            {
                throw new DmxFormatException($"A string index ({index}) is outside the {strings.Length} strings of the file");
            }

            return strings[index];
        }

        /// <summary>
        /// A count read from the file must fit in what is left (every item takes at least <paramref name="minBytes"/> bytes),
        /// which keeps a corrupt count from allocating gigabytes.
        /// </summary>
        private void CheckCount(int count, int minBytes, string what)
        {
            if (count < 0 || (long)count * minBytes > cursor.Remaining)
            {
                throw new DmxFormatException($"The file claims {count} {what} at offset {cursor.Position}, more than it can hold");
            }
        }
    }
}
