using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

namespace GTWLevelEditor
{
    /// <summary>
    /// The surfaces pieces can use: the game's own materials from its shared art bundles (the wood ramp tile,
    /// concrete, bricks, steel, gold...), each a colour texture plus its normal map, with how metallic and shiny
    /// it is and how many metres one repeat covers. They're loaded one at a time through the game's own
    /// Addressables loader when first shown or used (about 10 ms each), so they never clash with the game loading
    /// the same bundle for a real level, and they're the same in every world. Any of the game's grid textures
    /// already in memory (GridOrange512 in the Doinkler worlds) are offered too.
    /// A piece saves a surface by its key.
    /// </summary>
    internal static class SurfaceTextures
    {
        internal class Entry
        {
            public string Key;          // what a piece saves
            public string Name;         // shown in the picker
            public string AlbedoPath;   // the game's asset path of the colour texture
            public string NormalPath;   // and of its normal map (optional)
            public string AlbedoFile;   // or: the editor's copy (GameArt PNGs), for surfaces only found in level scenes
            public string NormalFile;
            public Color Tint = Color.white; // the game material's own colour, used when the surface is picked
            public float Size = 2f;     // metres one repeat covers, when first picked
            public float Metallic;
            public float Smoothness = 0.3f;
            public Texture2D Texture;
            public Texture2D Normal;
            public bool Failed;
            public bool NormalTried;
        }

        private const string Rm = "Assets/Real Materials/";
        private const string Tex = "Assets/Art/Textures/";

        /// <summary>The game's surface materials, by the paths its shared bundles name them.</summary>
        private static readonly List<Entry> GameMaterials = new List<Entry>
        {
            new Entry { Key = "gtw-wood-ramp", Name = "Wood ramp", AlbedoPath = Tex + "Tex-Wood_Ramp_Tile_Albedo.png", NormalPath = Tex + "Tex-Wood_Ramp_Tile_Normal.png", Size = 4f, Smoothness = 0.35f },
            new Entry { Key = "gtw-hardwood", Name = "Hardwood floor", AlbedoPath = Tex + "Building/Floor_hardwood_BaseColor.tif", NormalPath = Tex + "Building/Floor_hardwood_Normal.tif", Size = 3f, Smoothness = 0.45f },
            new Entry { Key = "gtw-concrete-floor", Name = "Concrete floor", AlbedoPath = Tex + "Building/Floor02_concrete_BaseColor.tif", NormalPath = Tex + "Building/Floor02_concrete_Normal.tif", Size = 4f, Smoothness = 0.4f },
            new Entry { Key = "gtw-concrete-rough", Name = "Rough concrete", AlbedoPath = Tex + "Tex-Concrete_Rough/Concrete030_4K-PNG_Color.png", NormalPath = Tex + "Tex-Concrete_Rough/Concrete030_4K-PNG_NormalGL.png", Size = 4f, Smoothness = 0.15f },
            new Entry { Key = "gtw-concrete-tiled", Name = "Tiled concrete", AlbedoPath = Tex + "Tex-Concrete_Rough_Tiled/Concrete031_2K-PNG_Color.png", NormalPath = Tex + "Tex-Concrete_Rough_Tiled/Concrete031_2K-PNG_NormalGL.png", Size = 4f, Smoothness = 0.2f },
            new Entry { Key = "gtw-bricks-white", Name = "White bricks", AlbedoPath = Tex + "Tex-Bricks_White_02_4k/Tex-Bricks_White_02_PBR_Diffuse.png", NormalPath = Tex + "Tex-Bricks_White_02_4k/Tex-Bricks_White_02_PBR_Normal.png", Size = 3f, Smoothness = 0.15f },
            new Entry { Key = "gtw-office-wall", Name = "Office wall", AlbedoPath = Tex + "WallOffice_bc.tga", NormalPath = Tex + "WallOffice_n.tga", Size = 3f, Smoothness = 0.2f },
            new Entry { Key = "gtw-corrugated", Name = "Corrugated steel", AlbedoPath = Tex + "Tex-CorrugatedSteel_2K/CorrugatedSteel007A_2K-PNG_Color_Grey.png", NormalPath = Tex + "Tex-CorrugatedSteel_2K/CorrugatedSteel007A_2K-PNG_NormalGL.png", Size = 2f, Metallic = 0.8f, Smoothness = 0.45f },
            new Entry { Key = "gtw-steel", Name = "Steel", AlbedoPath = Rm + "RM-Textures/RM steel D.png", NormalPath = Rm + "RM-Textures/RM steel N.png", Size = 2f, Metallic = 1f, Smoothness = 0.55f },
            new Entry { Key = "gtw-steel-old", Name = "Old steel", AlbedoPath = Rm + "Textures/RM steel old spotty D.png", NormalPath = Rm + "Textures/RM steel old spotty N.png", Size = 2f, Metallic = 0.9f, Smoothness = 0.4f },
            new Entry { Key = "gtw-metal-painted", Name = "Painted metal", AlbedoPath = Rm + "RM-Textures/RM metal painted rough D.png", NormalPath = Rm + "RM-Textures/RM metal painted rough N.png", Size = 2f, Metallic = 0.4f, Smoothness = 0.35f },
            new Entry { Key = "gtw-gold", Name = "Gold", AlbedoPath = Tex + "Tex-Gold_Polished/RM gold pristine D.png", NormalPath = Tex + "Tex-Gold_RM gold N.png", Size = 2f, Metallic = 1f, Smoothness = 0.8f },
            new Entry { Key = "gtw-gold-ancient", Name = "Ancient gold", AlbedoPath = Tex + "Tex-Gold_RM gold ancient D.png", NormalPath = Tex + "Tex-Gold_RM gold N.png", Size = 2f, Metallic = 1f, Smoothness = 0.55f },
            new Entry { Key = "gtw-plastic-black", Name = "Black plastic", AlbedoPath = Tex + "Tex-Plastic_Black_2k/Tex-Plastic012A_2K-PNG_Color.png", NormalPath = Tex + "Tex-Plastic_Black_2k/Tex-Plastic012A_2K-PNG_NormalGL.png", Size = 2f, Smoothness = 0.5f },
            new Entry { Key = "gtw-grid-grey", Name = "Grey grid", AlbedoPath = Tex + "Debug/GridGrey4096.png", Size = 4f, Smoothness = 0.2f },
        };

