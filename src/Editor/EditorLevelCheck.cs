using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The Level tab's "Check level" card: a list of likely mistakes (no Start or Finish, pieces below the kill
    /// height, exact duplicates, game art this PC doesn't have, pieces very far away), each with a Show button
    /// that selects the piece and moves the camera to it. Above it, the level's size: pieces by kind and the
    /// triangles the editor draws. The check runs when its button is pressed, never every frame.
    /// </summary>
    public partial class LevelEditorController
    {
        private const int PieceBudget = 1500;
        private const long TriangleBudget = 2000000;
        private const float FarFromStart = 2000f;
        private const int MaxProblemsShown = 60;

        private class LevelProblem
        {
            public string Text;
            public LevelObject Piece; // null for problems with the level as a whole
        }

        private List<LevelProblem> _problems;
        private string _statsText, _statsWarning;
        private int _statsCount = -1;
        private readonly List<MeshFilter> _statsMeshes = new List<MeshFilter>();

        private const string WarnColor = "#F2A65A";

        private void DrawLevelCheck()
        {
            Theme.Section("Check level");
            BeginCard();
            // The counts follow placing and deleting; refreshed in the layout pass so both passes draw the same.
            if (Event.current.type == EventType.Layout && (_statsText == null || _statsCount != _objects.Count)) RefreshLevelStats();
            GUILayout.Label(_statsText ?? "", RichLabel());
            if (_statsWarning != null) GUILayout.Label($"<color={WarnColor}>{_statsWarning}</color>", RichLabel());
            GUILayout.Space(4);
            if (GUILayout.Button("Check level", GUILayout.Height(34))) Later(RunLevelCheck);
            if (_problems == null)
                GUILayout.Label("Looks for a missing Start or Finish, pieces below the kill height, pieces placed twice in the same spot, game art this PC doesn't have, and pieces very far from the Start.", Theme.Hint);
            else if (_problems.Count == 0)
                GUILayout.Label("No problems found.", Theme.Hint);
            else
            {
                GUILayout.Label(_problems.Count == 1 ? "1 problem:" : $"{_problems.Count} problems:", Theme.Hint);
                for (int i = 0; i < _problems.Count && i < MaxProblemsShown; i++) DrawProblemRow(_problems[i]);
                if (_problems.Count > MaxProblemsShown)
                    GUILayout.Label($"…and {_problems.Count - MaxProblemsShown} more. Fix these and check again.", Theme.Hint);
            }
            EndCard();
        }

        private void DrawProblemRow(LevelProblem p)
        {
            float width = AvailableWidth;
            var label = RichLabel();
            bool alive = p.Piece != null && _objects.Contains(p.Piece);
            const float buttonWidth = 64f;
            float labelWidth = alive ? width - buttonWidth - GUI.skin.button.margin.horizontal - label.margin.horizontal - 2f : width - label.margin.horizontal;
            GUILayout.BeginHorizontal(GUILayout.Width(width));
            GUILayout.Label(p.Text, label, GUILayout.Width(Mathf.Max(40f, labelWidth)));
            if (alive && GUILayout.Button("Show", GUILayout.Width(buttonWidth)))
            {
                var piece = p.Piece;
                Later(() => ShowPiece(piece));
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>Selects the piece and puts the camera in front of it, staying on the Level tab so the next problem is one click away.</summary>
        private void ShowPiece(LevelObject piece)
        {
            if (piece == null || !_objects.Contains(piece)) { Toast("That piece is no longer in the level."); return; }
            var scroll = _scroll;
            var tab = _panelTab;
            Select(piece); // switches to the Object tab
            SetPanelTab(tab);
            _scroll = scroll;
            FrameCamera(piece.GetBounds());
        }

        /// <summary>
        /// Mouse mode moves the camera itself (as right-drag and the wheel do): set it back from the piece,
        /// facing the way it already faced, tilted to look down a little.
        /// </summary>
        private void FrameCamera(Bounds b)
        {
            var cam = Camera.main;
            if (cam == null || !_cursorMode) return;
            var dir = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up);
            if (dir.sqrMagnitude < 0.01f) dir = Vector3.forward;
            dir = (dir.normalized + Vector3.down * 0.5f).normalized;
            float size = Mathf.Max(b.extents.magnitude, 1f);
            float halfFov = Mathf.Clamp(cam.fieldOfView, 20f, 120f) * 0.5f * Mathf.Deg2Rad;
            float dist = Mathf.Clamp(size / Mathf.Sin(halfFov) * 1.1f, 4f, 400f);
            cam.transform.position = b.center - dir * dist;
            cam.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        }

        // ---------------- the check ----------------

        private void RunLevelCheck()
        {
            var list = new List<LevelProblem>();
            void Add(string text, LevelObject piece = null) => list.Add(new LevelProblem { Text = text, Piece = piece });

            var start = StartObject;
            if (start == null) Add("There's no Start, so the level has nowhere to begin.");
            if (!_objects.Any(o => o != null && o.Kind == ObjectKind.Finish)) Add("There's no Finish, so the level can't be finished and the timer never stops.");

            bool kill = _level.useKillHeight;
            float killY = _level.killHeight;
            string killText = killY.ToString("0.#", CultureInfo.InvariantCulture);
            var seen = new Dictionary<string, LevelObject>();
            foreach (var o in _objects)
            {
                if (o == null) continue;
                var d = o.Data;
                string name = KindName(d.Kind);

                if (kill)
                {
                    if (o.IsMarker && o.transform.position.y < killY)
                        Add($"{name} is below the kill height ({killText} m): players there respawn straight away.", o);
                    else if (!o.IsMarker && d.Kind != ObjectKind.KillZone && o.GetBounds().max.y < killY)
                        Add($"{name} is entirely below the kill height ({killText} m), so nobody can reach it.", o);
                }

                if (d.Kind == ObjectKind.Prop && GameArt.FindProp(d.prop) == null)
                    Add($"Game prop \"{d.prop}\" isn't in this PC's copy of the game's art, so it shows as a plain box.", o);
                if (d.Kind == ObjectKind.GameRamp && GameArt.FindRamp(d.prop) == null)
                    Add($"Game ramp \"{d.prop}\" isn't in this PC's copy of the game's ramps, so it shows as a plain box.", o);
                if (!string.IsNullOrEmpty(d.texture))
                {
                    var tex = SurfaceTextures.Get(d.texture);
                    if (tex == null || tex.Failed)
                        Add($"{name} uses the texture \"{d.texture}\", which wasn't found on this PC, so it shows as plain colour.", o);
                }
                if (d.gameModel && IsModelKind(d.Kind) && !o.HasGameModel)
                    Add($"{name} is set to use the game's model, which this PC hasn't read yet, so it shows the editor's shape.", o);

                if (start != null && o != start)
                {
                    float dist = Vector3.Distance(o.transform.position, start.transform.position);
                    if (dist > FarFromStart)
                        Add($"{name} is {dist / 1000f:0.0} km from the Start. That far out, the game's physics and camera can get jittery.", o);
                }

                string key = DuplicateKey(d);
                if (seen.ContainsKey(key)) Add($"{name} is an exact copy of another piece in the same spot (same position, rotation and size).", o);
                else seen[key] = o;
            }

            _problems = list;
            RefreshLevelStats();
            Toast(list.Count == 0 ? "No problems found" : list.Count == 1 ? "1 problem found" : $"{list.Count} problems found");
        }

        private static bool IsModelKind(ObjectKind k) =>
            k == ObjectKind.Bumper || k == ObjectKind.JumpPad || k == ObjectKind.Launcher || k == ObjectKind.WallLauncher ||
            k == ObjectKind.CogLauncher || k == ObjectKind.Pendulum;

        /// <summary>Kind, position, rotation and size to the millimetre (plus a ramp's points and a prop's model).</summary>
        private static string DuplicateKey(LevelObjectData d)
        {
            var sb = new StringBuilder(96);
            sb.Append((int)d.Kind).Append('|');
            AppendRounded(sb, d.position);
            AppendRounded(sb, d.rotation);
            AppendRounded(sb, d.scale);
            if (d.Kind == ObjectKind.Prop || d.Kind == ObjectKind.GameRamp) sb.Append(d.prop);
            if (d.Kind == ObjectKind.Ramp && d.points != null)
                foreach (var p in d.points) AppendRounded(sb, p.position);
            return sb.ToString();
        }

        private static void AppendRounded(StringBuilder sb, Vector3 v)
        {
            sb.Append(Mathf.RoundToInt(v.x * 1000f)).Append(',')
              .Append(Mathf.RoundToInt(v.y * 1000f)).Append(',')
              .Append(Mathf.RoundToInt(v.z * 1000f)).Append('|');
        }

        // ---------------- stats ----------------

        /// <summary>Counts the pieces by kind and the triangles of every mesh the level's pieces draw.</summary>
        private void RefreshLevelStats()
        {
            _statsCount = _objects.Count;
            var counts = new Dictionary<ObjectKind, int>();
            long triangles = 0;
            foreach (var o in _objects)
            {
                if (o == null) continue;
                counts.TryGetValue(o.Kind, out int c);
                counts[o.Kind] = c + 1;
                o.GetComponentsInChildren(false, _statsMeshes);
                foreach (var mf in _statsMeshes)
                {
                    var mesh = mf.sharedMesh;
                    var r = mf.GetComponent<MeshRenderer>();
                    if (mesh == null || r == null || !r.enabled || r.forceRenderingOff) continue;
                    for (int s = 0; s < mesh.subMeshCount; s++)
                        if (mesh.GetTopology(s) == MeshTopology.Triangles) triangles += mesh.GetIndexCount(s) / 3;
                }
            }
            _statsMeshes.Clear();

            int pieces = _objects.Count;
            var kinds = string.Join(", ", counts.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key)
                                                 .Select(kv => $"{kv.Value} {KindName(kv.Key).ToLowerInvariant()}"));
            _statsText = $"<b>{pieces:N0} {(pieces == 1 ? "piece" : "pieces")}</b>  ·  {FormatTriangles(triangles)} triangles"
                         + (kinds.Length > 0 ? $"\n<color={Theme.MutedHex}>{kinds}</color>" : "");

            var warnings = new List<string>();
            if (pieces > PieceBudget) warnings.Add($"That's a lot of pieces (over {PieceBudget:N0}): the level may run slowly on some PCs.");
            if (triangles > TriangleBudget) warnings.Add($"That's a lot of triangles (over {FormatTriangles(TriangleBudget)}): the level may run slowly on some PCs. Game props and long, detailed ramps add the most.");
            _statsWarning = warnings.Count > 0 ? string.Join("\n", warnings) : null;
        }

        private static string FormatTriangles(long n) =>
            n >= 1000000 ? (n / 1000000.0).ToString("0.0", CultureInfo.InvariantCulture) + " million" : n.ToString("N0", CultureInfo.InvariantCulture);
    }
}
