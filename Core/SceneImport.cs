using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace OyeClicky;

/// <summary>
/// Imports external 3D meshes (Wavefront OBJ and glTF 2.0) and evaluates safe mathematical plot expressions.
/// </summary>
public static class SceneImport
{
    public const int MaxImportedVertices = 2500;
    public const int MaxImportedFaces = 2500;

    /// <summary>
    /// Parses a Wavefront OBJ text into a normalized <see cref="SceneMesh"/>.
    /// </summary>
    public static SceneMesh FromObj(string objText)
    {
        if (string.IsNullOrWhiteSpace(objText)) throw new InvalidDataException("Empty OBJ model.");
        var vertices = new List<Vector3>();
        var faces = new List<int[]>();
        foreach (var raw in objText.Split('\n')) {
            string line = raw.Trim();
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts[0] == "v" && parts.Length >= 4) {
                if (vertices.Count >= MaxImportedVertices) throw new InvalidDataException("OBJ vertex limit exceeded.");
                if (!float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out float x) ||
                    !float.TryParse(parts[2], NumberStyles.Float, CultureInfo.InvariantCulture, out float y) ||
                    !float.TryParse(parts[3], NumberStyles.Float, CultureInfo.InvariantCulture, out float z) ||
                    !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z))
                    throw new InvalidDataException("Invalid OBJ vertex.");
                vertices.Add(new(x, y, z));
            } else if (parts[0] == "f" && parts.Length >= 4) {
                if (faces.Count >= MaxImportedFaces) throw new InvalidDataException("OBJ face limit exceeded.");
                var face = new int[parts.Length - 1];
                for (int i = 1; i < parts.Length; i++) {
                    string token = parts[i].Split('/')[0];
                    if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int idx) || idx == 0)
                        throw new InvalidDataException("Invalid OBJ face index.");
                    int resolved = idx > 0 ? idx - 1 : vertices.Count + idx;
                    if (resolved < 0 || resolved >= vertices.Count)
                        throw new InvalidDataException("OBJ face index out of range.");
                    face[i - 1] = resolved;
                }
                faces.Add(face);
            }
        }
        return Normalize(vertices, faces);
    }

    /// <summary>
    /// Parses an embedded-buffer glTF 2.0 JSON into a normalized <see cref="SceneMesh"/>.
    /// </summary>
    public static SceneMesh FromGltf(string gltfJson)
    {
        if (string.IsNullOrWhiteSpace(gltfJson)) throw new InvalidDataException("Empty glTF model.");
        using var doc = JsonDocument.Parse(gltfJson, new JsonDocumentOptions { MaxDepth = 16 });
        var root = doc.RootElement;
        if (!root.TryGetProperty("buffers", out var buffers) || buffers.GetArrayLength() == 0)
            throw new InvalidDataException("glTF has no buffers.");
        var uri = buffers[0].GetProperty("uri").GetString() ?? "";
        const string prefix = "data:application/octet-stream;base64,";
        if (!uri.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Only embedded base64 glTF buffers are supported.");
        byte[] bytes = Convert.FromBase64String(uri[prefix.Length..]);
        var views = root.GetProperty("bufferViews");
        var accessors = root.GetProperty("accessors");
        var primitive = root.GetProperty("meshes")[0].GetProperty("primitives")[0];
        int posAccessorIdx = primitive.GetProperty("attributes").GetProperty("POSITION").GetInt32();
        var posAcc = accessors[posAccessorIdx];
        int posCount = posAcc.GetProperty("count").GetInt32();
        if (posCount <= 0 || posCount > MaxImportedVertices)
            throw new InvalidDataException("glTF vertex count out of range.");
        var posView = views[posAcc.GetProperty("bufferView").GetInt32()];
        int posOffset = (posView.TryGetProperty("byteOffset", out var pvo) ? pvo.GetInt32() : 0) +
                        (posAcc.TryGetProperty("byteOffset", out var pao) ? pao.GetInt32() : 0);
        var vertices = new List<Vector3>(posCount);
        for (int i = 0; i < posCount; i++) {
            int o = posOffset + i * 12;
            if (o + 12 > bytes.Length) throw new InvalidDataException("Truncated glTF vertex buffer.");
            float x = BitConverter.ToSingle(bytes, o);
            float y = BitConverter.ToSingle(bytes, o + 4);
            float z = BitConverter.ToSingle(bytes, o + 8);
            vertices.Add(new(x, y, z));
        }
        var faces = new List<int[]>();
        var edges = new HashSet<(int, int)>();
        if (primitive.TryGetProperty("indices", out var idxProp)) {
            var idxAcc = accessors[idxProp.GetInt32()];
            int idxCount = idxAcc.GetProperty("count").GetInt32();
            int compType = idxAcc.GetProperty("componentType").GetInt32();
            var idxView = views[idxAcc.GetProperty("bufferView").GetInt32()];
            int idxOffset = (idxView.TryGetProperty("byteOffset", out var ivo) ? ivo.GetInt32() : 0) +
                            (idxAcc.TryGetProperty("byteOffset", out var iao) ? iao.GetInt32() : 0);
            int mode = primitive.TryGetProperty("mode", out var mProp) ? mProp.GetInt32() : 4;
            int stride = compType == 5125 ? 4 : 2;
            int ReadIdx(int k) {
                int o = idxOffset + k * stride;
                if (o + stride > bytes.Length) throw new InvalidDataException("Truncated glTF index buffer.");
                int v = compType == 5125 ? (int)BitConverter.ToUInt32(bytes, o) : BitConverter.ToUInt16(bytes, o);
                if (v < 0 || v >= vertices.Count) throw new InvalidDataException("glTF index out of range.");
                return v;
            }
            if (mode == 1) {
                for (int k = 0; k + 1 < idxCount; k += 2) {
                    int a = ReadIdx(k), b = ReadIdx(k + 1);
                    edges.Add((Math.Min(a, b), Math.Max(a, b)));
                }
                return Normalize(vertices, faces, edges);
            }
            for (int k = 0; k + 2 < idxCount && faces.Count < MaxImportedFaces; k += 3)
                faces.Add([ReadIdx(k), ReadIdx(k + 1), ReadIdx(k + 2)]);
        }
        return Normalize(vertices, faces);
    }

    static SceneMesh Normalize(List<Vector3> vertices, List<int[]> faces, HashSet<(int, int)>? extraEdges = null)
    {
        if (vertices.Count == 0) throw new InvalidDataException("3D model contains no vertices.");
        var min = vertices[0];
        var max = vertices[0];
        foreach (var v in vertices) {
            min = Vector3.Min(min, v);
            max = Vector3.Max(max, v);
        }
        var center = (min + max) * 0.5f;
        var span = max - min;
        float scale = Math.Max(span.X, Math.Max(span.Y, span.Z));
        float factor = scale > 1e-5f ? 1.5f / scale : 1f;
        var normalized = new Vector3[vertices.Count];
        for (int i = 0; i < vertices.Count; i++)
            normalized[i] = (vertices[i] - center) * factor;
        var edgeSet = extraEdges ?? new HashSet<(int, int)>();
        foreach (var face in faces) {
            for (int i = 0; i < face.Length; i++) {
                int a = face[i], b = face[(i + 1) % face.Length];
                edgeSet.Add((Math.Min(a, b), Math.Max(a, b)));
            }
        }
        return new(normalized, [.. edgeSet], [.. faces]);
    }

    /// <summary>
    /// Evaluates a mathematical expression in variable <c>x</c> over [xMin, xMax] and returns normalized points.
    /// </summary>
    public static double? EvaluateFormula(string formula, double x)
    {
        if (string.IsNullOrWhiteSpace(formula) || formula.Length > 128) return null;
        try {
            double val = new MathParser(formula, x).Parse();
            return double.IsFinite(val) ? val : null;
        } catch (FormatException) { return null; }
    }

    sealed class MathParser(string source, double xValue)
    {
        int index;
        public double Parse()
        {
            double v = Expr();
            Skip();
            if (index != source.Length) throw new FormatException();
            return v;
        }
        void Skip() { while (index < source.Length && char.IsWhiteSpace(source[index])) index++; }
        bool Match(char c) { Skip(); if (index < source.Length && source[index] == c) { index++; return true; } return false; }
        double Expr()
        {
            double v = Term();
            while (true) {
                if (Match('+')) v += Term();
                else if (Match('-')) v -= Term();
                else return v;
            }
        }
        double Term()
        {
            double v = Power();
            while (true) {
                if (Match('*')) v *= Power();
                else if (Match('/')) v /= Power();
                else return v;
            }
        }
        double Power()
        {
            double v = Unary();
            return Match('^') ? Math.Pow(v, Power()) : v;
        }
        double Unary() => Match('-') ? -Unary() : Match('+') ? Unary() : Primary();
        double Primary()
        {
            Skip();
            if (Match('(')) {
                double v = Expr();
                if (!Match(')')) throw new FormatException();
                return v;
            }
            if (index < source.Length && (char.IsDigit(source[index]) || source[index] == '.')) {
                int start = index;
                while (index < source.Length && (char.IsDigit(source[index]) || source[index] == '.')) index++;
                return double.Parse(source[start..index], CultureInfo.InvariantCulture);
            }
            if (index < source.Length && char.IsLetter(source[index])) {
                int start = index;
                while (index < source.Length && char.IsLetter(source[index])) index++;
                string name = source[start..index].ToLowerInvariant();
                if (name == "x") return xValue;
                if (name == "pi") return Math.PI;
                if (name == "e") return Math.E;
                if (!Match('(')) throw new FormatException();
                double arg = Expr();
                if (!Match(')')) throw new FormatException();
                return name switch {
                    "sin" => Math.Sin(arg),
                    "cos" => Math.Cos(arg),
                    "tan" => Math.Tan(arg),
                    "sqrt" => Math.Sqrt(arg),
                    "abs" => Math.Abs(arg),
                    "exp" => Math.Exp(arg),
                    "ln" => Math.Log(arg),
                    "log" => Math.Log10(arg),
                    _ => throw new FormatException()
                };
            }
            throw new FormatException();
        }
    }
}
