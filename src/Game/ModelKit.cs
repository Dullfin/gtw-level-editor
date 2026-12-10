using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using AssetsTools.NET;
using AssetsTools.NET.Extra;

namespace GTWLevelEditor
{
    /// <summary>
    /// Reads the game's own models for the editor's gameplay pieces (bumper, jump pad, slingshot, giant cog,
    /// pendulum) straight from its Doinkler level files with AssetsTools.NET, on the player's own PC. Each model is
    /// taken from one example in the levels: every visible part under its moving frame (the slingshot's carriage,
    /// the cog's spinner, the pendulum's pivot...) is baked into that frame's space, with its normals and texture
    /// coordinates, and saved with the game material it uses. Plain .NET only (runs off the main thread).
    /// Results: GameArt\models\*.model (format in <see cref="Write"/>).
    /// </summary>
    internal static class ModelKit
    {
        /// <summary>Which object in the levels each model comes from.</summary>
        internal class Spec
        {
            public string Key;        // what the editor asks for: bumper, jumppad, slingshot, cog, pendulum
            public string Root;       // the example object in the levels
            public string Frame;      // the part the model is measured from (null: the root)
            public Func<string, bool> Part = _ => true; // which parts to keep, by name
        }

        public static readonly Spec[] Specs =
        {
            new Spec { Key = "bumper", Root = "Bumper_339", Part = n => !n.Contains("ShadowCaster") },
            new Spec { Key = "jumppad", Root = "JumpPad_3x3", Part = n => n != "PadCube" },
            new Spec { Key = "slingshot", Root = "MovingObjectLauncher_45deg_TriggerEvent", Frame = "Platform_02x02_02" },
            // The wheel only: its 17 m axle would stick far out of the editor's cog (which has its own hub).
            new Spec { Key = "cog", Root = "GiantWheel_01", Frame = "Spinner", Part = n => n == "Cog_01" },
            // The long blade: it stands in for the editor's pendulum bob (the editor keeps its own rod).
            new Spec { Key = "pendulum", Root = "Pendulum_Small_02", Frame = "Pivot", Part = n => n == "Pendulum_Long" },
        };

        internal class Part
        {
            public string Name;
            public List<Vector3> Positions = new List<Vector3>(), Normals = new List<Vector3>();
            public List<Vector2> Uv = new List<Vector2>();
            public List<List<int>> Triangles = new List<List<int>>();
            public List<string> Materials = new List<string>();
            public List<Vector4> Tints = new List<Vector4>();
            public List<(float metallic, float smoothness)> Surfaces = new List<(float, float)>();
        }

        private static readonly int[] FormatSize = { 4, 2, 1, 1, 2, 2, 1, 1, 2, 2, 4, 4 };

        /// <summary>Finds and saves every model it can; returns the keys saved.</summary>
        public static List<string> Extract(IEnumerable<string> bundles, string folder, Action<string> progress)
        {
            Directory.CreateDirectory(folder);
            var pending = Specs.ToDictionary(s => s.Root);
            var saved = new List<string>();
            var manager = new AssetsManager();
            foreach (var path in bundles)
            {
                if (pending.Count == 0) break;
                progress?.Invoke($"Reading the game's models: {Path.GetFileName(path)} ({saved.Count} of {Specs.Length} found)…");
                try
                {
                    var bundle = manager.LoadBundleFile(path, true);
                    var dirs = bundle.file.BlockAndDirInfo.DirectoryInfos;
                    for (int i = 0; i < dirs.Count && pending.Count > 0; i++)
                    {
                        var entry = dirs[i].Name;
                        if (entry.EndsWith(".resS") || entry.EndsWith(".resource") || entry.EndsWith(".sharedAssets")) continue;
                        var inst = manager.LoadAssetsFileFromBundle(bundle, i, false);
                        foreach (var info in inst.file.GetAssetsOfType(AssetClassID.GameObject))
                        {
                            AssetTypeValueField go;
                            try { go = manager.GetBaseField(inst, info); } catch { continue; }
                            if (!pending.TryGetValue(go["m_Name"].AsString, out var spec)) continue;
                            var parts = ReadModel(manager, bundle, dirs, inst, go, spec);
                            if (parts.Count == 0) continue;
                            Write(Path.Combine(folder, spec.Key + ".model"), parts);
                            saved.Add(spec.Key);
                            pending.Remove(spec.Root);
                            if (pending.Count == 0) break;
                        }
                    }
                }
                catch (Exception e) { Plugin.Log.LogWarning($"Model kit: couldn't read {Path.GetFileName(path)}: {e.Message}"); }
                manager.UnloadAll(true);
            }
            foreach (var missing in pending.Values) Plugin.Log.LogWarning($"Model kit: didn't find the game's {missing.Key} ({missing.Root}).");
            return saved;
        }

