using System.IO;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;
using Isto.GTW.LevelFeatures;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GTWLevelEditor
{
    [BepInPlugin(Guid, "GTW Level Editor", Version)]
    public class Plugin : BaseUnityPlugin
    {
        public const string Guid = "com.Dullfin.GTWLevelEditor";
        public const string Version = "0.10.0";

        internal static ManualLogSource Log;

        /// <summary>Loads AssetsTools.NET (MIT), embedded in this DLL, the first time it's needed.</summary>
        private static System.Reflection.Assembly ResolveEmbedded(object sender, System.ResolveEventArgs args)
        {
            if (!args.Name.StartsWith("AssetsTools.NET")) return null;
            using (var stream = typeof(Plugin).Assembly.GetManifestResourceStream("AssetsTools.NET.dll"))
            {
                if (stream == null) return null;
                var bytes = new byte[stream.Length];
                int read = 0;
                while (read < bytes.Length) read += stream.Read(bytes, read, bytes.Length - read);
                return System.Reflection.Assembly.Load(bytes);
            }
        }
        private Harmony _harmony;

        private void Awake()
        {
            Log = Logger;
            System.AppDomain.CurrentDomain.AssemblyResolve += ResolveEmbedded;

            // The editor lives on its own object: some games destroy BepInEx's manager object.
            var host = new GameObject("GTWLevelEditor");
            host.hideFlags = HideFlags.HideAndDontSave;
            DontDestroyOnLoad(host);
            var editor = host.AddComponent<LevelEditorController>();
            editor.ToggleEditorKey = Config.Bind("Keys", "ToggleEditor", new KeyboardShortcut(KeyCode.F8),
                "Switch between editing and playing the level.");
            editor.CursorModeKey = Config.Bind("Keys", "TogglePanel", new KeyboardShortcut(KeyCode.Tab),
                "While editing: show the mouse cursor and the save/load/properties panel.");
            EditorKeys.Bind(Config);
            editor.FlyVerticalSpeed = Config.Bind("Editor", "FlyVerticalSpeed", 8f,
                "Speed in m/s when flying up (Space) or down (Left Alt) in the editor.");
            editor.PanelSize = Config.Bind("Editor", "PanelSize", new Vector2(440f, 640f),
                "Size of the mouse-mode panel. Drag its bottom-right corner to change this.");
            editor.HelpPosition = Config.Bind("Editor", "HelpWindowPosition", new Vector2(10f, 10f),
                "Screen position of the help window. Drag it while the panel is open to change this.");
            editor.HelpCompact = Config.Bind("Editor", "HelpWindowCompact", false,
                "Show only the status line in the help window.");
            editor.ShowTiming = Config.Bind("Editor", "ShowEditorTiming", false,
                "Show how long the editor takes each frame, top-left of the screen (also in the panel's Controls tab).");
            editor.HidePlayerInEditor = Config.Bind("Editor", "HidePlayerInEditor", false,
                "Hide your character while editing so it doesn't block the view (toggle in game with H).");
            editor.ShowHelpWindow = Config.Bind("Editor", "ShowControlsWindow", true,
                "Show the floating Controls window while editing. Close it with its Ã— button; reopen it from the panel's Controls tab.");
            editor.DockedLayout = Config.Bind("Editor", "DockedLayout", true,
                "While editing: object bar in a toolbar across the top, the panel docked on the right, and the game view in the space left over.");
            editor.GridSize = Config.Bind("Editor", "GridSize", 0.5f,
                "Snapping grid size in metres (0.25, 0.5, 1 or 2 from the panel's Controls tab).");
            editor.ObjectSnap = Config.Bind("Editor", "SnapToObjects", true,
                "While snapping, lock pieces flush against nearby objects' faces and line them up with their edges and centres.");
            editor.TopBarKinds = Config.Bind("Editor", "TopBarObjects", "Platform, Ramp, Wedge, JumpPad, Bumper, Launcher, Checkpoint",
                "The objects shown in the top bar, in order (pin and unpin them in the panel's Place tab). Every object is in the Place tab and on its number key either way.");
            editor.ShowRespawnCount = Config.Bind("Play", "ShowRespawnCount", true,
                "Show how many times you've gone back to a checkpoint this run (the respawn key, kill zones, the kill height) below the personal best.");
            editor.ShowAllJumpArcs = Config.Bind("Editor", "ShowAllJumpArcs", false,
                "While editing, draw the jump arc of every jump pad, Jump pad surface and cog, not only the selected one.");
            editor.GridSnap = Config.Bind("Editor", "GridSnap", false,
                "Start with grid snapping on (0.5 m steps, 15Â° turns). Toggle in game with G.");
            editor.UiScale = Config.Bind("Editor", "UiScale", 1f,
                "Size of the editor UI. 1 = sized for the screen height (the same proportion at 1080p and 4K); 1.25 = 25% bigger.");
            editor.LevelsDirectory = Path.Combine(Paths.BepInExRootPath, "LevelEditor", "Levels");
            editor.PrefabsDirectory = Path.Combine(Paths.BepInExRootPath, "LevelEditor", "Prefabs");

            _harmony = new Harmony(Guid);
            _harmony.PatchAll(typeof(Plugin).Assembly);
            Log.LogInfo($"GTW Level Editor {Version} loaded. Press {editor.ToggleEditorKey.Value} in a level to start editing.");
        }
    }

    /// <summary>The game's "restart from the beginning" goes to our Start pad when a custom level has one.</summary>
    [HarmonyPatch(typeof(CheckpointManager), nameof(CheckpointManager.RespawnAtStartingCheckpoint))]
    internal static class RespawnAtStartingCheckpointPatch
    {
        private static bool Prefix(ref bool __result)
        {
            var editor = LevelEditorController.Instance;
            if (editor != null && editor.TryRestartFromStart())
            {
                __result = true;
                return false;
            }
            return true;
        }
    }
}
