using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceProviders;
using UnityEngine.SceneManagement;

namespace GTWLevelEditor
{
    /// <summary>
    /// Research probes for a full inventory of the game's art (Controls tab → Testing):
    /// the catalog listing (everything the game's Addressables catalog can load on its own, by type), and the
    /// scene sweep (every catalog scene loaded hidden one at a time, its materials, textures and meshes added to
    /// one combined inventory, then unloaded and its memory freed). Results go to BepInEx\LevelEditor\
    /// catalog-probe.txt and asset-inventory.txt; the inventory is rewritten after every scene.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _sweepStop;
        private int _sweepSet; // 0 main game, 1 Doinkler, 2 everything

        // ---------------- catalog listing ----------------

        private IEnumerator CatalogProbe()
        {
            _probing = true;
            try
            {
                _probeStatus = "Reading the game's catalog…";
                yield return null;
                var seen = new HashSet<string>();
                var rows = new List<(string type, string id, string key)>();
                foreach (var locator in Addressables.ResourceLocators)
                {
                    foreach (var key in locator.Keys)
                    {
                        if (!locator.Locate(key, null, out var found) || found == null) continue;
                        foreach (var loc in found)
                        {
                            string type = loc.ResourceType != null ? loc.ResourceType.Name : "?";
                            if (type == "IAssetBundleResource") continue; // the bundle files themselves
                            if (!seen.Add(type + "|" + loc.InternalId)) continue;
                            rows.Add((type, loc.InternalId, loc.PrimaryKey));
                        }
                    }
                }
                var report = new StringBuilder();
                report.AppendLine($"Catalog probe, {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {rows.Count} loadable item(s)");
                foreach (var g in rows.GroupBy(r => r.type).OrderByDescending(g => g.Count()))
                    report.AppendLine($"  {g.Count()} × {g.Key}");
                foreach (var g in rows.GroupBy(r => r.type).OrderByDescending(g => g.Count()))
                {
                    report.AppendLine($"\n== {g.Key} ({g.Count()})");
                    foreach (var r in g.OrderBy(r => r.id, StringComparer.OrdinalIgnoreCase))
                        report.AppendLine(r.key != r.id && !string.IsNullOrEmpty(r.key) ? $"  {r.id}   (address: {r.key})" : "  " + r.id);
                }
                WriteResearch("catalog-probe.txt", report.ToString());
                _probeStatus = $"Done: {rows.Count} catalog item(s) in catalog-probe.txt";
            }
            finally { _probing = false; }
        }

        // ---------------- scene sweep ----------------

        private class MaterialInfo
        {
            public string Name, Shader, Colour;
            public List<string> Textures = new List<string>();
            public int Uses;
            public HashSet<string> Scenes = new HashSet<string>();
        }

        private class MeshInfo
        {
            public string Name, Size, Example;
            public int Vertices, Uses;
            public bool Readable;
            public HashSet<string> Materials = new HashSet<string>();
            public HashSet<string> Scenes = new HashSet<string>();
        }