        private static List<Part> ReadModel(AssetsManager manager, BundleFileInstance bundle, List<AssetBundleDirectoryInfo> dirs,
                                            AssetsFileInstance file, AssetTypeValueField root, Spec spec)
        {
            // The frame: the root, or the named part below it.
            var frame = spec.Frame == null ? (file, root) : FindChild(manager, file, root, spec.Frame);
            if (frame.Item2 == null) return new List<Part>();
            var frameTransform = TransformOf(manager, frame.Item1, frame.Item2);
            if (!Matrix4x4.Invert(World(manager, frame.Item1, frameTransform), out var toFrame)) return new List<Part>();

            var parts = new List<Part>();
            foreach (var (f, go) in Descendants(manager, frame.Item1, frame.Item2))
            {
                string name = go["m_Name"].AsString;
                if (!spec.Part(name) || name.IndexOf("Collider", StringComparison.OrdinalIgnoreCase) >= 0) continue;
                AssetTypeValueField renderer = null;
                AssetExternal mesh = default;
                AssetTypeValueField transform = null;
                foreach (var c in go["m_Component"]["Array"].Children)
                {
                    var comp = manager.GetExtAsset(f, c["component"]);
                    if (comp.info == null) continue;
                    if (comp.info.TypeId == (int)AssetClassID.MeshRenderer) renderer = comp.baseField;
                    else if (comp.info.TypeId == (int)AssetClassID.MeshFilter) mesh = manager.GetExtAsset(comp.file, comp.baseField["m_Mesh"]);
                    else if (comp.info.TypeId == (int)AssetClassID.Transform) transform = comp.baseField;
                }
                if (renderer == null || mesh.baseField == null || transform == null || !renderer["m_Enabled"].AsBool) continue;
                var part = ReadPart(bundle, dirs, mesh.baseField, World(manager, f, transform) * toFrame);
                if (part == null) continue;
                part.Name = name;
                foreach (var p in renderer["m_Materials"]["Array"].Children)
                {
                    var mat = manager.GetExtAsset(f, p);
                    var props = mat.baseField?["m_SavedProperties"];
                    part.Materials.Add(mat.baseField?["m_Name"].AsString ?? "");
                    var colour = props?["m_Colors"]["Array"].Children.FirstOrDefault(e => e["first"].AsString == "_BaseColor");
                    part.Tints.Add(colour == null ? Vector4.One : new Vector4(colour["second"]["r"].AsFloat, colour["second"]["g"].AsFloat, colour["second"]["b"].AsFloat, 1f));
                    float Float(string n, float fallback) => props?["m_Floats"]["Array"].Children.FirstOrDefault(e => e["first"].AsString == n)?["second"].AsFloat ?? fallback;
                    part.Surfaces.Add((Float("_Metallic", 0f), Float("_Smoothness", 0.4f)));
                }
                parts.Add(part);
            }
            return parts;
        }

