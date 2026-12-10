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
    /// A one-off probe (Controls tab → Testing): asks every loaded, non-scene asset bundle for all of its
    /// materials, models (prefabs) and meshes, without names, in the background, and writes what came back,
    /// how long it took and how much memory it used to BepInEx\LevelEditor\bundle-probe.txt. It answers
    /// whether the game's level surfaces and pieces can be reached from the bundles an editor session has loaded.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _probing;
        private string _probeStatus = "";

        private void StartBundleProbe()
        {
            if (_probing) return;
            StartCoroutine(BundleProbe());
        }

        private IEnumerator BundleProbe()
        {
            _probing = true;
            _probeStatus = "Probing the game's bundles…";
            var report = new StringBuilder();
            var file = Path.Combine(Paths.BepInExRootPath, "LevelEditor", "bundle-probe.txt");
            report.AppendLine($"Bundle probe, {DateTime.Now:yyyy-MM-dd HH:mm:ss}, world {CustomSession.Environment + 1} ({CustomSession.WorldName(CustomSession.Environment)})");

            var bundles = AssetBundle.GetAllLoadedAssetBundles().Where(b => b != null).ToList();
            report.AppendLine($"\nBundles the game had loaded: {(bundles.Count == 0 ? "none" : string.Join(", ", bundles.Select(x => x.name)))}");

            // An editor session loads none of the art bundles (only level sections do), so open the shared ones
            // here, dependencies first, and close them again at the end so the game can load them itself later.
            var opened = new List<AssetBundle>();
            string folder = Path.Combine(Application.streamingAssetsPath, "aa", "StandaloneWindows64");
            var wanted = new[] { "_unitybuiltinassets.bundle", "_monoscripts.bundle", "all-shared_assets_all.bundle",
                                 "mainstoryanddoinklerspecial-shared_assets_all.bundle", "mainstory-shared_assets_all.bundle" };
            string[] files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.bundle") : new string[0];
            foreach (var suffix in wanted)
            {
                var path = files.FirstOrDefault(f => Path.GetFileName(f).EndsWith(suffix, StringComparison.OrdinalIgnoreCase));
                if (path == null) { report.AppendLine($"  (no file ending {suffix})"); continue; }
                if (bundles.Any(x => string.Equals(x.name, Path.GetFileName(path), StringComparison.OrdinalIgnoreCase))) continue;
                _probeStatus = $"Opening {Path.GetFileName(path)}…";
                var clock = Stopwatch.StartNew();
                var open = AssetBundle.LoadFromFileAsync(path);
                while (!open.isDone) yield return null;
                if (open.assetBundle == null) { report.AppendLine($"  couldn't open {Path.GetFileName(path)}"); continue; }
                opened.Add(open.assetBundle);
                bundles.Add(open.assetBundle);
                report.AppendLine($"  opened {Path.GetFileName(path)} in {clock.Elapsed.TotalMilliseconds:0} ms");
            }
            report.AppendLine("\nBundles probed:");
            foreach (var b in bundles)
            {
                int names = 0;
                if (!b.isStreamedSceneAssetBundle) { try { names = b.GetAllAssetNames().Length; } catch { } }
                report.AppendLine($"  {b.name}  {(b.isStreamedSceneAssetBundle ? "scenes: " + string.Join(", ", SafeScenePaths(b)) : $"assets, {names} listed by name")}");
            }

            long monoBefore = GC.GetTotalMemory(false);
            long unityBefore = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var total = Stopwatch.StartNew();
            report.AppendLine($"Unity memory before loading assets: {unityBefore / 1048576.0:0} MB");

            // Asking a bundle for "all materials" only returns the ones it names, so load each named item instead.
            foreach (var bundle in bundles)
            {
                if (bundle.isStreamedSceneAssetBundle) continue;
                string[] names;
                try { names = bundle.GetAllAssetNames(); }
                catch { names = new string[0]; }
                report.AppendLine($"\n== {bundle.name}: {names.Length} named item(s)");
                foreach (var name in names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase))
                {
                    _probeStatus = $"Probing {bundle.name}: {Path.GetFileName(name)}…";
                    var clock = Stopwatch.StartNew();
                    AssetBundleRequest request = null;
                    try { request = bundle.LoadAssetAsync(name); }
                    catch (Exception e) { report.AppendLine($"  {name}  — failed: {e.Message}"); continue; }
                    while (!request.isDone) yield return null;
                    var asset = request.asset;
                    string what = asset == null ? "nothing loaded" : asset.GetType().Name + " | " + Describe(new[] { asset }).FirstOrDefault();
                    if (asset is GameObject go) what += " | materials: " + string.Join(", ", go.GetComponentsInChildren<Renderer>(true)
                        .SelectMany(r => r.sharedMaterials).Where(m => m != null).Select(m => m.name).Distinct().Take(12));
                    report.AppendLine($"  {name}  ({clock.Elapsed.TotalMilliseconds:0} ms)\n      {what}");
                    yield return null;
                }
            }

            // Every scene the game's Addressables catalog can load: Doinkler and main-story sections alike.
            var scenes = CatalogScenes();
            report.AppendLine($"\n== {scenes.Count} scene(s) in the game's catalog");
            foreach (var scene in scenes) report.AppendLine("  " + scene);

            long monoAfter = GC.GetTotalMemory(false);
            long unityAfter = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            // Close what the probe opened, with everything loaded from it, so nothing lingers or clashes later.
            foreach (var b in opened) if (b != null) b.Unload(true);
            report.AppendLine($"\nClosed the {opened.Count} bundle(s) the probe opened.");
            string summary = $"Done in {total.Elapsed.TotalSeconds:0.0} s. Memory: Unity {(unityAfter - unityBefore) / 1048576.0:+0;-0} MB " +
                             $"(0 means the game doesn't report it), scripts {(monoAfter - monoBefore) / 1048576.0:+0.0;-0.0} MB.";
            report.Insert(0, summary + "\n");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, report.ToString());
                _probeStatus = summary + " Results: BepInEx\\LevelEditor\\bundle-probe.txt";
            }
            catch (Exception e)
            {
                _probeStatus = "Couldn't write the results: " + e.Message;
            }
            Plugin.Log.LogInfo("Bundle probe: " + _probeStatus);
            _probing = false;
        }

        private static IEnumerable<string> SafeScenePaths(AssetBundle b)
        {
            try { return b.GetAllScenePaths().Select(Path.GetFileNameWithoutExtension).Take(40); }
            catch { return new[] { "?" }; }
        }

        private static IEnumerable<string> Describe(UnityEngine.Object[] assets)
        {
            foreach (var a in assets)
            {
                if (a == null) continue;
                switch (a)
                {
                    case Material m:
                    {
                        var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null;
                        var normal = m.HasProperty("_BumpMap") ? m.GetTexture("_BumpMap") : null;
                        string colour = m.HasProperty("_BaseColor") ? ColorUtility.ToHtmlStringRGB(m.GetColor("_BaseColor")) : "";
                        yield return $"{m.name} | {(m.shader != null ? m.shader.name : "no shader")} | " +
                                     $"{(tex != null ? $"{tex.name} {tex.width}x{tex.height}" : "no texture")}" +
                                     $"{(normal != null ? " + normal" : "")}{(colour.Length > 0 ? " #" + colour : "")}";
                        break;
                    }
                    case GameObject g:
                    {
                        var renderers = g.GetComponentsInChildren<Renderer>(true);
                        var colliders = g.GetComponentsInChildren<Collider>(true).Length;
                        var scripts = g.GetComponentsInChildren<MonoBehaviour>(true).Where(s => s != null).Select(s => s.GetType().Name).Distinct().Take(6);
                        var meshes = g.GetComponentsInChildren<MeshFilter>(true).Where(f => f.sharedMesh != null).Select(f => f.sharedMesh.name).Distinct().Take(4);
                        yield return $"{g.name} | {renderers.Length} renderer(s), {colliders} collider(s) | meshes: {string.Join(", ", meshes)} | scripts: {string.Join(", ", scripts)}";
                        break;
                    }
                    case Mesh mesh:
                        yield return $"{mesh.name} | {mesh.vertexCount} verts | {mesh.bounds.size.x:0.##} x {mesh.bounds.size.y:0.##} x {mesh.bounds.size.z:0.##} | readable {mesh.isReadable}";
                        break;
                    default:
                        yield return a.name;
                        break;
                }
            }
        }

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

        // ---------------- level section probe ----------------

        private int _probeSection;
        private bool _probeMainGame;
        private List<string> _mainGameScenes;

        /// <summary>The current world's level sections (scene names), as its section loader lists them.</summary>
        private static List<string> SectionNames()
        {
            var loader = FindFirstObjectByType<Isto.GTW.SectionLoading.SectionLoader>(FindObjectsInactive.Include);
            var sections = loader != null && loader.SectionData != null ? loader.SectionData.levelSections : null;
            return sections != null ? sections.Select(x => x.sceneName).ToList() : new List<string>();
        }

        /// <summary>
        /// Loads one level section into the empty world through Addressables (as the game's own loader does),
        /// switches its objects off the moment it arrives, lists every material and mesh it uses, its top-level
        /// pieces and its game scripts, then unloads it. Warnings and errors logged meanwhile are recorded too.
        /// Results: BepInEx\LevelEditor\section-probe-NAME.txt.
        /// </summary>
        private IEnumerator SectionProbe(string sceneName)
        {
            _probing = true;
            Application.LogCallback hook = null;
            var inner = SectionProbeSteps(sceneName, h => hook = h);
            try
            {
                while (true)
                {
                    object step;
                    try
                    {
                        if (!inner.MoveNext()) break;
                        step = inner.Current;
                    }
                    catch (Exception e)
                    {
                        _probeStatus = "The probe failed: " + e.Message + " (details in LogOutput.log)";
                        Plugin.Log.LogError("Section probe failed: " + e);
                        break;
                    }
                    yield return step;
                }
            }
            finally
            {
                if (hook != null) Application.logMessageReceived -= hook;
                _probing = false;
            }
        }

        private IEnumerator SectionProbeSteps(string sceneName, Action<Application.LogCallback> registerHook)
        {
            _probeStatus = $"Loading section {sceneName}…";
            var report = new StringBuilder();
            var logged = new List<string>();
            Application.LogCallback hook = (message, stack, type) =>
            {
                if (type != LogType.Log) logged.Add($"{type}: {message}");
            };
            Application.logMessageReceived += hook;
            registerHook(hook);

            long memStart = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
            var clock = Stopwatch.StartNew();
            AsyncOperationHandle<SceneInstance> handle = default;
            bool started = false;
            int switchedOff = 0;
            try
            {
                handle = Addressables.LoadSceneAsync(sceneName, LoadSceneMode.Additive);
                started = true;
                handle.Completed += h =>
                {
                    if (h.Status != AsyncOperationStatus.Succeeded) return;
                    foreach (var root in h.Result.Scene.GetRootGameObjects())
                        if (root.activeSelf) { root.SetActive(false); switchedOff++; }
                };
            }
            catch (Exception e) { report.AppendLine("Loading failed to start: " + e); }
            if (started) while (!handle.IsDone) yield return null;
            double loadMs = clock.Elapsed.TotalMilliseconds;
            long memLoaded = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();

            if (started && handle.Status == AsyncOperationStatus.Succeeded)
            {
                var scene = handle.Result.Scene;
                var roots = scene.GetRootGameObjects();
                report.AppendLine($"Loaded {sceneName} in {loadMs:0} ms, memory {(memLoaded - memStart) / 1048576.0:+0;-0} MB. {roots.Length} top-level object(s), {switchedOff} switched off on arrival.");

                var materials = new Dictionary<Material, int>();
                var meshes = new Dictionary<Mesh, int>();
                var scripts = new Dictionary<string, int>();
                var pieces = new List<string>();
                foreach (var root in roots)
                {
                    foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                        foreach (var m in r.sharedMaterials)
                            if (m != null) materials[m] = materials.TryGetValue(m, out var n) ? n + 1 : 1;
                    foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
                        if (f.sharedMesh != null) meshes[f.sharedMesh] = meshes.TryGetValue(f.sharedMesh, out var n) ? n + 1 : 1;
                    foreach (var mb in root.GetComponentsInChildren<MonoBehaviour>(true))
                        if (mb != null) { string t = mb.GetType().FullName; scripts[t] = scripts.TryGetValue(t, out var n) ? n + 1 : 1; }
                    pieces.Add($"{root.name} ({root.transform.childCount} children)");
                    foreach (Transform child in root.transform)
                        if (pieces.Count < 300) pieces.Add($"  {child.name}  ({child.GetComponentsInChildren<Renderer>(true).Length} renderer(s))");
                }
                report.AppendLine($"\n== {materials.Count} material(s), with how many renderers use each");
                foreach (var kv in materials.OrderByDescending(k => k.Value))
                    report.AppendLine($"  {kv.Value}×  " + Describe(new UnityEngine.Object[] { kv.Key }).First());
                report.AppendLine($"\n== {meshes.Count} mesh(es), with how many objects use each");
                foreach (var kv in meshes.OrderByDescending(k => k.Value))
                    report.AppendLine($"  {kv.Value}×  " + Describe(new UnityEngine.Object[] { kv.Key }).First());
                report.AppendLine($"\n== {scripts.Count} kind(s) of game script");
                foreach (var kv in scripts.OrderByDescending(k => k.Value)) report.AppendLine($"  {kv.Value}×  {kv.Key}");
                report.AppendLine("\n== Top-level objects and their children (first 300 lines)");
                foreach (var p in pieces) report.AppendLine("  " + p);

                WriteSectionProbe(sceneName, report, logged, "(written before unloading)");
                yield return null;
                _probeStatus = $"Unloading section {sceneName}…";
                var unloadClock = Stopwatch.StartNew();
                var unload = Addressables.UnloadSceneAsync(handle);
                while (!unload.IsDone) yield return null;
                long memEnd = UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong();
                // The unload handle releases itself when done, so its status can't be read afterwards.
                report.AppendLine($"\nUnloaded in {unloadClock.Elapsed.TotalMilliseconds:0} ms; memory now {(memEnd - memStart) / 1048576.0:+0;-0} MB compared with before loading.");
            }
            else if (started)
            {
                report.AppendLine($"Loading {sceneName} failed after {loadMs:0} ms: {handle.OperationException}");
            }

            WriteSectionProbe(sceneName, report, logged, "");
            _probeStatus = $"Done: section-probe-{sceneName}.txt in BepInEx\\LevelEditor";
            Plugin.Log.LogInfo("Section probe: " + _probeStatus);
        }

        private void WriteSectionProbe(string sceneName, StringBuilder report, List<string> logged, string note)
        {
            string file = Path.Combine(Paths.BepInExRootPath, "LevelEditor", $"section-probe-{sceneName}.txt");
            var text = new StringBuilder();
            text.AppendLine($"Section probe, {DateTime.Now:yyyy-MM-dd HH:mm:ss}, world {CustomSession.Environment + 1} ({CustomSession.WorldName(CustomSession.Environment)}) {note}");
            text.Append(report);
            text.AppendLine($"\n== {logged.Count} warning(s)/error(s) logged during the probe");
            foreach (var l in logged.Take(200)) text.AppendLine("  " + l);
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(file));
                File.WriteAllText(file, text.ToString());
            }
            catch (Exception e) { _probeStatus = "Couldn't write the results: " + e.Message; }
        }

        /// <summary>The Testing section of the Controls tab.</summary>
        private void DrawProbeSection()
        {
            Theme.Section("Testing");
            BeginCard();
            GUILayout.Label("Opens the game's shared art bundles, loads and describes each item they name, lists every scene in the game's catalog, and writes it all to BepInEx\\LevelEditor\\bundle-probe.txt. It can take a while and use a lot of memory; the game keeps running meanwhile.", Theme.Hint);
            GUI.enabled = !_probing && CustomSession.Active;
            if (GUILayout.Button(_probing ? "Probing…" : "Probe the game's art bundles")) StartBundleProbe();
            GUI.enabled = true;
            GUILayout.BeginHorizontal();
            GUILayout.Label("Sections from", GUILayout.Width(110));
            int from = GUILayout.Toolbar(_probeMainGame ? 1 : 0, new[] { "This world", "Main game" }, Theme.Segment);
            if ((from == 1) != _probeMainGame) { _probeMainGame = from == 1; _probeSection = 0; }
            GUILayout.EndHorizontal();
            if (_probeMainGame && _mainGameScenes == null && CustomSession.Active)
                _mainGameScenes = CatalogScenes().Where(n => !n.StartsWith("Doink", StringComparison.OrdinalIgnoreCase)).ToList();
            var sections = !CustomSession.Active ? new List<string>() : _probeMainGame ? _mainGameScenes : SectionNames();
            if (sections.Count > 0)
            {
                _probeSection = Mathf.Clamp(_probeSection, 0, sections.Count - 1);
                GUILayout.Space(4);
                GUILayout.Label("Loads one of this world's level sections hidden, lists the materials, meshes and game scripts it holds, then unloads it.", Theme.Hint);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("‹", Theme.GhostButton, GUILayout.Width(32))) _probeSection = (_probeSection + sections.Count - 1) % sections.Count;
                GUILayout.Label($"{_probeSection + 1} of {sections.Count}: {sections[_probeSection]}", GUILayout.ExpandWidth(true));
                if (GUILayout.Button("›", Theme.GhostButton, GUILayout.Width(32))) _probeSection = (_probeSection + 1) % sections.Count;
                GUILayout.EndHorizontal();
                GUI.enabled = !_probing;
                if (GUILayout.Button(_probing ? "Probing…" : "Probe this level section")) StartCoroutine(SectionProbe(sections[_probeSection]));
                GUI.enabled = true;
            }
            else if (CustomSession.Active) GUILayout.Label(_probeMainGame ? "No main-game scenes found in the catalog." : "No level sections found for this world.", Theme.Hint);
            DrawResearchProbes();
            if (_probeStatus.Length > 0) GUILayout.Label(_probeStatus, Theme.Hint);
            EndCard();
        }
    }
}
