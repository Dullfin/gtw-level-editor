using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The game's own models on the editor's gameplay pieces: the bumper, jump pad, slingshot (both launchers),
    /// giant cog and pendulum bob. The editor keeps its own shapes for collision and behaviour (and for the
    /// piece's size and outline) but stops drawing them; the real model (read from the game's files by ModelKit)
    /// is fitted to exactly the box those shapes fill, and refitted whenever the piece is resized. Without this
    /// PC's copy of the models, the editor's own shapes show as before.
    /// </summary>
    public partial class LevelObject
    {
        private Transform _gameModel;           // holds the model's parts, under the part that moves
        private readonly List<Renderer> _modelHidden = new List<Renderer>();
        private bool _gameModelGhost;
        private bool _gameModelFailed;          // don't retry a model that wouldn't go on every refresh

        /// <summary>Whether this kind of piece has a game model and this PC has a copy of it (for the panel's toggle).</summary>
        public bool HasGameModel => GameModelKey != null && GameModels.Has(GameModelKey);

        /// <summary>Which model each piece uses, and which of its parts the model replaces.</summary>
        private string GameModelKey
        {
            get
            {
                switch (Data.Kind)
                {
                    case ObjectKind.Bumper: return "bumper";
                    case ObjectKind.JumpPad: return "jumppad";
                    case ObjectKind.Launcher:
                    case ObjectKind.WallLauncher: return "slingshot";
                    case ObjectKind.CogLauncher: return "cog";
                    case ObjectKind.Pendulum: return "pendulum";
                    default: return null;
                }
            }
        }

        /// <summary>Puts the model on (when the piece asks for it) and hides the shapes it replaces.</summary>
        private void ApplyGameModel()
        {
            if (!Data.gameModel || _gameModel != null || _gameModelFailed) return;
            string key = GameModelKey;
            var model = key != null ? GameModels.Get(key) : null;
            if (model == null) return;

            // The part that moves (launcher carriage, cog wheel) carries the model; otherwise the piece itself.
            var anchor = (Data.Kind == ObjectKind.Launcher || Data.Kind == ObjectKind.WallLauncher || Data.Kind == ObjectKind.CogLauncher) && _moving != null
                ? _moving : transform;
            if (Data.Kind == ObjectKind.Pendulum)
            {
                if (_renderer != null) _modelHidden.Add(_renderer); // only the bob: the rod and hub stay
            }
            else
            {
                foreach (var r in anchor.GetComponentsInChildren<Renderer>(true)) _modelHidden.Add(r);
            }
            if (_modelHidden.Count == 0) return;

            var root = new GameObject("GameModel").transform;
            root.SetParent(anchor, false);
            try
            {
                foreach (var part in model.Parts)
                {
                    var go = new GameObject(part.Name);
                    go.transform.SetParent(root, false);
                    go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
                    go.AddComponent<MeshRenderer>().sharedMaterials = GameModels.Materials(part, false);
                }
            }
            catch (Exception e)
            {
                // Keep the editor's own shapes rather than leave the piece half built.
                Plugin.Log.LogWarning($"Couldn't put the game's {key} model on: {e}");
                Destroy(root.gameObject);
                _modelHidden.Clear();
                _gameModelFailed = true;
                return;
            }
            _gameModel = root;
            _gameModelGhost = false;
            foreach (var r in _modelHidden) r.forceRenderingOff = true;
        }

        /// <summary>After the models were read again (and the old meshes destroyed): puts the new copy on.</summary>
        public void ReapplyGameModel()
        {
            if (_gameModel == null && !_gameModelFailed) return;
            RemoveGameModel();
            _gameModelFailed = false;
            RefreshGameModel();
        }

        /// <summary>Takes the model off again and shows the editor's own shapes.</summary>
        private void RemoveGameModel()
        {
            if (_gameModel != null) Destroy(_gameModel.gameObject);
            _gameModel = null;
            foreach (var r in _modelHidden) if (r != null) r.forceRenderingOff = false;
            _modelHidden.Clear();
        }

        /// <summary>Called on every Refresh: fits the model to the box the hidden shapes fill now.</summary>
        private void RefreshGameModel()
        {
            // The panel's "Game model" toggle: put it on or take it off live.
            if (Data.gameModel && _gameModel == null) ApplyGameModel();
            else if (!Data.gameModel && _gameModel != null) RemoveGameModel();
            if (_gameModel == null) return;
            var model = GameModels.Get(GameModelKey);
            if (model == null) return;
            var anchor = _gameModel.parent;

            // The hidden shapes' box, in the anchor's space.
            bool any = false;
            var box = new Bounds();
            var toAnchor = anchor.worldToLocalMatrix;
            foreach (var r in _modelHidden)
            {
                if (r == null) continue;
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                var b = filter.sharedMesh.bounds;
                var m = toAnchor * r.transform.localToWorldMatrix;
                for (int i = 0; i < 8; i++)
                {
                    var corner = m.MultiplyPoint3x4(new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z));
                    if (!any) { box = new Bounds(corner, Vector3.zero); any = true; }
                    else box.Encapsulate(corner);
                }
            }
            if (!any) return;

            // Stretch the model's own box onto it, axis by axis, centre on centre.
            var mb = model.Bounds;
            var scale = new Vector3(
                box.size.x / Mathf.Max(1e-4f, mb.size.x),
                box.size.y / Mathf.Max(1e-4f, mb.size.y),
                box.size.z / Mathf.Max(1e-4f, mb.size.z));
            _gameModel.localRotation = Quaternion.identity;
            _gameModel.localScale = scale;
            _gameModel.localPosition = box.center - Vector3.Scale(mb.center, scale);

            if (_gameModelGhost != _isGhost)
            {
                _gameModelGhost = _isGhost;
                int i = 0;
                foreach (Transform part in _gameModel)
                {
                    var r = part.GetComponent<MeshRenderer>();
                    if (r != null && i < model.Parts.Count) r.sharedMaterials = GameModels.Materials(model.Parts[i], _isGhost);
                    i++;
                }
            }
        }
    }

    /// <summary>The game models read by ModelKit, loaded from this PC's copy once and shared by every piece.</summary>
    internal static class GameModels
    {
        internal class Part
        {
            public string Name;
            public Mesh Mesh;
            public string[] MaterialNames;
            public Color[] Tints;
            public float[] Metallic, Smoothness;
            public Material[] Shared, SharedGhost;
        }

        internal class Model
        {
            public List<Part> Parts = new List<Part>();
            public Bounds Bounds;
        }

        public static string Folder => Path.Combine(GameArt.Folder, "models");
        private static readonly Dictionary<string, Model> _models = new Dictionary<string, Model>();
        private static readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();

        /// <summary>The game's texture for each of its materials these models use (asset paths in its shared art).</summary>
        private static readonly Dictionary<string, (string albedo, string normal)> Textures = new Dictionary<string, (string, string)>
        {
            ["Mat-Metal_BumperRed"] = ("Assets/Real Materials/RM-Textures/RM metal painted rough D.png", "Assets/Real Materials/RM-Textures/RM metal painted rough N.png"),
            ["Mat-Metal_BumperBlack"] = ("Assets/Real Materials/RM-Textures/RM metal painted rough D.png", "Assets/Real Materials/RM-Textures/RM metal painted rough N.png"),
            ["Mat-JumpPad"] = ("Assets/Prefabs/GameItems/LevelFeatures/JumpPad/JumpPad_Albedo.png", "Assets/Prefabs/GameItems/LevelFeatures/JumpPad/JumpPad_Normal.png"),
            ["Mat-Slingshot_Opaque"] = ("Assets/Prefabs/GameItems/LevelFeatures/Slingshot/SlingShot-Materials/Slingshot_Albedo.png", "Assets/Prefabs/GameItems/LevelFeatures/Slingshot/SlingShot-Materials/SlingShot_V03_Normal.png"),
            ["Mat-Slingshot_Grid"] = ("Assets/Prefabs/GameItems/LevelFeatures/Slingshot/SlingShot-Materials/Slingshot_Albedo.png", null),
            ["Mat-Slingshot_Arrow"] = ("Assets/Prefabs/GameItems/LevelFeatures/Slingshot/SlingShot-Materials/Slingshot_Albedo.png", null),
            ["Mat-GIantWheel1"] = ("Assets/Prefabs/GameItems/LevelFeatures/GiantWheel/Cog01_Maps/Cog_Wheel_01_Albedo.png", "Assets/Prefabs/GameItems/LevelFeatures/GiantWheel/Cog_BigGrid_Normal.png"),
        };

        public static void Reload()
        {
            // A key with no copy yet is cached as null: skip those (they made this throw before, so a read never took effect).
            foreach (var m in _models.Values)
                if (m != null) foreach (var p in m.Parts) if (p.Mesh != null) UnityEngine.Object.Destroy(p.Mesh);
            _models.Clear();
        }

        /// <summary>Whether this PC has a copy of the model, without loading (or caching) it.</summary>
        public static bool Has(string key) => File.Exists(Path.Combine(Folder, key + ".model"));

        /// <summary>The model, loaded once; null if this PC has no copy of it.</summary>
        public static Model Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            if (_models.TryGetValue(key, out var cached)) return cached;
            Model model = null;
            try { model = Load(Path.Combine(Folder, key + ".model")); }
            catch (Exception e) { Plugin.Log.LogWarning($"Couldn't read the game's {key} model: {e.Message}"); }
            _models[key] = model;
            return model;
        }

        private static Model Load(string path)
        {
            if (!File.Exists(path)) return null;
            var model = new Model();
            bool first = true;
            using (var r = new BinaryReader(File.OpenRead(path)))
            {
                if (r.ReadInt32() != 1) return null;
                int parts = r.ReadInt32();
                for (int p = 0; p < parts; p++)
                {
                    var part = new Part { Name = r.ReadString() };
                    int count = r.ReadInt32();
                    var vertices = new Vector3[count];
                    for (int i = 0; i < count; i++) vertices[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                    var mesh = new Mesh { name = "LE_Game_" + part.Name, hideFlags = HideFlags.DontUnloadUnusedAsset };
                    if (count > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
                    mesh.vertices = vertices;
                    bool normals = r.ReadBoolean();
                    if (normals)
                    {
                        var n = new Vector3[count];
                        for (int i = 0; i < count; i++) n[i] = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        mesh.normals = n;
                    }
                    bool uv = r.ReadBoolean();
                    if (uv)
                    {
                        var t = new Vector2[count];
                        for (int i = 0; i < count; i++) t[i] = new Vector2(r.ReadSingle(), r.ReadSingle());
                        mesh.uv = t;
                    }
                    int subs = r.ReadInt32();
                    mesh.subMeshCount = subs;
                    part.MaterialNames = new string[subs];
                    part.Tints = new Color[subs];
                    part.Metallic = new float[subs];
                    part.Smoothness = new float[subs];
                    for (int s = 0; s < subs; s++)
                    {
                        int n = r.ReadInt32();
                        var tris = new int[n];
                        for (int i = 0; i < n; i++) tris[i] = r.ReadInt32();
                        mesh.SetTriangles(tris, s);
                        part.MaterialNames[s] = r.ReadString();
                        part.Tints[s] = new Color(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
                        part.Metallic[s] = r.ReadSingle();
                        part.Smoothness[s] = r.ReadSingle();
                    }
                    if (!normals) mesh.RecalculateNormals();
                    if (uv) mesh.RecalculateTangents();
                    mesh.RecalculateBounds();
                    part.Mesh = mesh;
                    if (first) { model.Bounds = mesh.bounds; first = false; }
                    else model.Bounds.Encapsulate(mesh.bounds);
                    model.Parts.Add(part);
                }
            }
            return model.Parts.Count > 0 ? model : null;
        }

        /// <summary>The part's materials (shared by every piece), paler for the piece being placed.</summary>
        public static Material[] Materials(Part part, bool ghost)
        {
            if (!ghost && part.Shared != null) return part.Shared;
            if (ghost && part.SharedGhost != null) return part.SharedGhost;
            var mats = new Material[part.MaterialNames.Length];
            for (int s = 0; s < mats.Length; s++)
                mats[s] = Material(part.MaterialNames[s], part.Tints[s], part.Metallic[s], part.Smoothness[s], ghost);
            if (ghost) part.SharedGhost = mats; else part.Shared = mats;
            return mats;
        }

        private static Material Material(string name, Color tint, float metallic, float smoothness, bool ghost)
        {
            string key = $"{name}|{ColorUtility.ToHtmlStringRGBA(tint)}|{metallic}|{smoothness}|{ghost}";
            if (_materials.TryGetValue(key, out var cached) && cached != null) return cached;
            tint.a = 1f;
            // Textures first: waiting on the game's loader can unload unused assets, which took a new material with it.
            Texture2D albedo = null, normal = null;
            if (Textures.TryGetValue(name ?? "", out var tex))
            {
                albedo = tex.albedo != null ? SurfaceTextures.LoadGameTexture(tex.albedo) : null;
                normal = tex.normal != null ? SurfaceTextures.LoadGameTexture(tex.normal) : null;
            }
            var mat = GameBridge.CreateMaterial(ghost ? Color.Lerp(tint, Color.white, 0.45f) : tint);
            mat.name = "LE_Game_" + name;
            mat.hideFlags = HideFlags.DontUnloadUnusedAsset;
            {
                foreach (var p in new[] { "_BaseMap", "_MainTex" })
                    if (albedo != null && mat.HasProperty(p)) { mat.SetTexture(p, albedo); mat.SetTextureScale(p, Vector2.one); mat.SetTextureOffset(p, Vector2.zero); }
                if (normal != null && mat.HasProperty("_BumpMap")) { mat.SetTexture("_BumpMap", normal); mat.EnableKeyword("_NORMALMAP"); }
            }
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", Mathf.Clamp01(metallic));
            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", Mathf.Clamp01(smoothness));
            _materials[key] = mat;
            return mat;
        }
    }
}
