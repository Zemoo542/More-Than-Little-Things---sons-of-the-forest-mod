using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;

namespace MoreThanLittleThings.Forest;

internal sealed class ForestNode
{
    internal string Type = "";
    internal string Name = "";
    internal bool Align;
    internal readonly List<ForestNode> Children = new();
}

internal readonly record struct ForestRef(int File, long PathId)
{
    internal bool IsNull => PathId == 0;
}

internal sealed class ForestFile : IDisposable
{
    private static Dictionary<int, ForestNode>? _types;

    private readonly FileStream _stream;
    private readonly long _dataOffset;
    private readonly int[] _classIds;
    private readonly Dictionary<long, (long Start, int Size, int ClassId)> _objects = new();
    private readonly List<string> _externals = new();

    internal string Name { get; }

    internal ForestFile(string path)
    {
        Name = Path.GetFileName(path);
        _stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        var header = ReadAt(0, 20);
        var version = BigEndian(header, 8);
        _dataOffset = BigEndian(header, 12);
        if (version != 17 || header[16] != 0)
        {
            throw new InvalidDataException($"{Name} is serialized file version {version}, only Unity 5.6 files are supported.");
        }

        var reader = new BinaryReader(new MemoryStream(ReadAt(20, (int)BigEndian(header, 0))));
        CString(reader);
        reader.ReadInt32();
        if (reader.ReadByte() != 0)
        {
            throw new InvalidDataException($"{Name} has embedded type trees, which this reader does not expect.");
        }

        var typeCount = reader.ReadInt32();
        _classIds = new int[typeCount];
        for (var i = 0; i < typeCount; i++)
        {
            var classId = reader.ReadInt32();
            reader.ReadByte();
            reader.ReadInt16();
            if (classId == 114)
            {
                reader.ReadBytes(16);
            }

            reader.ReadBytes(16);
            _classIds[i] = classId;
        }

        var objectCount = reader.ReadInt32();
        for (var i = 0; i < objectCount; i++)
        {
            AlignHeader(reader);
            var pathId = reader.ReadInt64();
            var start = reader.ReadUInt32();
            var size = reader.ReadInt32();
            var type = reader.ReadInt32();
            _objects[pathId] = (start, size, _classIds[type]);
        }

        var scriptCount = reader.ReadInt32();
        for (var i = 0; i < scriptCount; i++)
        {
            reader.ReadInt32();
            AlignHeader(reader);
            reader.ReadInt64();
        }

        var externalCount = reader.ReadInt32();
        for (var i = 0; i < externalCount; i++)
        {
            CString(reader);
            reader.ReadBytes(20);
            _externals.Add(CString(reader));
        }
    }

    internal string? ExternalName(int file) => file == 0 ? Name : file - 1 < _externals.Count ? Path.GetFileName(_externals[file - 1]) : null;

    internal IEnumerable<long> ObjectsOfClass(int classId)
    {
        foreach (var (pathId, entry) in _objects)
        {
            if (entry.ClassId == classId)
            {
                yield return pathId;
            }
        }
    }

    internal int ClassOf(long pathId) => _objects.TryGetValue(pathId, out var entry) ? entry.ClassId : -1;

    internal Dictionary<string, object> Read(long pathId)
    {
        var (start, size, classId) = _objects[pathId];
        if (!Types.TryGetValue(classId, out var node))
        {
            throw new InvalidDataException($"No type layout for class {classId}.");
        }

        var reader = new BinaryReader(new MemoryStream(ReadAt(_dataOffset + start, size)));
        return (Dictionary<string, object>)ReadNode(reader, node);
    }

    internal string ReadName(long pathId)
    {
        var (start, size, _) = _objects[pathId];
        var bytes = ReadAt(_dataOffset + start, Math.Min(size, 256));
        var length = BitConverter.ToInt32(bytes, 0);
        return length > 0 && length + 4 <= bytes.Length ? Encoding.UTF8.GetString(bytes, 4, length) : "";
    }

    public void Dispose() => _stream.Dispose();

    private byte[] ReadAt(long position, int count)
    {
        var bytes = new byte[count];
        _stream.Position = position;
        var read = 0;
        while (read < count)
        {
            var got = _stream.Read(bytes, read, count - read);
            if (got == 0)
            {
                throw new EndOfStreamException($"{Name} ended early.");
            }

            read += got;
        }

        return bytes;
    }

    private static Dictionary<int, ForestNode> Types => _types ??= LoadTypes();

