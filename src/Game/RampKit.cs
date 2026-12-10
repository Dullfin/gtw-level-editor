using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace GTWLevelEditor
{
    /// <summary>
    /// Reads the game's ramp kit (TriRamp18_03x01, Pipe_Jump_45deg, Pipe_Quarter_rad05, loops, berms...) straight
    /// from its level files with AssetsTools.NET, on the player's own PC. The levels merge their pieces into big
    /// combined meshes when the game is built, but each piece still records which part of that mesh is its own and
    /// where it stands, so its shape is cut back out and moved into its own space. Identical copies are merged;
    /// a name with several different shapes keeps each ("Name", "Name (2)"). Runs off the main thread: plain .NET
    /// and System.Numerics only, no Unity calls. Results: GameArt\ramps\*.mesh and GameArt\ramps.txt.
    /// </summary>
    internal static class RampKit
    {
        internal class Piece
        {
            public string Key, Name, Family, MeshFile;
            public Vector3 Scale = Vector3.One;   // the size it was used at first in the game's levels
            public Quaternion Rotation = Quaternion.Identity; // and how it was turned there (its pieces are often modelled on their side)
            public int Uses;
        }

        private static readonly Regex PieceName = new Regex(
            @"^(TriRamp|Pipe_|Ramp|RoundedRamp|Berm|Circle_Quarter|Loop_|Wedge|Bank|Wallride|Krivy|Wallbonk|HalfPipe|QuarterPipe|Curve|Slope|Pillar)",
            RegexOptions.IgnoreCase);

        private static readonly int[] FormatSize = { 4, 2, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };

        public static string Family(string name)
        {
            if (name.StartsWith("TriRamp", StringComparison.OrdinalIgnoreCase)) return "Tri ramps";
            if (name.StartsWith("Pipe_Jump", StringComparison.OrdinalIgnoreCase)) return "Pipe jumps";
            if (name.StartsWith("Pipe_Quarter", StringComparison.OrdinalIgnoreCase) || name.StartsWith("Circle_Quarter", StringComparison.OrdinalIgnoreCase)
                || name.StartsWith("Berm", StringComparison.OrdinalIgnoreCase) || name.StartsWith("QuarterPipe", StringComparison.OrdinalIgnoreCase)) return "Quarter pipes and berms";
            if (name.StartsWith("Pipe_Half", StringComparison.OrdinalIgnoreCase) || name.StartsWith("HalfPipe", StringComparison.OrdinalIgnoreCase)) return "Half pipes";
            if (name.StartsWith("Pipe_", StringComparison.OrdinalIgnoreCase)) return "Pipes";
            if (name.StartsWith("Loop_", StringComparison.OrdinalIgnoreCase)) return "Loops";
            if (name.StartsWith("Pillar", StringComparison.OrdinalIgnoreCase)) return "Pillars";
            if (name.IndexOf("Ramp", StringComparison.OrdinalIgnoreCase) >= 0) return "Ramps";
            return "Other";
        }

        /// <summary>The piece's name without the copy numbers the level editor adds ("_01", " (3)").</summary>
        private static string BaseName(string name)
        {
            name = Regex.Replace(name, @"\s*\(\d+\)$", "");
            name = Regex.Replace(name, @"_\d{2}$", "");
            return name;
        }

        /// <summary>Reads every listed scene bundle; returns the distinct pieces, saved as meshes in <paramref name="rampFolder"/>.</summary>
        public static List<Piece> Extract(IEnumerable<string> bundles, string rampFolder, Action<string> progress)
        {
            Directory.CreateDirectory(rampFolder);
            var pieces = new List<Piece>();
            var bySignature = new Dictionary<string, Piece>();
            var nameCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var manager = new AssetsManager();
            var bundleList = bundles.ToList();
            for (int b = 0; b < bundleList.Count; b++)
            {
                string path = bundleList[b];
                progress?.Invoke($"Reading the game's ramps: {Path.GetFileName(path)} ({b + 1} of {bundleList.Count}), {pieces.Count} pieces so far…");
                try { ReadBundle(manager, path, rampFolder, pieces, bySignature, nameCounts); }
                catch (Exception e) { Plugin.Log.LogWarning($"Ramp kit: couldn't read {Path.GetFileName(path)}: {e.Message}"); }
                manager.UnloadAll(true);
            }
            return pieces.OrderBy(p => p.Family).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static void ReadBundle(AssetsManager manager, string path, string rampFolder, List<Piece> pieces,
                                       Dictionary<string, Piece> bySignature, Dictionary<string, int> nameCounts)
        {
            var bundle = manager.LoadBundleFile(path, true);
            var dirs = bundle.file.BlockAndDirInfo.DirectoryInfos;
            var vertexCache = new Dictionary<long, (Vector3[] positions, byte[] index, bool i32, List<(int first, int count, int baseVertex)> subs)>();
            for (int i = 0; i < dirs.Count; i++)
            {
                var entry = dirs[i].Name;
                if (entry.EndsWith(".resS") || entry.EndsWith(".resource") || entry.EndsWith(".sharedAssets")) continue;
                var inst = manager.LoadAssetsFileFromBundle(bundle, i, false);
                foreach (var info in inst.file.GetAssetsOfType(AssetClassID.GameObject))
                {
                    AssetTypeValueField go;
                    try { go = manager.GetBaseField(inst, info); } catch { continue; }
                    string name = go["m_Name"].AsString;
                    if (!PieceName.IsMatch(name)) continue;

                    AssetTypeValueField transform = null, renderer = null;
                    AssetExternal mesh = default;
                    foreach (var c in go["m_Component"]["Array"].Children)
                    {
                        var comp = manager.GetExtAsset(inst, c["component"]);
                        if (comp.info == null) continue;
                        if (comp.info.TypeId == (int)AssetClassID.Transform) transform = comp.baseField;
                        else if (comp.info.TypeId == (int)AssetClassID.MeshRenderer) renderer = comp.baseField;
                        else if (comp.info.TypeId == (int)AssetClassID.MeshFilter) mesh = manager.GetExtAsset(comp.file, comp.baseField["m_Mesh"]);
                    }
                    if (transform == null || renderer == null || mesh.baseField == null) continue;
                    if (!renderer["m_Enabled"].AsBool) continue;

                    // The whole mesh, once per mesh (a combined mesh holds every piece of its level).
                    long meshId = mesh.info.PathId ^ ((long)mesh.file.name.GetHashCode() << 32);
                    if (!vertexCache.TryGetValue(meshId, out var m))
                    {
                        var positions = Positions(bundle, dirs, mesh.baseField);
                        if (positions == null) continue;
                        var subs = mesh.baseField["m_SubMeshes"]["Array"].Children
                            .Select(s => ((int)s["firstByte"].AsUInt, (int)s["indexCount"].AsUInt, (int)s["baseVertex"].AsUInt)).ToList();
                        m = (positions, mesh.baseField["m_IndexBuffer"]["Array"].AsByteArray, mesh.baseField["m_IndexFormat"].AsInt == 1, subs);
                        vertexCache[meshId] = m;
                    }

                    var batch = renderer["m_StaticBatchInfo"];
                    int first = batch["firstSubMesh"].AsUShort, count = batch["subMeshCount"].AsUShort;
                    bool merged = count > 0;
                    if (!merged) { first = 0; count = m.subs.Count; }
                    if (first + count > m.subs.Count) continue;

                    var world = World(manager, inst, transform);
                    if (!Matrix4x4.Invert(world, out var toLocal)) continue;
                    bool mirrored = Determinant3(world) < 0f;

                    // Cut this piece's triangles out, renumbering its vertices, into its own space.
                    var map = new Dictionary<int, int>();
                    var verts = new List<Vector3>();
                    var tris = new List<int>();
                    for (int s = first; s < first + count; s++)
                    {
                        var (fb, n, bv) = m.subs[s];
                        for (int k = 0; k + 2 < n; k += 3)
                        {
                            int a = Index(m.index, m.i32, fb, k) + bv, b2 = Index(m.index, m.i32, fb, k + 1) + bv, c2 = Index(m.index, m.i32, fb, k + 2) + bv;
                            int A = Map(a), B = Map(b2), C = Map(c2);
                            if (A < 0 || B < 0 || C < 0) continue;
                            if (merged && mirrored) { tris.Add(A); tris.Add(C); tris.Add(B); }
                            else { tris.Add(A); tris.Add(B); tris.Add(C); }
                        }
                    }
                    int Map(int idx)
                    {
                        if (idx < 0 || idx >= m.positions.Length) return -1;
                        if (map.TryGetValue(idx, out var ni)) return ni;
                        ni = verts.Count;
                        map[idx] = ni;
                        verts.Add(merged ? Vector3.Transform(m.positions[idx], toLocal) : m.positions[idx]);
                        return ni;
                    }
                    if (tris.Count < 3) continue;

                    var min = verts.Aggregate(new Vector3(float.MaxValue), Vector3.Min);
                    var max = verts.Aggregate(new Vector3(float.MinValue), Vector3.Max);
                    var size = max - min;
                    if (size.Length() < 0.2f || size.Length() > 300f) continue;

                    // Same shape already kept (another copy, or a variant number): count it and move on.
                    string signature = $"{verts.Count}|{tris.Count}|{Math.Round(size.X * 20)}|{Math.Round(size.Y * 20)}|{Math.Round(size.Z * 20)}";
                    if (bySignature.TryGetValue(signature, out var known)) { known.Uses++; continue; }

                    string baseName = BaseName(name);
                    nameCounts.TryGetValue(baseName, out int seen);
                    nameCounts[baseName] = seen + 1;
                    string shown = seen == 0 ? baseName : $"{baseName} ({seen + 1})";
                    string key = "ramp-" + Regex.Replace(shown.ToLowerInvariant(), @"[^a-z0-9]+", "-").Trim('-');
                    Matrix4x4.Decompose(world, out var scale, out var rotation, out _);
                    var piece = new Piece
                    {
                        Key = key, Name = shown.Replace('_', ' '), Family = Family(baseName), MeshFile = key + ".mesh",
                        Scale = new Vector3(Round(Math.Abs(scale.X)), Round(Math.Abs(scale.Y)), Round(Math.Abs(scale.Z))), Uses = 1,
                        Rotation = rotation,
                    };
                    WriteMesh(Path.Combine(rampFolder, piece.MeshFile), verts, tris);
                    bySignature[signature] = piece;
                    pieces.Add(piece);
                }
            }
        }

        private static float Round(float v) => (float)Math.Round(v * 100) / 100f;

        private static int Index(byte[] buffer, bool i32, int firstByte, int k) =>
            i32 ? (int)BitConverter.ToUInt32(buffer, firstByte + k * 4) : BitConverter.ToUInt16(buffer, firstByte + k * 2);

        private static float Determinant3(Matrix4x4 m) =>
            m.M11 * (m.M22 * m.M33 - m.M23 * m.M32) - m.M12 * (m.M21 * m.M33 - m.M23 * m.M31) + m.M13 * (m.M21 * m.M32 - m.M22 * m.M31);

        /// <summary>The object's place in the world: its own position, turn and size, then each parent's in turn.</summary>
        private static Matrix4x4 World(AssetsManager manager, AssetsFileInstance file, AssetTypeValueField t)
        {
            var m = Matrix4x4.Identity;
            for (int depth = 0; t != null && depth < 64; depth++)
            {
                var q = t["m_LocalRotation"]; var p = t["m_LocalPosition"]; var s = t["m_LocalScale"];
                var local = Matrix4x4.CreateScale(s["x"].AsFloat, s["y"].AsFloat, s["z"].AsFloat)
                          * Matrix4x4.CreateFromQuaternion(new Quaternion(q["x"].AsFloat, q["y"].AsFloat, q["z"].AsFloat, q["w"].AsFloat))
                          * Matrix4x4.CreateTranslation(p["x"].AsFloat, p["y"].AsFloat, p["z"].AsFloat);
                m *= local; // System.Numerics uses row vectors: child first, then its parent
                var father = manager.GetExtAsset(file, t["m_Father"]);
                if (father.baseField == null) break;
                t = father.baseField;
                file = father.file;
            }
            return m;
        }

        /// <summary>The mesh's vertex positions, decoded from its vertex data (in the asset or its resource file).</summary>
        private static Vector3[] Positions(BundleFileInstance bundle, List<AssetBundleDirectoryInfo> dirs, AssetTypeValueField mesh)
        {
            var vd = mesh["m_VertexData"];
            int count = (int)vd["m_VertexCount"].AsUInt;
            if (count == 0) return null;
            byte[] data = vd["m_DataSize"].AsByteArray;
            var stream = mesh["m_StreamData"];
            string resPath = stream["path"].AsString;
            if ((data == null || data.Length == 0) && !string.IsNullOrEmpty(resPath))
            {
                int ri = dirs.FindIndex(d => d.Name == Path.GetFileName(resPath));
                if (ri < 0) return null;
                bundle.file.GetFileRange(ri, out long start, out long _);
                var reader = bundle.file.DataReader;
                reader.Position = start + (long)stream["offset"].AsULong;
                data = reader.ReadBytes((int)stream["size"].AsUInt);
            }
            if (data == null || data.Length == 0) return null;

            var channels = vd["m_Channels"]["Array"].Children
                .Select(c => (stream: (int)c["stream"].AsByte, offset: (int)c["offset"].AsByte, format: (int)c["format"].AsByte, dim: c["dimension"].AsByte & 0xF)).ToList();
            if (channels.Count == 0 || channels[0].dim < 3) return null;
            var stride = new Dictionary<int, int>();
            foreach (var c in channels)
                if (c.dim > 0) stride[c.stream] = Math.Max(stride.TryGetValue(c.stream, out var st) ? st : 0, c.offset + c.dim * FormatSize[c.format]);
            var streamStart = new Dictionary<int, int>();
            int pos = 0;
            foreach (var s in stride.Keys.OrderBy(k => k)) { streamStart[s] = pos; pos += stride[s] * count; pos = (pos + 15) & ~15; }

            var p = channels[0];
            var result = new Vector3[count];
            for (int v = 0; v < count; v++)
            {
                int at = streamStart[p.stream] + v * stride[p.stream] + p.offset;
                if (at + 12 > data.Length) return null;
                result[v] = p.format == 0
                    ? new Vector3(BitConverter.ToSingle(data, at), BitConverter.ToSingle(data, at + 4), BitConverter.ToSingle(data, at + 8))
                    : new Vector3(HalfToFloat(BitConverter.ToUInt16(data, at)), HalfToFloat(BitConverter.ToUInt16(data, at + 2)), HalfToFloat(BitConverter.ToUInt16(data, at + 4)));
            }
            return result;
        }

        private static float HalfToFloat(ushort h)
        {
            int sign = (h >> 15) & 1, exp = (h >> 10) & 0x1F, mant = h & 0x3FF;
            float value = exp == 0 ? mant / 1024f * (float)Math.Pow(2, -14)
                        : exp == 31 ? float.PositiveInfinity
                        : (1 + mant / 1024f) * (float)Math.Pow(2, exp - 15);
            return sign == 1 ? -value : value;
        }

        /// <summary>The editor's prop mesh format (GameArt.LoadMesh, version 1): positions and triangles; normals are worked out on load.</summary>
        private static void WriteMesh(string path, List<Vector3> verts, List<int> tris)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(1);
                w.Write(verts.Count);
                foreach (var v in verts) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
                w.Write(false); // normals
                w.Write(false); // texture coordinates (the editor lays its own textures out in metres)
                w.Write(1);
                w.Write(tris.Count);
                foreach (var t in tris) w.Write(t);
            }
        }
    }
}