        private static Part ReadPart(BundleFileInstance bundle, List<AssetBundleDirectoryInfo> dirs, AssetTypeValueField mesh, Matrix4x4 bake)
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
            var stride = new Dictionary<int, int>();
            foreach (var c in channels)
                if (c.dim > 0) stride[c.stream] = Math.Max(stride.TryGetValue(c.stream, out var st) ? st : 0, c.offset + c.dim * FormatSize[c.format]);
            var streamStart = new Dictionary<int, int>();
            int pos = 0;
            foreach (var s in stride.Keys.OrderBy(k => k)) { streamStart[s] = pos; pos += stride[s] * count; pos = (pos + 15) & ~15; }
            float Read(int format, int at)
            {
                switch (format)
                {
                    case 0: return BitConverter.ToSingle(data, at);
                    case 1: return Half(BitConverter.ToUInt16(data, at));
                    case 2: return data[at] / 255f;
                    case 3: return Math.Max((sbyte)data[at] / 127f, -1f);
                    case 4: return BitConverter.ToUInt16(data, at) / 65535f;
                    case 5: return Math.Max(BitConverter.ToInt16(data, at) / 32767f, -1f);
                    default: return 0f;
                }
            }
            float[] Get(int ch, int v, int want)
            {
                var c = channels[ch];
                var r = new float[want];
                int at = streamStart[c.stream] + v * stride[c.stream] + c.offset;
                for (int k = 0; k < Math.Min(want, c.dim); k++) r[k] = Read(c.format, at + k * FormatSize[c.format]);
                return r;
            }
            bool hasNormals = channels.Count > 1 && channels[1].dim >= 3;
            bool hasUv = channels.Count > 4 && channels[4].dim >= 2;
            Matrix4x4.Invert(bake, out var inverse);
            var normalBake = Matrix4x4.Transpose(inverse);
            bool mirrored = Determinant3(bake) < 0f;

            var part = new Part();
            for (int v = 0; v < count; v++)
            {
                var p = Get(0, v, 3);
                part.Positions.Add(Vector3.Transform(new Vector3(p[0], p[1], p[2]), bake));
                if (hasNormals)
                {
                    var n = Get(1, v, 3);
                    var bn = Vector3.TransformNormal(new Vector3(n[0], n[1], n[2]), normalBake);
                    part.Normals.Add(bn.LengthSquared() > 0f ? Vector3.Normalize(bn) : Vector3.UnitY);
                }
                if (hasUv)
                {
                    var t = Get(4, v, 2);
                    part.Uv.Add(new Vector2(t[0], t[1]));
                }
            }
            var index = mesh["m_IndexBuffer"]["Array"].AsByteArray;
            bool i32 = mesh["m_IndexFormat"].AsInt == 1;
            foreach (var sm in mesh["m_SubMeshes"]["Array"].Children)
            {
                int first = (int)sm["firstByte"].AsUInt, n = (int)sm["indexCount"].AsUInt, baseVertex = (int)sm["baseVertex"].AsUInt;
                var tris = new List<int>(n);
                for (int k = 0; k + 2 < n; k += 3)
                {
                    int a = Index(index, i32, first, k) + baseVertex, b = Index(index, i32, first, k + 1) + baseVertex, c = Index(index, i32, first, k + 2) + baseVertex;
                    if (mirrored) { tris.Add(a); tris.Add(c); tris.Add(b); }
                    else { tris.Add(a); tris.Add(b); tris.Add(c); }
                }
                part.Triangles.Add(tris);
            }
            return part;
        }

        private static int Index(byte[] buffer, bool i32, int firstByte, int k) =>
            i32 ? (int)BitConverter.ToUInt32(buffer, firstByte + k * 4) : BitConverter.ToUInt16(buffer, firstByte + k * 2);

        private static float Determinant3(Matrix4x4 m) =>
            m.M11 * (m.M22 * m.M33 - m.M23 * m.M32) - m.M12 * (m.M21 * m.M33 - m.M23 * m.M31) + m.M13 * (m.M21 * m.M32 - m.M22 * m.M31);

        private static float Half(ushort h)
        {
            int sign = (h >> 15) & 1, exp = (h >> 10) & 0x1F, mant = h & 0x3FF;
            float value = exp == 0 ? mant / 1024f * (float)Math.Pow(2, -14) : exp == 31 ? float.PositiveInfinity : (1 + mant / 1024f) * (float)Math.Pow(2, exp - 15);
            return sign == 1 ? -value : value;
        }