    private static Dictionary<int, ForestNode> LoadTypes()
    {
        var types = new Dictionary<int, ForestNode>();
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("MoreThanLittleThings.Forest.ForestTypes.txt")!;
        using var text = new StreamReader(stream);
        var stack = new List<ForestNode>();
        var classId = 0;
        while (text.ReadLine() is { } line)
        {
            if (line.Length == 0)
            {
                continue;
            }

            if (line[0] == '#')
            {
                classId = int.Parse(line.Substring(1, line.IndexOf(' ') - 1));
                continue;
            }

            var parts = line.Split('|');
            var level = int.Parse(parts[0]);
            var node = new ForestNode { Type = parts[1], Name = parts[2], Align = (int.Parse(parts[3]) & 0x4000) != 0 };
            if (level == 0)
            {
                types[classId] = node;
                stack.Clear();
            }
            else
            {
                stack[level - 1].Children.Add(node);
            }

            if (stack.Count > level)
            {
                stack.RemoveRange(level, stack.Count - level);
            }

            stack.Add(node);
        }

        return types;
    }

    private static object ReadNode(BinaryReader reader, ForestNode node)
    {
        object value;
        var align = node.Align;
        switch (node.Type)
        {
            case "bool":
                value = reader.ReadByte() != 0;
                break;
            case "SInt8":
                value = (int)reader.ReadSByte();
                break;
            case "UInt8":
            case "char":
                value = (int)reader.ReadByte();
                break;
            case "SInt16":
            case "short":
                value = (int)reader.ReadInt16();
                break;
            case "UInt16":
            case "unsigned short":
                value = (int)reader.ReadUInt16();
                break;
            case "int":
            case "SInt32":
                value = reader.ReadInt32();
                break;
            case "unsigned int":
            case "UInt32":
                value = (long)reader.ReadUInt32();
                break;
            case "SInt64":
            case "long long":
                value = reader.ReadInt64();
                break;
            case "UInt64":
            case "unsigned long long":
                value = (long)reader.ReadUInt64();
                break;
            case "float":
                value = reader.ReadSingle();
                break;
            case "double":
                value = reader.ReadDouble();
                break;
            case "string":
                value = Encoding.UTF8.GetString(reader.ReadBytes(reader.ReadInt32()));
                align |= node.Children[0].Align;
                break;
            case "TypelessData":
                value = reader.ReadBytes(reader.ReadInt32());
                break;
            default:
                if (node.Children.Count > 0 && node.Children[0].Type == "Array")
                {
                    var array = node.Children[0];
                    align |= array.Align;
                    value = ReadArray(reader, array.Children[1], reader.ReadInt32());
                }
                else if (node.Type.StartsWith("PPtr<"))
                {
                    value = new ForestRef(reader.ReadInt32(), reader.ReadInt64());
                }
                else
                {
                    var fields = new Dictionary<string, object>();
                    foreach (var child in node.Children)
                    {
                        fields[child.Name] = ReadNode(reader, child);
                    }

                    value = fields;
                }

                break;
        }

        if (align)
        {
            reader.BaseStream.Position = (reader.BaseStream.Position + 3) & ~3L;
        }

        return value;
    }

    private static object ReadArray(BinaryReader reader, ForestNode element, int count)
    {
        switch (element.Type)
        {
            case "UInt8":
            case "char":
                return reader.ReadBytes(count);
            case "float":
            {
                var values = new float[count];
                for (var i = 0; i < count; i++)
                {
                    values[i] = reader.ReadSingle();
                }

                return values;
            }
            case "int":
            case "unsigned int":
            {
                var values = new int[count];
                for (var i = 0; i < count; i++)
                {
                    values[i] = reader.ReadInt32();
                }

                return values;
            }
            default:
            {
                var values = new List<object>(count);
                for (var i = 0; i < count; i++)
                {
                    values.Add(ReadNode(reader, element));
                }

                return values;
            }
        }
    }

    private static void AlignHeader(BinaryReader reader) => reader.BaseStream.Position = (reader.BaseStream.Position + 3) & ~3L;

    private static uint BigEndian(byte[] bytes, int offset) => (uint)((bytes[offset] << 24) | (bytes[offset + 1] << 16) | (bytes[offset + 2] << 8) | bytes[offset + 3]);

    private static string CString(BinaryReader reader)
    {
        var bytes = new List<byte>();
        for (var next = reader.ReadByte(); next != 0; next = reader.ReadByte())
        {
            bytes.Add(next);
        }

        return Encoding.UTF8.GetString(bytes.ToArray());
    }
}
