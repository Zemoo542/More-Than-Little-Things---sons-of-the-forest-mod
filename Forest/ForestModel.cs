using System;
using System.Collections.Generic;
using System.IO;

namespace MoreThanLittleThings.Forest;

internal sealed class ForestTexture
{
    internal string Name = "";
    internal int Width;
    internal int Height;
    internal int Mips;
    internal int Format;
    internal byte[] Data = Array.Empty<byte>();
}

internal sealed class ForestMaterial
{
    internal string Name = "";
    internal int Albedo = -1;
    internal int Normal = -1;
    internal float[] Color = { 1f, 1f, 1f, 1f };
    internal float Smoothness;
    internal bool Cutout;
    internal float Cutoff;
}

internal sealed class ForestPart
{
    internal string Name = "";
    internal float[] Matrix = new float[16];
    internal float[] Positions = Array.Empty<float>();
    internal float[] Normals = Array.Empty<float>();
    internal float[] Tangents = Array.Empty<float>();
    internal float[] Uvs = Array.Empty<float>();
    internal List<int[]> Triangles = new();
    internal List<int> Materials = new();
}

internal sealed class ForestModel
{
    private const string Magic = "MTLTFM1";

    internal string Name = "";
    internal readonly List<ForestPart> Parts = new();
    internal readonly List<ForestMaterial> Materials = new();
    internal readonly List<ForestTexture> Textures = new();
    internal readonly List<string> Warnings = new();

    internal void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var writer = new BinaryWriter(File.Create(path));
        writer.Write(Magic);
        writer.Write(Name);
        writer.Write(Textures.Count);
        foreach (var texture in Textures)
        {
            writer.Write(texture.Name);
            writer.Write(texture.Width);
            writer.Write(texture.Height);
            writer.Write(texture.Mips);
            writer.Write(texture.Format);
            writer.Write(texture.Data.Length);
            writer.Write(texture.Data);
        }

        writer.Write(Materials.Count);
        foreach (var material in Materials)
        {
            writer.Write(material.Name);
            writer.Write(material.Albedo);
            writer.Write(material.Normal);
            Floats(writer, material.Color);
            writer.Write(material.Smoothness);
            writer.Write(material.Cutout);
            writer.Write(material.Cutoff);
        }

        writer.Write(Parts.Count);
        foreach (var part in Parts)
        {
            writer.Write(part.Name);
            Floats(writer, part.Matrix);
            Floats(writer, part.Positions);
            Floats(writer, part.Normals);
            Floats(writer, part.Tangents);
            Floats(writer, part.Uvs);
            writer.Write(part.Triangles.Count);
            foreach (var triangles in part.Triangles)
            {
                writer.Write(triangles.Length);
                foreach (var index in triangles)
                {
                    writer.Write(index);
                }
            }

            writer.Write(part.Materials.Count);
            foreach (var material in part.Materials)
            {
                writer.Write(material);
            }
        }
    }

    internal static ForestModel? Load(string path)
    {
        if (!File.Exists(path))
        {
            return null;
        }

        using var reader = new BinaryReader(File.OpenRead(path));
        if (reader.ReadString() != Magic)
        {
            return null;
        }

        var model = new ForestModel { Name = reader.ReadString() };
        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            var texture = new ForestTexture { Name = reader.ReadString(), Width = reader.ReadInt32(), Height = reader.ReadInt32(), Mips = reader.ReadInt32(), Format = reader.ReadInt32() };
            texture.Data = reader.ReadBytes(reader.ReadInt32());
            model.Textures.Add(texture);
        }

        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            model.Materials.Add(new ForestMaterial { Name = reader.ReadString(), Albedo = reader.ReadInt32(), Normal = reader.ReadInt32(), Color = Floats(reader), Smoothness = reader.ReadSingle(), Cutout = reader.ReadBoolean(), Cutoff = reader.ReadSingle() });
        }

        for (var count = reader.ReadInt32(); count > 0; count--)
        {
            var part = new ForestPart { Name = reader.ReadString(), Matrix = Floats(reader), Positions = Floats(reader), Normals = Floats(reader), Tangents = Floats(reader), Uvs = Floats(reader) };
            for (var submeshes = reader.ReadInt32(); submeshes > 0; submeshes--)
            {
                var triangles = new int[reader.ReadInt32()];
                for (var i = 0; i < triangles.Length; i++)
                {
                    triangles[i] = reader.ReadInt32();
                }

                part.Triangles.Add(triangles);
            }

            for (var materials = reader.ReadInt32(); materials > 0; materials--)
            {
                part.Materials.Add(reader.ReadInt32());
            }

            model.Parts.Add(part);
        }

        return model;
    }

    private static void Floats(BinaryWriter writer, float[] values)
    {
        writer.Write(values.Length);
        foreach (var value in values)
        {
            writer.Write(value);
        }
    }

    private static float[] Floats(BinaryReader reader)
    {
        var values = new float[reader.ReadInt32()];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = reader.ReadSingle();
        }

        return values;
    }
}