        private static AssetTypeValueField TransformOf(AssetsManager manager, AssetsFileInstance file, AssetTypeValueField go)
        {
            foreach (var c in go["m_Component"]["Array"].Children)
            {
                var comp = manager.GetExtAsset(file, c["component"]);
                if (comp.info != null && comp.info.TypeId == (int)AssetClassID.Transform) return comp.baseField;
            }
            return null;
        }

        /// <summary>The object and everything below it.</summary>
        private static IEnumerable<(AssetsFileInstance, AssetTypeValueField)> Descendants(AssetsManager manager, AssetsFileInstance file, AssetTypeValueField go)
        {
            yield return (file, go);
            var t = TransformOf(manager, file, go);
            if (t == null) yield break;
            foreach (var child in t["m_Children"]["Array"].Children)
            {
                var ct = manager.GetExtAsset(file, child);
                if (ct.baseField == null) continue;
                var cgo = manager.GetExtAsset(ct.file, ct.baseField["m_GameObject"]);
                if (cgo.baseField == null) continue;
                foreach (var d in Descendants(manager, cgo.file, cgo.baseField)) yield return d;
            }
        }

        private static (AssetsFileInstance, AssetTypeValueField) FindChild(AssetsManager manager, AssetsFileInstance file, AssetTypeValueField root, string name)
        {
            foreach (var (f, go) in Descendants(manager, file, root))
                if (go["m_Name"].AsString == name) return (f, go);
            return (file, null);
        }

        private static Matrix4x4 World(AssetsManager manager, AssetsFileInstance file, AssetTypeValueField t)
        {
            var m = Matrix4x4.Identity;
            for (int depth = 0; t != null && depth < 64; depth++)
            {
                var q = t["m_LocalRotation"]; var p = t["m_LocalPosition"]; var s = t["m_LocalScale"];
                m *= Matrix4x4.CreateScale(s["x"].AsFloat, s["y"].AsFloat, s["z"].AsFloat)
                   * Matrix4x4.CreateFromQuaternion(new Quaternion(q["x"].AsFloat, q["y"].AsFloat, q["z"].AsFloat, q["w"].AsFloat))
                   * Matrix4x4.CreateTranslation(p["x"].AsFloat, p["y"].AsFloat, p["z"].AsFloat);
                var father = manager.GetExtAsset(file, t["m_Father"]);
                if (father.baseField == null) break;
                t = father.baseField;
                file = father.file;
            }
            return m;
        }

        /// <summary>
        /// The model file: version 1, part count, then per part: name, vertex count, positions, has-normals + normals,
        /// has-uv + uvs, submesh count, and per submesh: index count, indices, material name, tint rgba, metallic, smoothness.
        /// </summary>
        private static void Write(string path, List<Part> parts)
        {
            using (var w = new BinaryWriter(File.Create(path)))
            {
                w.Write(1);
                w.Write(parts.Count);
                foreach (var p in parts)
                {
                    w.Write(p.Name ?? "");
                    w.Write(p.Positions.Count);
                    foreach (var v in p.Positions) { w.Write(v.X); w.Write(v.Y); w.Write(v.Z); }
                    w.Write(p.Normals.Count == p.Positions.Count);
                    if (p.Normals.Count == p.Positions.Count) foreach (var n in p.Normals) { w.Write(n.X); w.Write(n.Y); w.Write(n.Z); }
                    w.Write(p.Uv.Count == p.Positions.Count);
                    if (p.Uv.Count == p.Positions.Count) foreach (var t in p.Uv) { w.Write(t.X); w.Write(t.Y); }
                    w.Write(p.Triangles.Count);
                    for (int s = 0; s < p.Triangles.Count; s++)
                    {
                        w.Write(p.Triangles[s].Count);
                        foreach (var i in p.Triangles[s]) w.Write(i);
                        w.Write(s < p.Materials.Count ? p.Materials[s] : "");
                        var tint = s < p.Tints.Count ? p.Tints[s] : Vector4.One;
                        w.Write(tint.X); w.Write(tint.Y); w.Write(tint.Z); w.Write(tint.W);
                        var surface = s < p.Surfaces.Count ? p.Surfaces[s] : (0f, 0.4f);
                        w.Write(surface.Item1); w.Write(surface.Item2);
                    }
                }
            }
        }
    }
}
