using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.Rendering;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace GTWLevelEditor
{
    /// <summary>
    /// Makes the editor's one-time copy of game art (see GameArt): loads the game's level scenes hidden, one at a
    /// time (main game first, then Doinkler), until every wanted material and prop has been found; saves their
    /// textures and meshes; unloads each scene and frees its memory; and puts the world's sky and lighting back,
    /// since some scenes change them. A few seconds per scene, a minute or two in all.
    /// </summary>
    public partial class LevelEditorController
    {
        /// <summary>Surfaces that only exist inside level scenes, by the game's material name.</summary>
        private static readonly (string material, string name, float size, float metallic, float smoothness)[] WantedMaterials =
        {
            ("Mat-ProBuilder Default URP", "Dev grid", 1f, 0f, 0.2f),
            ("GridYellow512", "Yellow grid", 1f, 0f, 0.2f),
            ("Mat-Glass_Checkered_Blue", "Blue checker", 4f, 0f, 0.7f),
            ("Mat-Concrete_Wall_White", "White concrete wall", 3f, 0f, 0.2f),
            ("Mat-Concrete_Wall_01", "Concrete wall", 3f, 0f, 0.2f),
            ("Mat-Concrete_Floor_011", "Polished concrete", 3f, 0f, 0.5f),
            ("Mat-Concrete_Wet", "Parking concrete", 3f, 0f, 0.35f),
            ("Mat-Tiled_Dark1", "Marble tiles (blue)", 2f, 0f, 0.6f),
            ("Mat-Marble_Tiled_Brown", "Marble tiles", 2f, 0f, 0.6f),
            ("Mat-Granite_Tiled_Beige", "Stone tiles", 3f, 0f, 0.4f),
            ("Mat-Carpet_Grey", "Grey carpet", 2f, 0f, 0.05f),
            ("Mat-Bedroom_Wall_Grey", "Bedroom wall", 3f, 0f, 0.15f),
            ("Mat-Gold_bumpy", "Bumpy gold", 1.5f, 1f, 0.6f),
        };

        /// <summary>Furniture whose shape the editor can read, by the game's mesh name.</summary>
        private static readonly (string mesh, string name)[] WantedProps =
        {
            ("ChairOffice_LOD0", "Office chair"), ("Chair", "Chair"), ("Armchair", "Armchair"), ("Sofa", "Sofa"),
            ("SM_Stool_01_LOD0", "Bar stool"), ("TableB", "Long table"), ("TableWork", "Desk"), ("CoffeeTable", "Coffee table"),
            ("Door", "Door"), ("DoorFrame", "Door frame"), ("TrashCan", "Trash can"), ("Cone", "Traffic cone"),
            ("WetFloorPlate", "Wet floor sign"), ("PortableBox_B", "Small box"), ("Monitor_", "Monitor"), ("Phone_LOD0", "Desk phone"),
            ("TabletPC", "Tablet"), ("Smartphone", "Smartphone"), ("Cup_empty", "Cup"), ("NotebookOpen", "Notebook"),
            ("PictureCollage_A", "Picture frames"), ("Building_01", "Building 1"), ("Building_02", "Building 2"), ("Building_03", "Building 3"),
        };

        /// <summary>Every scene key the game's Addressables catalog can load, sorted.</summary>
        private static List<string> CatalogScenes()
        {
            var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (var locator in Addressables.ResourceLocators)
                    foreach (var key in locator.Keys)
                    {
                        if (!(key is string name) || name.Length == 0 || name.Contains("/") || name.Length == 32) continue; // skip paths and GUIDs
                        if (locator.Locate(name, typeof(SceneInstance), out var found) && found != null && found.Count > 0) keys.Add(name);
                    }
            }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't read the Addressables catalog: " + e.Message); }
            return keys.OrderBy(k => k, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private bool _artBuilding;
        private string _artStatus = "";

        private void StartGameArtCopy()
        {
            if (_artBuilding || !CustomSession.Active) return;
            StartCoroutine(CopyGameArt());
        }

        private IEnumerator CopyGameArt()
        {
            _artBuilding = true;
            var sky = CaptureSky();
            var materials = new Dictionary<string, GameArt.MaterialRecord>();
            var props = new Dictionary<string, GameArt.PropRecord>();
            var wantedMaterials = WantedMaterials.ToDictionary(w => w.material);
            var wantedProps = WantedProps.ToDictionary(w => w.mesh);
            var clock = Stopwatch.StartNew();
            int loaded = 0;
            try
            {
                var scenes = CatalogScenes();
                var order = scenes.Where(n => !n.StartsWith("Doink", StringComparison.OrdinalIgnoreCase) && n != "levels")
                                  .Concat(scenes.Where(n => n.StartsWith("Doink", StringComparison.OrdinalIgnoreCase))).ToList();
                for (int i = 0; i < order.Count; i++)
                {
                    if (materials.Count == wantedMaterials.Count && props.Count == wantedProps.Count) break;
                    string scene = order[i];
                    _artStatus = $"Copying the game's art: scene {i + 1} of {order.Count} ({materials.Count}/{wantedMaterials.Count} materials, {props.Count}/{wantedProps.Count} props)…";
                    AsyncOperationHandle<SceneInstance> handle;
                    try
                    {
                        handle = Addressables.LoadSceneAsync(scene, LoadSceneMode.Additive);
                        handle.Completed += h =>
                        {
                            if (h.Status != AsyncOperationStatus.Succeeded) return;
                            foreach (var root in h.Result.Scene.GetRootGameObjects()) root.SetActive(false);
                        };
                    }
                    catch (Exception e)
                    {
                        Plugin.Log.LogWarning($"Game art: couldn't load {scene}: {e.Message}");
                        continue;
                    }
                    while (!handle.IsDone) yield return null;
                    RestoreSky(sky);
                    if (handle.Status != AsyncOperationStatus.Succeeded) continue;
                    loaded++;

                    foreach (var root in handle.Result.Scene.GetRootGameObjects())
                    {
                        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        {
                            foreach (var m in r.sharedMaterials)
                            {
                                if (m == null || materials.ContainsKey(m.name) || !wantedMaterials.TryGetValue(m.name, out var want)) continue;
                                try
                                {
                                    var albedo = GameArt.SaveTexture(AlbedoOf(m), false);
                                    if (albedo == null) continue;
                                    materials[m.name] = new GameArt.MaterialRecord
                                    {
                                        Key = "art-" + GameArt.SafeName(m.name).ToLowerInvariant(),
                                        Name = want.name,
                                        Albedo = albedo,
                                        Normal = GameArt.SaveTexture(NormalOf(m), true),
                                        Size = want.size, Metallic = want.metallic, Smoothness = want.smoothness,
                                        Tint = TintOf(m),
                                    };
                                }
                                catch (Exception e) { Plugin.Log.LogWarning($"Game art: couldn't copy material {m.name}: {e.Message}"); }
                            }

                            var filter = r.GetComponent<MeshFilter>();
                            var mesh = filter != null ? filter.sharedMesh : null;
                            if (mesh == null || !mesh.isReadable || props.ContainsKey(mesh.name) || !wantedProps.TryGetValue(mesh.name, out var prop)) continue;
                            // Real-size pieces only (a same-named mesh can be a broken one); skyline buildings can be big.
                            var lossy = r.transform.lossyScale;
                            var size = Vector3.Scale(mesh.bounds.size, new Vector3(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));
                            if (size.magnitude < 0.02f || size.magnitude > 400f) continue;
                            try
                            {
                                string key = "prop-" + GameArt.SafeName(mesh.name).ToLowerInvariant();
                                var bake = Matrix4x4.TRS(Vector3.zero, r.transform.rotation, lossy);
                                var rec = new GameArt.PropRecord { Key = key, Name = prop.name, MeshFile = GameArt.SaveMesh(mesh, key, bake) };
                                foreach (var m in r.sharedMaterials)
                                {
                                    if (m == null) { rec.Materials.Add(new GameArt.PropMaterial()); continue; }
                                    rec.Materials.Add(new GameArt.PropMaterial
                                    {
                                        Albedo = GameArt.SaveTexture(AlbedoOf(m), false),
                                        Normal = GameArt.SaveTexture(NormalOf(m), true, 1024),
                                        Tint = TintOf(m),
                                        Metallic = m.HasProperty("_Metallic") ? m.GetFloat("_Metallic") : 0f,
                                        Smoothness = m.HasProperty("_Smoothness") ? m.GetFloat("_Smoothness") : m.HasProperty("_Glossiness") ? m.GetFloat("_Glossiness") : 0.3f,
                                    });
                                }
                                props[mesh.name] = rec;
                            }
                            catch (Exception e) { Plugin.Log.LogWarning($"Game art: couldn't copy prop {mesh.name}: {e.Message}"); }
                        }
                    }

                    yield return null;
                    var unload = Addressables.UnloadSceneAsync(handle);
                    while (!unload.IsDone) yield return null;
                    var free = Resources.UnloadUnusedAssets();
                    while (!free.isDone) yield return null;
                    GC.Collect();
                    RestoreSky(sky);
                }

                // Keep the copies already made by an earlier run that this one didn't find again.
                foreach (var old in GameArt.Materials) if (!materials.Values.Any(m => m.Key == old.Key)) materials[old.Key] = old;
                foreach (var old in GameArt.Props) if (!props.Values.Any(p => p.Key == old.Key)) props[old.Key] = old;
                var orderedMaterials = WantedMaterials.Select(w => materials.TryGetValue(w.material, out var m) ? m : null).Where(m => m != null)
                    .Concat(materials.Values.Where(m => !WantedMaterials.Any(w => materials.TryGetValue(w.material, out var x) && x == m))).Distinct().ToList();
                var orderedProps = WantedProps.Select(w => props.TryGetValue(w.mesh, out var p) ? p : null).Where(p => p != null)
                    .Concat(props.Values.Where(p => !WantedProps.Any(w => props.TryGetValue(w.mesh, out var x) && x == p))).Distinct().ToList();
                GameArt.WriteLists(orderedMaterials, orderedProps);
                SurfaceTextures.Rescan();
                _artStatus = $"Copied {orderedMaterials.Count} materials and {orderedProps.Count} props from {loaded} scene(s) in {clock.Elapsed.TotalSeconds:0} s.";
                var missing = WantedMaterials.Where(w => !materials.ContainsKey(w.material)).Select(w => w.name)
                    .Concat(WantedProps.Where(w => !props.ContainsKey(w.mesh)).Select(w => w.name)).ToList();
                if (missing.Count > 0) _artStatus += " Not found: " + string.Join(", ", missing) + ".";
                Plugin.Log.LogInfo("Game art: " + _artStatus);
            }
            finally
            {
                RestoreSky(sky);
                _artBuilding = false;
            }
        }

        private static Texture AlbedoOf(Material m)
        {
            foreach (var p in new[] { "_BaseMap", "_MainTex", "_Base_Colour_Map" })
                if (m.HasProperty(p) && m.GetTexture(p) != null) return m.GetTexture(p);
            return null;
        }

        private static Texture NormalOf(Material m)
        {
            foreach (var p in new[] { "_BumpMap", "_Normal_Map" })
                if (m.HasProperty(p) && m.GetTexture(p) != null) return m.GetTexture(p);
            return null;
        }

        private static Color TintOf(Material m)
        {
            if (m.HasProperty("_BaseColor")) return m.GetColor("_BaseColor");
            if (m.HasProperty("_Color")) return m.GetColor("_Color");
            return Color.white;
        }

        // ---------------- sky and lighting ----------------

        private class SkyState
        {
            public Material Skybox;
            public AmbientMode AmbientMode;
            public Color Ambient, Sky, Equator, Ground, FogColor;
            public float AmbientIntensity, ReflectionIntensity, FogDensity, FogStart, FogEnd;
            public bool Fog;
            public FogMode FogMode;
            public Light Sun;
            public DefaultReflectionMode ReflectionMode;
            public Texture Reflection;
        }

        private static SkyState CaptureSky() => new SkyState
        {
            Skybox = RenderSettings.skybox,
            AmbientMode = RenderSettings.ambientMode,
            Ambient = RenderSettings.ambientLight,
            Sky = RenderSettings.ambientSkyColor,
            Equator = RenderSettings.ambientEquatorColor,
            Ground = RenderSettings.ambientGroundColor,
            AmbientIntensity = RenderSettings.ambientIntensity,
            ReflectionIntensity = RenderSettings.reflectionIntensity,
            Fog = RenderSettings.fog,
            FogMode = RenderSettings.fogMode,
            FogColor = RenderSettings.fogColor,
            FogDensity = RenderSettings.fogDensity,
            FogStart = RenderSettings.fogStartDistance,
            FogEnd = RenderSettings.fogEndDistance,
            Sun = RenderSettings.sun,
            ReflectionMode = RenderSettings.defaultReflectionMode,
            Reflection = RenderSettings.customReflectionTexture,
        };

        private static void RestoreSky(SkyState s)
        {
            if (s == null) return;
            RenderSettings.skybox = s.Skybox;
            RenderSettings.ambientMode = s.AmbientMode;
            RenderSettings.ambientLight = s.Ambient;
            RenderSettings.ambientSkyColor = s.Sky;
            RenderSettings.ambientEquatorColor = s.Equator;
            RenderSettings.ambientGroundColor = s.Ground;
            RenderSettings.ambientIntensity = s.AmbientIntensity;
            RenderSettings.reflectionIntensity = s.ReflectionIntensity;
            RenderSettings.fog = s.Fog;
            RenderSettings.fogMode = s.FogMode;
            RenderSettings.fogColor = s.FogColor;
            RenderSettings.fogDensity = s.FogDensity;
            RenderSettings.fogStartDistance = s.FogStart;
            RenderSettings.fogEndDistance = s.FogEnd;
            if (s.Sun != null) RenderSettings.sun = s.Sun;
            RenderSettings.defaultReflectionMode = s.ReflectionMode;
            RenderSettings.customReflectionTexture = s.Reflection;
            DynamicGI.UpdateEnvironment();
        }
    }
}