internal sealed class ForestExtractor : IDisposable
{
    private readonly string _dataFolder;
    private readonly Dictionary<string, ForestFile> _files = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, Dictionary<string, long>> _gameObjects = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string, long), int> _materialIndex = new();
    private readonly Dictionary<(string, long), int> _textureIndex = new();
    private ForestModel _model = new();

    internal ForestExtractor(string dataFolder) => _dataFolder = dataFolder;

    public void Dispose()
    {
        foreach (var file in _files.Values)
        {
            file.Dispose();
        }
    }

    internal ForestModel Extract(string fileName, string objectName, string[] skip, string[] force)
    {
        _model = new ForestModel { Name = objectName };
        _materialIndex.Clear();
        _textureIndex.Clear();
        var file = Open(fileName);
        if (!Index(file).TryGetValue(objectName, out var root))
        {
            throw new InvalidDataException($"{objectName} was not found in {fileName}.");
        }

        Walk(file, root, Identity(), true, skip, force);
        if (_model.Parts.Count == 0)
        {
            throw new InvalidDataException($"{objectName} in {fileName} has no visible meshes.");
        }

        return _model;
    }

    private ForestFile Open(string name)
    {
        if (!_files.TryGetValue(name, out var file))
        {
            file = new ForestFile(Path.Combine(_dataFolder, name));
            _files[name] = file;
        }

        return file;
    }

    private Dictionary<string, long> Index(ForestFile file)
    {
        if (_gameObjects.TryGetValue(file.Name, out var index))
        {
            return index;
        }

        index = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var pathId in file.ObjectsOfClass(1))
        {
            var name = (string)file.Read(pathId)["m_Name"];
            index.TryAdd(name, pathId);
        }

        _gameObjects[file.Name] = index;
        return index;
    }

    private (ForestFile File, long PathId) Resolve(ForestFile from, ForestRef reference)
    {
        var name = from.ExternalName(reference.File) ?? throw new InvalidDataException($"Bad file reference {reference.File} in {from.Name}.");
        return (Open(name), reference.PathId);
    }

    private void Walk(ForestFile file, long gameObjectId, float[] parent, bool root, string[] skip, string[] force)
    {
        var gameObject = file.Read(gameObjectId);
        var name = (string)gameObject["m_Name"];
        var forced = Array.IndexOf(force, name) >= 0;
        if (!root && ((!(bool)gameObject["m_IsActive"] && !forced) || Array.Exists(skip, prefix => name.StartsWith(prefix, StringComparison.Ordinal))))
        {
            return;
        }

        Dictionary<string, object>? transform = null;
        ForestRef mesh = default;
        List<object>? materials = null;
        var rendererOn = false;
        foreach (Dictionary<string, object> pair in (List<object>)gameObject["m_Component"])
        {
            var reference = (ForestRef)pair["component"];
            var classId = file.ClassOf(reference.PathId);
            if (reference.File != 0 || classId < 0)
            {
                continue;
            }

            switch (classId)
            {
                case 4:
                    transform = file.Read(reference.PathId);
                    break;
                case 33:
                    mesh = (ForestRef)file.Read(reference.PathId)["m_Mesh"];
                    break;
                case 23:
                    var renderer = file.Read(reference.PathId);
                    rendererOn = (bool)renderer["m_Enabled"] || forced;
                    materials = (List<object>)renderer["m_Materials"];
                    break;
            }
        }

        if (transform == null)
        {
            return;
        }

        var matrix = root ? parent : Multiply(parent, Local(transform));
        if (rendererOn && !mesh.IsNull && materials != null)
        {
            AddPart(file, name, matrix, mesh, materials);
        }

        foreach (ForestRef child in (List<object>)transform["m_Children"])
        {
            var childTransform = file.Read(child.PathId);
            Walk(file, ((ForestRef)childTransform["m_GameObject"]).PathId, matrix, false, skip, force);
        }
    }

    private void AddPart(ForestFile file, string name, float[] matrix, ForestRef meshRef, List<object> materials)
    {
        var (meshFile, meshId) = Resolve(file, meshRef);
        var mesh = meshFile.Read(meshId);
        if (Convert.ToInt32(mesh["m_MeshCompression"]) != 0)
        {
            _model.Warnings.Add($"{name} uses a compressed mesh and was left out.");
            return;
        }

        var vertexData = (Dictionary<string, object>)mesh["m_VertexData"];
        var vertexCount = (int)(long)vertexData["m_VertexCount"];
        var channels = (List<object>)vertexData["m_Channels"];
        var data = (byte[])vertexData["m_DataSize"];
        var part = new ForestPart { Name = name, Matrix = matrix };
        part.Positions = Channel(channels, data, vertexCount, 0, 3) ?? Array.Empty<float>();
        part.Normals = Channel(channels, data, vertexCount, 1, 3) ?? Array.Empty<float>();
        part.Uvs = Channel(channels, data, vertexCount, 3, 2) ?? Array.Empty<float>();
        part.Tangents = Channel(channels, data, vertexCount, 7, 4) ?? Array.Empty<float>();
        var indices = (byte[])mesh["m_IndexBuffer"];
        foreach (Dictionary<string, object> submesh in (List<object>)mesh["m_SubMeshes"])
        {
            var first = (int)(long)submesh["firstByte"] / 2;
            var count = (int)(long)submesh["indexCount"];
            var triangles = new int[count];
            for (var i = 0; i < count; i++)
            {
                triangles[i] = BitConverter.ToUInt16(indices, (first + i) * 2);
            }

            part.Triangles.Add(triangles);
        }

        for (var i = 0; i < part.Triangles.Count; i++)
        {
            part.Materials.Add(i < materials.Count ? Material(file, (ForestRef)materials[i]) : -1);
        }

        _model.Parts.Add(part);
    }

    private static float[]? Channel(List<object> channels, byte[] data, int vertexCount, int index, int wanted)
    {
        var streamOffsets = new Dictionary<int, (int Offset, int Stride)>();
        var offset = 0;
        var streams = 0;
        foreach (Dictionary<string, object> channel in channels)
        {
            streams = Math.Max(streams, (int)channel["stream"] + 1);
        }

        for (var stream = 0; stream < streams; stream++)
        {
            var stride = 0;
            foreach (Dictionary<string, object> channel in channels)
            {
                if ((int)channel["stream"] == stream)
                {
                    stride += (int)channel["dimension"] * FormatSize((int)channel["format"]);
                }
            }

            streamOffsets[stream] = (offset, stride);
            offset = (offset + vertexCount * stride + 15) & ~15;
        }

        if (index >= channels.Count)
        {
            return null;
        }

        var info = (Dictionary<string, object>)channels[index];
        var dimension = (int)info["dimension"];
        if (dimension == 0)
        {
            return null;
        }

        var format = (int)info["format"];
        var size = FormatSize(format);
        var (start, step) = streamOffsets[(int)info["stream"]];
        start += (int)info["offset"];
        var values = new float[vertexCount * wanted];
        for (var v = 0; v < vertexCount; v++)
        {
            for (var d = 0; d < Math.Min(dimension, wanted); d++)
            {
                var at = start + v * step + d * size;
                values[v * wanted + d] = format switch
                {
                    0 => BitConverter.ToSingle(data, at),
                    1 => (float)BitConverter.ToHalf(data, at),
                    _ => data[at] / 255f
                };
            }
        }

        return values;
    }

    private static int FormatSize(int format) => format switch
    {
        0 => 4,
        1 => 2,
        4 => 4,
        _ => 1
    };

    private int Material(ForestFile file, ForestRef reference)
    {
        if (reference.IsNull)
        {
            return -1;
        }

        var (materialFile, materialId) = Resolve(file, reference);
        var key = (materialFile.Name, materialId);
        if (_materialIndex.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var source = materialFile.Read(materialId);
        var properties = (Dictionary<string, object>)source["m_SavedProperties"];
        var material = new ForestMaterial { Name = (string)source["m_Name"] };
        var keywords = (string)source["m_ShaderKeywords"];
        var hasGlossMap = keywords.Contains("_SPECGLOSSMAP") || keywords.Contains("_METALLICGLOSSMAP");
        material.Cutout = keywords.Contains("_ALPHATEST_ON");
        foreach (Dictionary<string, object> pair in (List<object>)properties["m_Floats"])
        {
            var value = (float)pair["second"];
            switch ((string)pair["first"])
            {
                case "_Glossiness":
                    material.Smoothness = hasGlossMap ? 0.35f : value;
                    break;
                case "_Cutoff":
                    material.Cutoff = value;
                    break;
            }
        }

        foreach (Dictionary<string, object> pair in (List<object>)properties["m_Colors"])
        {
            if ((string)pair["first"] == "_Color")
            {
                var color = (Dictionary<string, object>)pair["second"];
                material.Color = new[] { (float)color["r"], (float)color["g"], (float)color["b"], (float)color["a"] };
            }
        }

        foreach (Dictionary<string, object> pair in (List<object>)properties["m_TexEnvs"])
        {
            var slot = (string)pair["first"];
            if (slot != "_MainTex" && slot != "_BumpMap")
            {
                continue;
            }

            var texture = (ForestRef)((Dictionary<string, object>)pair["second"])["m_Texture"];
            if (texture.IsNull)
            {
                continue;
            }

            var index = Texture(materialFile, texture);
            if (slot == "_MainTex")
            {
                material.Albedo = index;
            }
            else
            {
                material.Normal = index;
            }
        }

        _model.Materials.Add(material);
        _materialIndex[key] = _model.Materials.Count - 1;
        return _model.Materials.Count - 1;
    }

    private int Texture(ForestFile file, ForestRef reference)
    {
        var (textureFile, textureId) = Resolve(file, reference);
        var key = (textureFile.Name, textureId);
        if (_textureIndex.TryGetValue(key, out var existing))
        {
            return existing;
        }

        var source = textureFile.Read(textureId);
        var name = (string)source["m_Name"];
        var data = (byte[])source["image data"];
        if (data.Length == 0)
        {
            var stream = (Dictionary<string, object>)source["m_StreamData"];
            data = ReadResource(Path.GetFileName((string)stream["path"]), (long)stream["offset"], (int)(long)stream["size"]);
        }

        var format = (int)source["m_TextureFormat"];
        var texture = new ForestTexture { Name = name, Width = (int)source["m_Width"], Height = (int)source["m_Height"], Mips = (int)source["m_MipCount"], Format = format, Data = data };
        switch (format)
        {
            case 28:
            case 29:
                texture.Data = ForestCrunch.Unpack(data, out _, out _, out texture.Mips, out var dxt5);
                texture.Format = dxt5 ? 12 : 10;
                break;
            case 10:
            case 12:
                break;
            default:
                _model.Warnings.Add($"Texture {name} has unsupported format {format} and was left out.");
                _textureIndex[key] = -1;
                return -1;
        }

        _model.Textures.Add(texture);
        _textureIndex[key] = _model.Textures.Count - 1;
        return _model.Textures.Count - 1;
    }

    private byte[] ReadResource(string name, long offset, int size)
    {
        using var stream = new FileStream(Path.Combine(_dataFolder, name), FileMode.Open, FileAccess.Read, FileShare.Read);
        var bytes = new byte[size];
        stream.Position = offset;
        var read = 0;
        while (read < size)
        {
            var got = stream.Read(bytes, read, size - read);
            if (got == 0)
            {
                throw new EndOfStreamException($"{name} ended early.");
            }

            read += got;
        }

        return bytes;
    }

    private static float[] Identity() => new float[] { 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1, 0, 0, 0, 0, 1 };

    private static float[] Local(Dictionary<string, object> transform)
    {
        var r = (Dictionary<string, object>)transform["m_LocalRotation"];
        var p = (Dictionary<string, object>)transform["m_LocalPosition"];
        var s = (Dictionary<string, object>)transform["m_LocalScale"];
        float x = (float)r["x"], y = (float)r["y"], z = (float)r["z"], w = (float)r["w"];
        float sx = (float)s["x"], sy = (float)s["y"], sz = (float)s["z"];
        return new[]
        {
            (1 - 2 * (y * y + z * z)) * sx, (2 * (x * y - z * w)) * sy, (2 * (x * z + y * w)) * sz, (float)p["x"],
            (2 * (x * y + z * w)) * sx, (1 - 2 * (x * x + z * z)) * sy, (2 * (y * z - x * w)) * sz, (float)p["y"],
            (2 * (x * z - y * w)) * sx, (2 * (y * z + x * w)) * sy, (1 - 2 * (x * x + y * y)) * sz, (float)p["z"],
            0, 0, 0, 1
        };
    }

    private static float[] Multiply(float[] a, float[] b)
    {
        var result = new float[16];
        for (var row = 0; row < 4; row++)
        {
            for (var column = 0; column < 4; column++)
            {
                var sum = 0f;
                for (var k = 0; k < 4; k++)
                {
                    sum += a[row * 4 + k] * b[k * 4 + column];
                }

                result[row * 4 + column] = sum;
            }
        }

        return result;
    }
}