        private static List<Entry> _entries;
        private static Dictionary<string, Entry> _byKey;
        private static Dictionary<string, IResourceLocation> _locations;
        private static readonly List<Entry> _loadQueue = new List<Entry>();

        public static IReadOnlyList<Entry> All
        {
            get
            {
                EnsureScanned();
                return _entries;
            }
        }

        /// <summary>Looks again for the game's grids in memory next time (a new world may have others loaded).</summary>
        public static void Rescan()
        {
            _entries = null;
            _loadQueue.Clear();
        }

        /// <summary>The surface a piece saved under <paramref name="key"/>, with its textures loaded; null if unavailable.</summary>
        public static Entry Find(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            EnsureScanned();
            if (!_byKey.TryGetValue(key.ToLowerInvariant(), out var entry)) return null;
            if (Load(entry) == null) return null;
            LoadNormal(entry);
            return entry;
        }

        public static Entry Get(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            EnsureScanned();
            return _byKey.TryGetValue(key.ToLowerInvariant(), out var e) ? e : null;
        }

        /// <summary>The colour texture if it's ready; otherwise asks for it to be loaded soon and returns null.</summary>
        public static Texture2D Peek(Entry entry)
        {
            if (entry.Texture != null || entry.Failed) return entry.Texture;
            if (!_loadQueue.Contains(entry)) _loadQueue.Add(entry);
            return null;
        }

        /// <summary>Called every frame: loads waiting picker textures within a small time budget.</summary>
        public static void UpdateLoads(double budgetMs)
        {
            if (_loadQueue.Count == 0) return;
            var clock = Stopwatch.StartNew();
            do
            {
                var e = _loadQueue[0];
                _loadQueue.RemoveAt(0);
                Load(e);
            } while (_loadQueue.Count > 0 && clock.Elapsed.TotalMilliseconds < budgetMs);
        }

        private static Texture2D Load(Entry e)
        {
            if (e.Texture != null) return e.Texture;
            if (e.Failed || (e.AlbedoPath == null && e.AlbedoFile == null)) { e.Failed = true; return e.Texture; }
            e.Texture = e.AlbedoFile != null ? GameArt.LoadTexture(e.AlbedoFile, false) : LoadGameTexture(e.AlbedoPath);
            if (e.Texture == null) e.Failed = true;
            return e.Texture;
        }

