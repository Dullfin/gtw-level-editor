using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The editor's copy of game art that only exists inside the game's level scenes: surface materials (as
    /// colour and normal PNGs) and furniture props (as mesh files plus their textures). Made once by the
    /// "copy the game's art" step (EditorGameArt), kept in BepInEx\LevelEditor\GameArt\ on this PC, and loaded
    /// from there on demand, so no level scene has to be loaded again.
    /// Lists: materials.txt (key|name|albedo|normal|size|metallic|smoothness|tint) and
    /// props.txt (key|name|mesh|material;material;... with each material albedo,normal,tint,metallic,smoothness).
    /// </summary>
    internal static class GameArt
    {
        internal class MaterialRecord
        {
            public string Key, Name, Albedo, Normal;
            public float Size = 2f, Metallic, Smoothness = 0.3f;
            public Color Tint = Color.white;
        }

        internal class PropMaterial
        {
            public string Albedo, Normal;
            public Color Tint = Color.white;
            public float Metallic, Smoothness = 0.3f;
        }

        internal class PropRecord
        {
            public string Key, Name, MeshFile;
            public List<PropMaterial> Materials = new List<PropMaterial>();
        }

        internal class RampRecord
        {
            public string Key, Name, Family, MeshFile;
            public Vector3 Scale = Vector3.one;
            public int Uses;
            public Quaternion Rotation = Quaternion.identity; // how the game turned it in its level
        }

        public static string Folder => Path.Combine(Paths.BepInExRootPath, "LevelEditor", "GameArt");
        public static string RampFolder => Path.Combine(Folder, "ramps");
        private static string TextureFolder => Path.Combine(Folder, "textures");
        private static string PropFolder => Path.Combine(Folder, "props");

        private static List<MaterialRecord> _materials;
        private static List<PropRecord> _props;
        private static List<RampRecord> _ramps;
        private static readonly Dictionary<string, Texture2D> _textures = new Dictionary<string, Texture2D>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Mesh> _meshes = new Dictionary<string, Mesh>(StringComparer.OrdinalIgnoreCase);

        public static IReadOnlyList<MaterialRecord> Materials { get { Load(); return _materials; } }
        public static IReadOnlyList<PropRecord> Props { get { Load(); return _props; } }
        public static IReadOnlyList<RampRecord> Ramps { get { Load(); return _ramps; } }
        public static bool HasCopy => Materials.Count > 0 || Props.Count > 0;

        public static RampRecord FindRamp(string key) =>
            string.IsNullOrEmpty(key) ? null : Ramps.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>Writes the ramp kit's list (ramps.txt: key|name|family|mesh|scale x,y,z|uses|rotation x,y,z,w).</summary>
        public static void WriteRamps(IEnumerable<RampRecord> ramps)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(Path.Combine(Folder, "ramps.txt"), ramps.Select(r =>
                string.Join("|", r.Key, r.Name, r.Family, r.MeshFile, $"{F(r.Scale.x)},{F(r.Scale.y)},{F(r.Scale.z)}", r.Uses.ToString(CultureInfo.InvariantCulture),
                $"{F4(r.Rotation.x)},{F4(r.Rotation.y)},{F4(r.Rotation.z)},{F4(r.Rotation.w)}")));
            Reload();
        }

        public static PropRecord FindProp(string key) =>
            string.IsNullOrEmpty(key) ? null : Props.FirstOrDefault(p => string.Equals(p.Key, key, StringComparison.OrdinalIgnoreCase));

        /// <summary>Reads the lists again (after a new copy was made).</summary>
        public static void Reload()
        {
            _materials = null;
            _props = null;
            _ramps = null;
        }

        private static void Load()
        {
            if (_materials != null) return;
            _materials = new List<MaterialRecord>();
            _props = new List<PropRecord>();
            _ramps = new List<RampRecord>();
            try
            {
                var ramps = Path.Combine(Folder, "ramps.txt");
                if (File.Exists(ramps))
                    foreach (var line in File.ReadAllLines(ramps))
                    {
                        var f = line.Split('|');
                        if (f.Length < 6) continue;
                        var sc = f[4].Split(',');
                        _ramps.Add(new RampRecord
                        {
                            Key = f[0], Name = f[1], Family = f[2], MeshFile = f[3],
                            Scale = sc.Length == 3 ? new Vector3(Num(sc[0], 1f), Num(sc[1], 1f), Num(sc[2], 1f)) : Vector3.one,
                            Uses = (int)Num(f[5], 1f),
                            Rotation = f.Length > 6 && f[6].Split(',') is var q && q.Length == 4
                                ? new Quaternion(Num(q[0], 0f), Num(q[1], 0f), Num(q[2], 0f), Num(q[3], 1f)) : Quaternion.identity,
                        });
                    }
                var mats = Path.Combine(Folder, "materials.txt");
                if (File.Exists(mats))
                    foreach (var line in File.ReadAllLines(mats))
                    {
                        var f = line.Split('|');
                        if (f.Length < 8) continue;
                        _materials.Add(new MaterialRecord
                        {
                            Key = f[0], Name = f[1], Albedo = Empty(f[2]), Normal = Empty(f[3]),
                            Size = Num(f[4], 2f), Metallic = Num(f[5], 0f), Smoothness = Num(f[6], 0.3f), Tint = Hex(f[7]),
                        });
                    }
                var props = Path.Combine(Folder, "props.txt");
                if (File.Exists(props))
                    foreach (var line in File.ReadAllLines(props))
                    {
                        var f = line.Split('|');
                        if (f.Length < 4) continue;
                        var rec = new PropRecord { Key = f[0], Name = f[1], MeshFile = f[2] };
                        foreach (var m in f[3].Split(';'))
                        {
                            var p = m.Split(',');
                            if (p.Length < 5) continue;
                            rec.Materials.Add(new PropMaterial { Albedo = Empty(p[0]), Normal = Empty(p[1]), Tint = Hex(p[2]), Metallic = Num(p[3], 0f), Smoothness = Num(p[4], 0.3f) });
                        }
                        _props.Add(rec);
                    }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't read the game art copy: " + e.Message); }
        }

        public static void WriteLists(IEnumerable<MaterialRecord> materials, IEnumerable<PropRecord> props)
        {
            Directory.CreateDirectory(Folder);
            File.WriteAllLines(Path.Combine(Folder, "materials.txt"), materials.Select(m =>
                string.Join("|", m.Key, m.Name, m.Albedo ?? "", m.Normal ?? "", F(m.Size), F(m.Metallic), F(m.Smoothness), ColorUtility.ToHtmlStringRGBA(m.Tint))));
            File.WriteAllLines(Path.Combine(Folder, "props.txt"), props.Select(p =>
                string.Join("|", p.Key, p.Name, p.MeshFile, string.Join(";", p.Materials.Select(m =>
                    string.Join(",", m.Albedo ?? "", m.Normal ?? "", ColorUtility.ToHtmlStringRGBA(m.Tint), F(m.Metallic), F(m.Smoothness)))))));
            Reload();
        }

        private static string Empty(string s) => string.IsNullOrEmpty(s) ? null : s;
        private static float Num(string s, float fallback) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : fallback;
        private static string F(float v) => v.ToString("0.###", CultureInfo.InvariantCulture);
        private static string F4(float v) => v.ToString("0.#####", CultureInfo.InvariantCulture);
        private static Color Hex(string s) => ColorUtility.TryParseHtmlString("#" + s, out var c) ? c : Color.white;

        /// <summary>A name safe inside file names and the lists' separators.</summary>
        public static string SafeName(string name)
        {
            var sb = new StringBuilder();
            foreach (var ch in name ?? "") sb.Append(char.IsLetterOrDigit(ch) || ch == '-' || ch == '_' ? ch : '_');
            return sb.Length > 0 ? sb.ToString() : "unnamed";
        }

        // ---------------- textures ----------------

        /// <summary>
        /// Saves a game texture (readable or not: it's drawn into a render texture and read back) as a PNG, at
        /// most <paramref name="maxSize"/> pixels across; normal maps are kept linear. Returns the file name.
        /// </summary>
        public static string SaveTexture(Texture source, bool linear, int maxSize = 2048)
        {
            if (source == null) return null;
            string file = SafeName(source.name) + (linear ? "_n" : "") + ".png";
            string path = Path.Combine(TextureFolder, file);
            if (File.Exists(path)) return file;
            int w = source.width, h = source.height;
            float k = Mathf.Min(1f, maxSize / (float)Mathf.Max(w, h));
            w = Mathf.Max(1, Mathf.RoundToInt(w * k));
            h = Mathf.Max(1, Mathf.RoundToInt(h * k));
            var rt = RenderTexture.GetTemporary(w, h, 0, RenderTextureFormat.ARGB32, linear ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            Texture2D copy = null;
            try
            {
                Graphics.Blit(source, rt);
                RenderTexture.active = rt;
                copy = new Texture2D(w, h, TextureFormat.RGBA32, false, linear);
                copy.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                copy.Apply();
                Directory.CreateDirectory(TextureFolder);
                File.WriteAllBytes(path, copy.EncodeToPNG());
                return file;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
                if (copy != null) UnityEngine.Object.Destroy(copy);
            }
        }

        /// <summary>A saved texture, loaded once and kept (repeating, mip-mapped); null if the file is missing.</summary>
        public static Texture2D LoadTexture(string file, bool linear)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (_textures.TryGetValue(file, out var cached) && cached != null) return cached;
            var path = Path.Combine(TextureFolder, file);
            if (!File.Exists(path)) return null;
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear)
            {
                name = "LE_Art_" + Path.GetFileNameWithoutExtension(file),
                wrapMode = TextureWrapMode.Repeat,
                filterMode = FilterMode.Trilinear,
                anisoLevel = 8,
                hideFlags = HideFlags.DontUnloadUnusedAsset,
            };
            if (!tex.LoadImage(File.ReadAllBytes(path), false)) { UnityEngine.Object.Destroy(tex); return null; }
            tex.Apply(true, true);
            _textures[file] = tex;
            return tex;
        }

        // ---------------- meshes ----------------

        /// <summary>
        /// Saves a readable mesh with <paramref name="bake"/> (the object's rotation and size in its level) applied,
        /// so the copy stands upright at its real size. Returns the file name.
        /// </summary>
        public static string SaveMesh(Mesh mesh, string key, Matrix4x4 bake)
        {
            string file = SafeName(key) + ".mesh";
            Directory.CreateDirectory(PropFolder);
            var vertices = mesh.vertices;
            var normals = mesh.normals;
            var uv = mesh.uv;
            var normalBake = bake.inverse.transpose;
            using (var w = new BinaryWriter(File.Create(Path.Combine(PropFolder, file))))
            {
                w.Write(1); // format version
                w.Write(vertices.Length);
                foreach (var v in vertices) WriteVector(w, bake.MultiplyPoint3x4(v));
                bool hasNormals = normals != null && normals.Length == vertices.Length;
                w.Write(hasNormals);
                if (hasNormals) foreach (var n in normals) WriteVector(w, normalBake.MultiplyVector(n).normalized);
                bool hasUv = uv != null && uv.Length == vertices.Length;
                w.Write(hasUv);
                if (hasUv) foreach (var t in uv) { w.Write(t.x); w.Write(t.y); }
                w.Write(mesh.subMeshCount);
                for (int s = 0; s < mesh.subMeshCount; s++)
                {
                    var tris = mesh.GetTriangles(s);
                    w.Write(tris.Length);
                    foreach (var i in tris) w.Write(i);
                }
            }
            return file;
        }

        private static void WriteVector(BinaryWriter w, Vector3 v) { w.Write(v.x); w.Write(v.y); w.Write(v.z); }
        private static Vector3 ReadVector(BinaryReader r) => new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());

        /// <summary>A saved prop mesh, loaded once and kept; null if the file is missing or unreadable.</summary>
        public static Mesh LoadMesh(string file) => LoadMesh(file, PropFolder);

        public static Mesh LoadRampMesh(string file) => LoadMesh(file, RampFolder);

        private static Mesh LoadMesh(string file, string folder)
        {
            if (string.IsNullOrEmpty(file)) return null;
            if (_meshes.TryGetValue(folder + "|" + file, out var cached) && cached != null) return cached;
            var path = Path.Combine(folder, file);
            if (!File.Exists(path)) return null;
            try
            {
                using (var r = new BinaryReader(File.OpenRead(path)))
                {
                    if (r.ReadInt32() != 1) return null;
                    int count = r.ReadInt32();
                    var vertices = new Vector3[count];
                    for (int i = 0; i < count; i++) vertices[i] = ReadVector(r);
                    var mesh = new Mesh { name = "LE_Prop_" + Path.GetFileNameWithoutExtension(file), hideFlags = HideFlags.DontUnloadUnusedAsset };
                    if (count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = vertices;
                    bool hasNormals = r.ReadBoolean();
                    if (hasNormals)
                    {
                        var normals = new Vector3[count];
                        for (int i = 0; i < count; i++) normals[i] = ReadVector(r);
                        mesh.normals = normals;
                    }
                    if (r.ReadBoolean())
                    {
                        var uv = new Vector2[count];
                        for (int i = 0; i < count; i++) uv[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        mesh.uv = uv;
                    }
                    int subs = r.ReadInt32();
                    mesh.subMeshCount = subs;
                    for (int s = 0; s < subs; s++)
                    {
                        int n = r.ReadInt32();
                        var tris = new int[n];
                        for (int i = 0; i < n; i++) tris[i] = r.ReadInt32();
                        mesh.SetTriangles(tris, s);
                    }
                    if (!hasNormals) mesh.RecalculateNormals();
                    mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    _meshes[folder + "|" + file] = mesh;
                    return mesh;
                }
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't read prop mesh {file}: {e.Message}");
                return null;
            }
        }
    }
}