        private List<string> SweepScenes()
        {
            var all = CatalogScenes();
            bool Doinkler(string n) => n.StartsWith("Doink", StringComparison.OrdinalIgnoreCase);
            var list = _sweepSet == 0 ? all.Where(n => !Doinkler(n)).ToList() : _sweepSet == 1 ? all.Where(Doinkler).ToList() : all;
            // The scene simply called "levels" is unknown and may be large: last, so the rest is already saved.
            return list.OrderBy(n => n.Equals("levels", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ThenBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private IEnumerator SceneSweep(List<string> scenes)
        {
            _probing = true;
            _sweepStop = false;
            Application.LogCallback hook = null;
            try
            {
                var materials = new Dictionary<string, MaterialInfo>();
                var meshes = new Dictionary<string, MeshInfo>();
                var scripts = new Dictionary<string, int>();
                var sceneLines = new List<string>();
                int warnings = 0;
                hook = (message, stack, type) => { if (type != LogType.Log) warnings++; };
                Application.logMessageReceived += hook;
                var total = Stopwatch.StartNew();

                for (int i = 0; i < scenes.Count && !_sweepStop; i++)
                {
                    string scene = scenes[i];
                    _probeStatus = $"Sweeping {i + 1} of {scenes.Count}: {scene}…";
                    int warningsBefore = warnings;
                    long memStart = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    var clock = Stopwatch.StartNew();
                    AsyncOperationHandle<SceneInstance> handle = default;
                    bool started = false;
                    try
                    {
                        handle = Addressables.LoadSceneAsync(scene, LoadSceneMode.Additive);
                        started = true;
                        handle.Completed += h =>
                        {
                            if (h.Status != AsyncOperationStatus.Succeeded) return;
                            foreach (var root in h.Result.Scene.GetRootGameObjects()) root.SetActive(false);
                        };
                    }
                    catch (Exception e) { sceneLines.Add($"{scene}: couldn't start loading: {e.Message}"); }
                    if (!started) continue;
                    while (!handle.IsDone) yield return null;
                    double loadMs = clock.Elapsed.TotalMilliseconds;
                    long memLoaded = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    if (handle.Status != AsyncOperationStatus.Succeeded)
                    {
                        sceneLines.Add($"{scene}: failed to load after {loadMs:0} ms: {handle.OperationException?.Message}");
                        continue;
                    }

                    int newMaterials = 0, newMeshes = 0, renderers = 0;
                    foreach (var root in handle.Result.Scene.GetRootGameObjects())
                    {
                        foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        {
                            renderers++;
                            var mats = r.sharedMaterials.Where(m => m != null).ToList();
                            foreach (var m in mats)
                            {
                                string key = m.name + "|" + (m.shader != null ? m.shader.name : "");
                                if (!materials.TryGetValue(key, out var info))
                                {
                                    info = new MaterialInfo
                                    {
                                        Name = m.name,
                                        Shader = m.shader != null ? m.shader.name : "no shader",
                                        Colour = m.HasProperty("_BaseColor") ? "#" + ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor")) : "",
                                    };
                                    foreach (var prop in m.GetTexturePropertyNames())
                                    {
                                        var t = m.GetTexture(prop);
                                        if (t != null) info.Textures.Add($"{prop}={t.name} {t.width}x{t.height}");
                                    }
                                    materials[key] = info;
                                    newMaterials++;
                                }
                                info.Uses++;
                                info.Scenes.Add(scene);
                            }
                            var filter = r.GetComponent<MeshFilter>();
                            var mesh = filter != null ? filter.sharedMesh : (r as SkinnedMeshRenderer)?.sharedMesh;
                            if (mesh == null) continue;
                            string meshKey = mesh.name + "|" + mesh.vertexCount;
                            if (!meshes.TryGetValue(meshKey, out var mi))
                            {
                                var size = mesh.bounds.size;
                                mi = new MeshInfo
                                {
                                    Name = mesh.name,
                                    Vertices = mesh.vertexCount,
                                    Readable = mesh.isReadable,
                                    Size = $"{size.x:0.##} x {size.y:0.##} x {size.z:0.##}",
                                    Example = PathOf(r.transform),
                                };
                                meshes[meshKey] = mi;
                                newMeshes++;
                            }
                            mi.Uses++;
                            mi.Scenes.Add(scene);
                            foreach (var m in mats) mi.Materials.Add(m.name);
                        }
                        foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                            if (mb != null) { string t = mb.GetType().FullName; scripts[t] = scripts.TryGetValue(t, out var n) ? n + 1 : 1; }
                    }

                    yield return null;
                    var unload = Addressables.UnloadSceneAsync(handle);
                    while (!unload.IsDone) yield return null;
                    var free = Resources.UnloadUnusedAssets();
                    while (!free.isDone) yield return null;
                    GC.Collect();
                    long memEnd = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                    sceneLines.Add($"{scene}: loaded in {loadMs:0} ms, +{(memLoaded - memStart) / 1048576.0:0} MB while loaded, {(memEnd - memStart) / 1048576.0:+0;-0} MB left after freeing; " +
                                   $"{renderers} renderer(s), {newMaterials} new material(s), {newMeshes} new mesh(es), {warnings - warningsBefore} warning(s)");
                    WriteInventory(scenes, i + 1, total.Elapsed, sceneLines, materials, meshes, scripts, warnings);
                }

                _probeStatus = (_sweepStop ? "Stopped" : "Done") + $": {sceneLines.Count} scene(s), {materials.Count} materials, {meshes.Count} meshes in asset-inventory.txt";
            }
            finally
            {
                if (hook != null) Application.logMessageReceived -= hook;
                _probing = false;
            }
        }

        private static string PathOf(Transform t)
        {
            var parts = new List<string>();
            for (int i = 0; t != null && i < 4; i++, t = t.parent) parts.Insert(0, t.name);
            return string.Join("/", parts);
        }

        private void WriteInventory(List<string> scenes, int done, TimeSpan elapsed, List<string> sceneLines,
                                    Dictionary<string, MaterialInfo> materials, Dictionary<string, MeshInfo> meshes,
                                    Dictionary<string, int> scripts, int warnings)
        {
            var r = new StringBuilder();
            r.AppendLine($"Asset inventory, {DateTime.Now:yyyy-MM-dd HH:mm:ss}: {done} of {scenes.Count} scene(s) swept in {elapsed.TotalMinutes:0.0} min, {warnings} warning(s) logged.");
            r.AppendLine($"{materials.Count} material(s), {meshes.Count} mesh(es) ({meshes.Values.Count(m => m.Readable && !IsMerged(m))} readable, not merged).");

            r.AppendLine("\n== Scenes");
            foreach (var l in sceneLines) r.AppendLine("  " + l);

            r.AppendLine("\n== Materials (most used first): uses | scenes | shader | colour | textures");
            foreach (var m in materials.Values.OrderByDescending(m => m.Uses))
                r.AppendLine($"  {m.Name} | {m.Uses}× in {m.Scenes.Count} scene(s) | {m.Shader} | {m.Colour} | {string.Join(", ", m.Textures)}");

            r.AppendLine("\n== Props: readable meshes that aren't merged level geometry (could become placeable pieces)");
            foreach (var m in meshes.Values.Where(m => m.Readable && !IsMerged(m)).OrderByDescending(m => m.Uses))
                r.AppendLine($"  {m.Name} | {m.Vertices} verts | {m.Size} m | {m.Uses}× in {m.Scenes.Count} scene(s) | materials: {string.Join(", ", m.Materials.Take(6))} | e.g. {m.Example}");

            r.AppendLine("\n== Other meshes (not readable, or merged level geometry)");
            foreach (var m in meshes.Values.Where(m => !m.Readable || IsMerged(m)).OrderByDescending(m => m.Uses))
                r.AppendLine($"  {m.Name} | {m.Vertices} verts | {m.Size} m | readable {m.Readable} | {m.Uses}× in {m.Scenes.Count} scene(s) | e.g. {m.Example}");

            r.AppendLine("\n== Game scripts (counts across all scenes)");
            foreach (var kv in scripts.OrderByDescending(k => k.Value)) r.AppendLine($"  {kv.Value}×  {kv.Key}");

            WriteResearch("asset-inventory.txt", r.ToString());
        }

        /// <summary>Level geometry baked together at build time, or leftovers of the level-building tool.</summary>
        private static bool IsMerged(MeshInfo m) =>
            m.Name.StartsWith("Combined Mesh") || m.Name.StartsWith("pb_Mesh") || m.Name.Length == 0;

        private static void WriteResearch(string fileName, string text)
        {
            try
            {
                var file = Path.Combine(Paths.BepInExRootPath, "LevelEditor", fileName);
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text);
            }
            catch (Exception e) { Plugin.Log.LogWarning($"Couldn't write {fileName}: {e.Message}"); }
        }

        /// <summary>The research part of the Testing section: catalog listing and scene sweep.</summary>
        private void DrawResearchProbes()
        {
            GUILayout.Space(6);
            GUILayout.Label("Catalog listing: everything the game can load on its own, by type (textures, materials, models, skies, scenes). Writes catalog-probe.txt.", Theme.Hint);
            GUI.enabled = !_probing && CustomSession.Active;
            if (GUILayout.Button("List the game's asset catalog")) StartCoroutine(CatalogProbe());
            GUI.enabled = true;

            GUILayout.Space(6);
            GUILayout.Label("Scene sweep: loads every scene hidden, one at a time, and builds one inventory of every material, texture and mesh (props flagged), saved after each scene to asset-inventory.txt. Takes a few seconds per scene and a lot of memory while each is loaded.", Theme.Hint);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Scenes", GUILayout.Width(70));
            _sweepSet = GUILayout.Toolbar(_sweepSet, new[] { "Main game", "Doinkler", "Everything" }, Theme.Segment);
            GUILayout.EndHorizontal();
            if (_probing && _probeStatus.StartsWith("Sweeping"))
            {
                if (GUILayout.Button("Stop after this scene", Theme.DangerButton)) _sweepStop = true;
            }
            else
            {
                GUI.enabled = !_probing && CustomSession.Active;
                if (GUILayout.Button("Sweep the scenes")) StartCoroutine(SceneSweep(SweepScenes()));
                GUI.enabled = true;
            }
        }
    }
}