        private static void LoadNormal(Entry e)
        {
            if (e.NormalTried) return;
            e.NormalTried = true;
            if (e.NormalFile != null) e.Normal = GameArt.LoadTexture(e.NormalFile, true);
            else if (e.NormalPath != null) e.Normal = LoadGameTexture(e.NormalPath);
        }

        /// <summary>Loads one of the game's textures through Addressables by its asset path; the handle is kept for the run.</summary>
        internal static Texture2D LoadGameTexture(string path)
        {
            try
            {
                var location = Locate(path);
                var handle = location != null ? Addressables.LoadAssetAsync<Texture2D>(location) : Addressables.LoadAssetAsync<Texture2D>(path);
                var tex = handle.WaitForCompletion();
                if (handle.Status == AsyncOperationStatus.Succeeded && tex != null) return tex;
                Plugin.Log.LogWarning($"Couldn't load the game texture {path}: {handle.OperationException?.Message ?? "not found"}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Couldn't load the game texture {path}: {e.Message}");
            }
            return null;
        }

        /// <summary>The catalog's location for a texture asset path (the address may not be the path itself).</summary>
        private static IResourceLocation Locate(string path)
        {
            if (_locations == null)
            {
                _locations = new Dictionary<string, IResourceLocation>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    foreach (var locator in Addressables.ResourceLocators)
                        foreach (var key in locator.Keys)
                        {
                            if (!(key is string name) || name.Length == 0) continue;
                            if (!locator.Locate(name, typeof(Texture2D), out var found) || found == null) continue;
                            foreach (var loc in found)
                            {
                                if (!string.IsNullOrEmpty(loc.InternalId) && !_locations.ContainsKey(loc.InternalId)) _locations[loc.InternalId] = loc;
                                if (!_locations.ContainsKey(name)) _locations[name] = loc;
                            }
                        }
                }
                catch (Exception e) { Plugin.Log.LogWarning("Couldn't read the game's asset catalog: " + e.Message); }
            }
            return _locations.TryGetValue(path, out var l) ? l : null;
        }

        private static void EnsureScanned()
        {
            if (_entries != null) return;
            _entries = new List<Entry>(GameMaterials);
            _byKey = GameMaterials.ToDictionary(e => e.Key);

            // The editor's copy of surfaces that only exist inside the game's level scenes.
            foreach (var m in GameArt.Materials)
            {
                if (_byKey.ContainsKey(m.Key)) continue;
                var e = new Entry
                {
                    Key = m.Key, Name = m.Name, AlbedoFile = m.Albedo, NormalFile = m.Normal,
                    Size = m.Size, Metallic = m.Metallic, Smoothness = m.Smoothness, Tint = m.Tint,
                };
                _entries.Add(e);
                _byKey[e.Key] = e;
            }
            var report = new StringBuilder();

            // The game's own grid textures already in memory in this world (Doinkler worlds load GridOrange512).
            foreach (var tex in Resources.FindObjectsOfTypeAll<Texture2D>())
            {
                if (tex == null || string.IsNullOrEmpty(tex.name)) continue;
                report.AppendLine($"{tex.name}  {tex.width}x{tex.height} {tex.wrapMode}");
                string key = tex.name.ToLowerInvariant();
                bool grid = key.Contains("grid") && !key.Contains("normal") && !key.StartsWith("gridgrey");
                if (!grid || tex.wrapMode != TextureWrapMode.Repeat || tex.width < 128 || _byKey.ContainsKey(key)) continue;
                var e = new Entry { Key = key, Name = tex.name, Texture = tex, Size = 2f, Smoothness = 0.2f, NormalTried = true };
                _entries.Add(e);
                _byKey[key] = e;
            }

            Plugin.Log.LogInfo($"Surfaces: {GameMaterials.Count} game materials, {_entries.Count - GameMaterials.Count} grid texture(s) in memory.");
            try
            {
                var file = Path.Combine(Paths.BepInExRootPath, "LevelEditor", "textures-found.txt");
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, $"Offered: {string.Join(", ", _entries.Select(e => e.Name))}\n\nGame textures in memory:\n{report}");
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Couldn't write textures-found.txt: " + ex.Message); }
        }
    }
}
