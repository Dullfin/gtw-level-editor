using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The Game ramps library in the Prefabs tab: the game's own ramp kit, read from its level files on a
    /// background task (RampKit) into this PC's copy of the game's art, shown grouped by family with pictures,
    /// and placed with a click like a prefab, on the Doinkler dev grid surface.
    /// </summary>
    public partial class LevelEditorController
    {
        private const string RampPathPrefix = "ramp:";
        private const string DevGridKey = "art-mat-probuilder_default_urp";

        private Task<List<RampKit.Piece>> _rampJob;
        private volatile List<string> _modelsRead;
        private volatile string _rampStatus = "";
        private List<PrefabEntry> _rampEntries;
        private readonly HashSet<string> _openRampFamilies = new HashSet<string>();

        private bool RampJobRunning => _rampJob != null && !_rampJob.IsCompleted;

        /// <summary>Starts reading the ramp kit from the game's Doinkler level files, off the main thread.</summary>
        private void StartRampKitRead()
        {
            if (RampJobRunning) return;
            string folder = Path.Combine(Application.streamingAssetsPath, "aa", "StandaloneWindows64");
            if (!Directory.Exists(folder)) { _rampStatus = "The game's level files weren't found."; return; }
            var bundles = Directory.GetFiles(folder, "doinkler*_scenes_all.bundle").OrderBy(f => f).ToList();
            string output = GameArt.RampFolder, models = GameModels.Folder;
            _rampStatus = "Reading the game's ramps…";
            _rampJob = Task.Run(() =>
            {
                var pieces = RampKit.Extract(bundles, output, s => _rampStatus = s);
                // The real models for the editor's bumper, jump pad, slingshots, cog and pendulum come from the same files.
                _modelsRead = ModelKit.Extract(bundles, models, s => _rampStatus = s);
                return pieces;
            });
        }

        /// <summary>Called every frame: saves the ramp list once the background read finishes.</summary>
        private void UpdateRampKitRead()
        {
            if (_rampJob == null || !_rampJob.IsCompleted) return;
            var job = _rampJob;
            _rampJob = null;
            if (job.IsFaulted)
            {
                _rampStatus = "Reading the game's ramps failed: " + job.Exception?.GetBaseException().Message;
                Plugin.Log.LogError("Ramp kit: " + job.Exception);
                return;
            }
            var pieces = job.Result;
            GameArt.WriteRamps(pieces.Select(p => new GameArt.RampRecord
            {
                Key = p.Key, Name = p.Name, Family = p.Family, MeshFile = p.MeshFile,
                Scale = new Vector3(p.Scale.X, p.Scale.Y, p.Scale.Z), Uses = p.Uses,
                Rotation = new Quaternion(p.Rotation.X, p.Rotation.Y, p.Rotation.Z, p.Rotation.W),
            }));
            _rampEntries = null;
            foreach (var key in _thumbs.Keys.Where(k => k.StartsWith(RampPathPrefix)).ToList()) ForgetPrefabThumb(key);
            GameModels.Reload();
            // Reload destroyed the meshes placed pieces were showing: give them the new copy.
            foreach (var o in _objects) if (o != null) o.ReapplyGameModel();
            if (_ghost != null) _ghost.ReapplyGameModel();
            var models = _modelsRead;
            _rampStatus = $"Read {pieces.Count} ramp pieces" + (models != null && models.Count > 0 ? $" and {models.Count} game models ({string.Join(", ", models)})" : "")
                        + ". Turn a model on for a piece with \"Use the game's model\" in the Object tab.";
            Plugin.Log.LogInfo("Ramp kit: " + _rampStatus);
        }

        /// <summary>A game ramp as prefab data: one Game ramp piece at its usual size, its base on the origin, on the dev grid.</summary>
        private static LevelData RampPrefabData(PrefabEntry entry)
        {
            string key = entry.Path.Substring(RampPathPrefix.Length);
            var record = GameArt.FindRamp(key);
            var mesh = record != null ? GameArt.LoadRampMesh(record.MeshFile) : null;
            var d = LevelObjectData.CreateDefault(ObjectKind.GameRamp);
            d.prop = key;
            d.scale = record != null ? record.Scale : Vector3.one;
            // Stand it the way the game had it (many pieces are modelled on their side), minus its compass heading.
            var turn = record != null ? Upright(record.Rotation) : Quaternion.identity;
            d.rotation = turn.eulerAngles;
            d.position = new Vector3(0f, mesh != null ? -LowestPoint(mesh.bounds, d.scale, turn) : 0.5f, 0f);
            if (GameArt.Materials.Any(m => m.Key == DevGridKey)) { d.texture = DevGridKey; d.textureSize = 1f; }
            return new LevelData { name = entry.Name, objects = new List<LevelObjectData> { d } };
        }

        /// <summary>The game's turn without its heading: tilt and roll kept, then spun about the vertical so it faces +Z.</summary>
        private static Quaternion Upright(Quaternion q)
        {
            var forward = q * Vector3.forward;
            var flat = new Vector3(forward.x, 0f, forward.z);
            if (flat.sqrMagnitude < 1e-4f)
            {
                var right = q * Vector3.right; // pointing straight up or down: use its side instead
                flat = new Vector3(right.x, 0f, right.z);
                if (flat.sqrMagnitude < 1e-4f) return q;
                return Quaternion.Inverse(Quaternion.LookRotation(Quaternion.Euler(0f, -90f, 0f) * flat.normalized)) * q;
            }
            return Quaternion.Inverse(Quaternion.LookRotation(flat.normalized)) * q;
        }

        /// <summary>The lowest point of the mesh's box once sized and turned: how far to lift it so it rests on the surface.</summary>
        private static float LowestPoint(Bounds b, Vector3 scale, Quaternion turn)
        {
            float min = float.MaxValue;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                min = Mathf.Min(min, (turn * Vector3.Scale(corner, scale)).y);
            }
            return min;
        }

        private List<PrefabEntry> RampEntries()
        {
            if (_rampEntries != null && _rampEntries.Count == GameArt.Ramps.Count) return _rampEntries;
            _rampEntries = GameArt.Ramps.Select(r => new PrefabEntry { Name = r.Name, Rel = r.Family, Path = RampPathPrefix + r.Key, Stamp = DateTime.MinValue }).ToList();
            return _rampEntries;
        }

        private string _rampSearch = "";
        private string _openRampGroup;           // the piece name whose variants are shown
        private GUIStyle _familyRow, _familyCount;

        /// <summary>A piece's name without its variant number: "Ramp Up Small (14)" → "Ramp Up Small".</summary>
        private static string RampBase(string name) => System.Text.RegularExpressions.Regex.Replace(name, @"\s*\(\d+\)$", "");

        private static int RampVariant(string name)
        {
            var m = System.Text.RegularExpressions.Regex.Match(name, @"\((\d+)\)$");
            return m.Success ? int.Parse(m.Groups[1].Value) : 1;
        }

        /// <summary>
        /// The library: a search box, then each family as a row that opens into one tile per piece name. A name with
        /// several shapes shows how many; clicking it opens those shapes underneath, numbered, to pick from.
        /// </summary>
        private void DrawGameRampsSection()
        {
            Theme.Section("Game ramps");
            var ramps = RampEntries();
            if (ramps.Count == 0 || RampJobRunning)
            {
                BeginCard();
                if (RampJobRunning) GUILayout.Label(_rampStatus, Theme.Hint);
                else
                {
                    GUILayout.Label("The game's own ramp kit (tri ramps, pipe jumps, quarter and half pipes, loops, berms…), and the real models for the bumper, jump pad, slingshots, cog and pendulum, read from its level files on this PC. Takes a few seconds; the game keeps running.", Theme.Hint);
                    if (GUILayout.Button("Read the game's ramps and models", Theme.AccentButton)) Later(StartRampKitRead);
                    if (_rampStatus.Length > 0) GUILayout.Label(_rampStatus, Theme.Hint);
                }
                EndCard();
                return;
            }
            if (_familyRow == null)
            {
                _familyRow = new GUIStyle(Theme.Row) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(12, 12, 8, 8), margin = new RectOffset(0, 0, 2, 2), font = Theme.Header.font, fontSize = Theme.Hint.fontSize + 1 };
                _familyRow.normal.textColor = Color.white;
                _familyRow.hover.background = Theme.Row.normal.background;
                _familyRow.hover.textColor = Theme.Accent;
                _familyCount = new GUIStyle(Theme.Hint) { alignment = TextAnchor.MiddleRight, wordWrap = false };
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", GUILayout.Width(70));
            _rampSearch = GUILayout.TextField(_rampSearch ?? "", 40);
            GUILayout.EndHorizontal();
            GUILayout.Space(4);

            string search = (_rampSearch ?? "").Trim();
            if (search.Length > 0)
            {
                var hits = ramps.Where(r => r.Name.IndexOf(search, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                if (hits.Count == 0) GUILayout.Label("No pieces match.", Theme.Hint);
                else DrawRampGroups(hits);
            }
            else
            {
                foreach (var family in ramps.GroupBy(r => r.Rel).OrderBy(g => g.Key))
                {
                    bool open = _openRampFamilies.Contains(family.Key);
                    int names = family.Select(r => RampBase(r.Name)).Distinct().Count();
                    var row = GUILayoutUtility.GetRect(new GUIContent(family.Key), _familyRow, GUILayout.ExpandWidth(true));
                    if (GUI.Button(row, (open ? "−   " : "+   ") + family.Key, _familyRow))
                    {
                        string f = family.Key;
                        Later(() => { if (!_openRampFamilies.Remove(f)) _openRampFamilies.Add(f); });
                    }
                    GUI.Label(new Rect(row.x, row.y, row.width - 12f, row.height), names == family.Count() ? $"{names}" : $"{names} pieces · {family.Count()} shapes", _familyCount);
                    if (open)
                    {
                        GUILayout.Space(4);
                        DrawRampGroups(family.ToList());
                        GUILayout.Space(6);
                    }
                }
            }

            GUILayout.Space(4);
            GUILayout.Label("Click a piece to place it in the middle of your view, standing the way the game uses it, on the dev grid. A number on a tile means that piece comes in several shapes: click to choose one. Surface, colour and texture work like the editor's own shapes.", Theme.Hint);
            if (!RampJobRunning && GUILayout.Button(!GameModels.Has("slingshot") ? "Read the game's ramps and models again (adds the real launcher, cog and bumper models)" : "Read the game's ramps and models again", Theme.GhostButton)) Later(StartRampKitRead);
            if (_rampStatus.Length > 0) GUILayout.Label(_rampStatus, Theme.Hint);
        }

        /// <summary>One tile per piece name; the open name's shapes follow in a strip of their own, inside a card.</summary>
        private void DrawRampGroups(List<PrefabEntry> entries)
        {
            var groups = entries.GroupBy(e => RampBase(e.Name))
                .Select(g => (name: g.Key, shapes: g.OrderBy(e => RampVariant(e.Name)).ToList()))
                .OrderBy(g => g.name, StringComparer.OrdinalIgnoreCase).ToList();
            var tiles = groups.Select(g =>
            {
                var first = g.shapes[0];
                string name = g.name;
                bool several = g.shapes.Count > 1;
                return new Tile
                {
                    Picture = PrefabThumb(first),
                    Placeholder = PrefabThumbFailed(first) ? "No picture" : "…",
                    Label = name,
                    Badge = several ? $"×{g.shapes.Count}" : null,
                    Ring = name == _openRampGroup,
                    Click = several ? () => Later(() => _openRampGroup = _openRampGroup == name ? null : name)
                                    : (Action)(() => Later(() => PlacePrefab(first))),
                };
            }).ToList();
            TileGrid(tiles, 76f, afterRow: index =>
            {
                var g = groups[index];
                if (g.name != _openRampGroup || g.shapes.Count < 2) return;
                BeginCard();
                GUILayout.Label($"{g.name}: {g.shapes.Count} shapes", Theme.Hint);
                TileGrid(g.shapes.Select((e, k) => new Tile
                {
                    Picture = PrefabThumb(e),
                    Placeholder = PrefabThumbFailed(e) ? "No picture" : "…",
                    Label = $"Shape {k + 1}",
                    Click = () => Later(() => PlacePrefab(e)),
                }).ToList(), 60f);
                EndCard();
            });
        }
    }
}
