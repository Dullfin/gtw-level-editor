using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The Object tab for one piece: a header with Duplicate and Delete, then sections that fold open and closed
    /// (Transform, Shape, Gameplay, Look, Motion). A closed section shows a one-line summary. Each section keeps
    /// its hint paragraphs behind a small "i" button, hidden until it's pressed. Open sections and shown hints are
    /// remembered by section name for the session.
    /// </summary>
    public partial class LevelEditorController
    {
        private readonly Dictionary<string, bool> _foldOpen = new Dictionary<string, bool>();
        private readonly HashSet<string> _hintsShown = new HashSet<string>();
        /// <summary>The open section being drawn: <see cref="Hint"/> shows its text only if that section's hints are shown.</summary>
        private string _hintsFor;
        private GUIStyle _foldStyle, _infoStyle, _infoOnStyle, _headerButton, _headerDanger, _headerTitle;
        private Texture2D _arrowClosed, _arrowOpen;

        private static readonly string[] PaletteNames = { "light grey", "dark grey", "red", "orange", "yellow", "green", "blue", "purple", "brown" };

        // ---------------- sections ----------------

        private bool FoldOpen(string name) =>
            _foldOpen.TryGetValue(name, out var open) ? open : name != "Look" && name != "Motion"; // the long ones start closed

        /// <summary>
        /// A section's header row: click it to fold the section open or closed. Returns true when the section is
        /// open, and its body should be drawn (then end it with <see cref="EndFold"/>). Closed, it shows
        /// <paramref name="summary"/>. <paramref name="hints"/>: the section has hint text, so it gets an "i" button.
        /// The open/closed state only changes after the panel has drawn (<see cref="Later"/>), so every pass of
        /// a frame draws the same controls.
        /// </summary>
        private bool Fold(string name, Func<string> summary, bool hints)
        {
            EnsureInspectorStyles();
            bool open = FoldOpen(name);
            float width = AvailableWidth;
            GUILayout.BeginHorizontal(GUILayout.Width(width));
            string text = open ? name : $"{name}  <color={Theme.MutedHex}>({Plain(summary())})</color>";
            var content = new GUIContent(text);
            var r = GUILayoutUtility.GetRect(content, _foldStyle, GUILayout.ExpandWidth(true), GUILayout.MinWidth(60));
            if (GUI.Button(r, content, _foldStyle)) Later(() => _foldOpen[name] = !open);
            if (Event.current.type == EventType.Repaint)
            {
                var arrow = open ? _arrowOpen : _arrowClosed;
                GUI.DrawTexture(new Rect(r.x + 7f, r.y + (r.height - 12f) * 0.5f, 12f, 12f), arrow);
            }
            if (open && hints)
            {
                bool shown = _hintsShown.Contains(name);
                if (GUILayout.Button("i", shown ? _infoOnStyle : _infoStyle))
                    Later(() => { if (!_hintsShown.Remove(name)) _hintsShown.Add(name); });
            }
            GUILayout.EndHorizontal();
            CheckRowWidth("section " + name, width);
            _hintsFor = open ? name : null;
            return open;
        }

        private void EndFold()
        {
            _hintsFor = null;
            GUILayout.Space(4);
        }

        /// <summary>A hint paragraph: inside a section, only while that section's hints are shown.</summary>
        private void Hint(string text)
        {
            if (_hintsFor == null || _hintsShown.Contains(_hintsFor)) GUILayout.Label(text, Theme.Hint);
        }

        /// <summary>Summaries are rich text: keeps typed text (a sign's) from being read as tags.</summary>
        private static string Plain(string s) => s.Replace('<', '‹').Replace('>', '›');

        // ---------------- the Selected card ----------------

        /// <summary>"Selected · Kind", with Duplicate and Delete on the same row, so they never scroll away.</summary>
        private void DrawSelectedHeader(LevelObject obj)
        {
            EnsureInspectorStyles();
            float width = AvailableWidth;
            GUILayout.BeginHorizontal(GUILayout.Width(width));
            GUILayout.Label(("Selected  ·  " + KindName(obj.Kind)).ToUpperInvariant(), _headerTitle, GUILayout.ExpandWidth(true), GUILayout.MinWidth(40));
            if (GUILayout.Button("Duplicate", _headerButton)) Later(DuplicateSelected);
            if (GUILayout.Button("Delete", _headerDanger)) Later(() => DeleteObject(obj));
            GUILayout.EndHorizontal();
            CheckRowWidth("selected header", width);
        }

        private void DrawTransformSection(LevelObject obj)
        {
            var d = obj.Data;
            if (!Fold("Transform", () => TransformSummary(d), false)) return;
            d.position = VectorField("Position", "pos", d.position, 0.5f);
            d.rotation = VectorField("Rotation", "rot", d.rotation, 15f);
            if (d.Kind == ObjectKind.Pendulum) d.length = Mathf.Clamp(FloatField("Length m", "len", d.length, 0.25f), 0.5f, 40f);
            else if (d.Kind != ObjectKind.Ramp) d.scale = ClampScale(VectorField("Size", "scl", d.scale, 0.25f));
            EndFold();
        }

        private static bool HasShapeSection(LevelObjectData d) =>
            d.Kind == ObjectKind.Cylinder || d.Kind == ObjectKind.Wedge || d.Kind == ObjectKind.Ramp || d.Kind == ObjectKind.Sign;

        private void DrawShapeSection(LevelObject obj)
        {
            var d = obj.Data;
            if (!HasShapeSection(d)) return;
            bool hints = d.Kind != ObjectKind.Cylinder || d.hollow;
            if (!Fold("Shape", () => ShapeSummary(d), hints)) return;
            if (d.Kind == ObjectKind.Ramp) DrawRampFields(obj);
            if (d.Kind == ObjectKind.Cylinder)
            {
                d.hollow = GUILayout.Toggle(d.hollow, "Hollow (an open tube you can roll through)");
                if (d.hollow)
                {
                    float maxWall = Mathf.Max(0.05f, Mathf.Min(d.scale.x, d.scale.z) * 0.5f - 0.05f);
                    d.wallThickness = Mathf.Clamp(FloatField("Wall m", "wall", d.wallThickness, 0.1f), 0.05f, maxWall);
                    d.cutsPlatforms = GUILayout.Toggle(d.cutsPlatforms, "Cut through platforms (a hole where it passes through one)");
                    Hint("Size X / Z set the outside diameter and Y the length. Turn it with Rotation to lie it on its side.");
                }
            }
            if (d.Kind == ObjectKind.Wedge)
            {
                GUILayout.BeginHorizontal();
                GUILayout.Label("Slope curve", GUILayout.Width(110));
                float curve = GUILayout.HorizontalSlider(Mathf.Clamp(d.slopeCurve, -1f, 1f), -1f, 1f, GUILayout.ExpandWidth(true));
                curve = Mathf.Round(curve * 20f) / 20f;
                GUILayout.Label(CurveText(curve), GUILayout.Width(80));
                if (GUILayout.Button("Reset", Theme.GhostButton, GUILayout.Width(64))) curve = 0f;
                GUILayout.EndHorizontal();
                d.slopeCurve = curve;
                Hint("Bend the slope in (a smooth run-up, like a quarter pipe) or out (a rounded hill). With Scale handles (R), drag the pink handle on the slope's edge.");
            }
            if (d.Kind == ObjectKind.Sign) DrawSignFields(d);
            EndFold();
        }

        private static string CurveText(float curve) =>
            curve < 0f ? $"in {-curve * 100f:0}%" : curve > 0f ? $"out {curve * 100f:0}%" : "straight";

        private static bool HasGameplaySection(LevelObjectData d) =>
            d.HasForce || d.IsLauncher || d.IsSolidShape || d.Kind == ObjectKind.Checkpoint;

        private void DrawGameplaySection(LevelObject obj)
        {
            var d = obj.Data;
            if (!HasGameplaySection(d)) return;
            bool hints = d.IsLauncher || (d.IsSolidShape && d.Surface != SurfaceType.Normal);
            if (!Fold("Gameplay", () => GameplaySummary(d), hints)) return;
            if (d.HasForce) d.force = Mathf.Max(0f, FloatField("Launch m/s", "force", d.force, 1f));
            if (d.Kind == ObjectKind.Launcher || d.Kind == ObjectKind.WallLauncher)
            {
                d.travel = Mathf.Clamp(FloatField("Travel m", "travel", d.travel, 0.5f), 0.5f, 50f);
                Hint("Grab it and it shoots along the arrow, then throws you. Tilt it with Rotation X.");
            }
            if (d.Kind == ObjectKind.CogLauncher)
            {
                d.spin = Mathf.Clamp(FloatField("Spin °/s", "spin", d.spin, 15f), -1080f, 1080f);
                Hint("Grab the cog to ride it; let go to fly off. Negative spin turns the other way.");
                DrawCogCameraFields(obj);
            }
            if (d.Kind == ObjectKind.Checkpoint && GUILayout.Button("Play from this checkpoint (practice run)")) Later(() => PlayFromCheckpoint(obj));

            if (d.IsSolidShape)
            {
                GUILayout.Space(2);
                GUILayout.Label("Surface", Theme.Hint);
                var surfaces = (SurfaceType[])Enum.GetValues(typeof(SurfaceType));
                int chosen = SegmentRow(Array.IndexOf(surfaces, d.Surface), Array.ConvertAll(surfaces, SurfaceName));
                if (chosen >= 0 && surfaces[chosen] != d.Surface) SetSurface(d, surfaces[chosen]);
                if (d.Surface == SurfaceType.Slippery)
                {
                    d.iceFriction = PercentSlider("Friction", d.iceFriction);
                    d.iceSteering = PercentSlider("Steering", d.iceSteering);
                    d.iceDrag = PercentSlider("Air drag", d.iceDrag);
                    Hint("How much of the main game's grip, steering and slowing drag you keep on it. 100% is normal ground; 0% friction means you can't roll up it.");
                }
                else if (d.Surface == SurfaceType.Sticky)
                    Hint("Grab it to stick on, even upside down.");
                else if (d.Surface == SurfaceType.JumpPad)
                {
                    if (d.Kind == ObjectKind.Platform || d.Kind == ObjectKind.Cylinder || d.Kind == ObjectKind.Sphere)
                    {
                        GUILayout.BeginHorizontal();
                        GUILayout.Label("Launch zone", GUILayout.Width(110));
                        d.padHeight = GUILayout.HorizontalSlider(d.padHeight, 0f, 3f, GUILayout.ExpandWidth(true));
                        GUILayout.Label(d.padHeight < 0.01f ? "off" : $"{d.padHeight:0.00} m", GUILayout.Width(64));
                        GUILayout.EndHorizontal();
                        d.padHeight = d.padHeight < 0.02f ? 0f : Mathf.Round(d.padHeight * 20f) / 20f;
                        Hint("The orange box: rolling into it throws you along the pad's up, before you touch the top. At \"off\" you bounce on contact.");
                    }
                    else
                        Hint("Bounces you off the surface you land on at the launch speed. Tilt it to aim.");
                }
            }
            EndFold();
        }

        private static string SurfaceName(SurfaceType s) => s == SurfaceType.JumpPad ? "Jump pad" : s.ToString();

        /// <summary>Changes a piece's surface, starting the new one from sensible values.</summary>
        private static void SetSurface(LevelObjectData d, SurfaceType s)
        {
            d.Surface = s;
            if (s == SurfaceType.JumpPad && d.force <= 0f) d.force = 20f;
            if (s == SurfaceType.Slippery) { d.iceFriction = 0f; d.iceSteering = 1f; d.iceDrag = 1f; }
        }

        private void DrawLookSection(LevelObject obj)
        {
            var d = obj.Data;
            bool hints = obj.CanTexture && SurfaceTextures.All.Count > 0;
            if (!Fold("Look", () => LookSummary(obj), hints)) return;
            if (obj.HasGameModel)
                d.gameModel = GUILayout.Toggle(d.gameModel, "Use the game's model (looks only: it plays the same either way)");
            var colour = SwatchRow("Colour", 70f, Palette, d.color, SameColour);
            if (colour.HasValue) d.color = colour.Value;
            if (obj.CanTexture) DrawTextureFields(new List<LevelObject> { obj }, false);
            EndFold();
        }

        // ---------------- summaries (shown on a closed section) ----------------

        private static string TransformSummary(LevelObjectData d)
        {
            string at = $"at {d.position.x:0.##}, {d.position.y:0.##}, {d.position.z:0.##}";
            if (d.Kind == ObjectKind.Pendulum) return at + $" · length {d.length:0.##} m";
            if (d.Kind == ObjectKind.Ramp) return at;
            return at + $" · {d.scale.x:0.##} × {d.scale.y:0.##} × {d.scale.z:0.##}";
        }

        private static string ShapeSummary(LevelObjectData d)
        {
            switch (d.Kind)
            {
                case ObjectKind.Cylinder: return d.hollow ? $"hollow, wall {d.wallThickness:0.##} m" + (d.cutsPlatforms ? ", cuts platforms" : "") : "solid";
                case ObjectKind.Wedge: return CurveText(Mathf.Clamp(d.slopeCurve, -1f, 1f));
                case ObjectKind.Ramp: return $"{ProfileName(d.Profile)} · {d.points.Count} points";
                case ObjectKind.Sign:
                    string text = (d.text ?? "").Trim();
                    int newline = text.IndexOf('\n');
                    if (newline >= 0) text = text.Substring(0, newline).Trim() + " …";
                    if (text.Length > 24) text = text.Substring(0, 24).TrimEnd() + "…";
                    return text.Length == 0 ? "no text" : "\"" + text + "\"";
                default: return "";
            }
        }

        private static string GameplaySummary(LevelObjectData d)
        {
            var parts = new List<string>();
            if (d.HasForce) parts.Add($"launch {d.force:0.##} m/s");
            if (d.Kind == ObjectKind.Launcher || d.Kind == ObjectKind.WallLauncher) parts.Add($"travel {d.travel:0.##} m");
            if (d.Kind == ObjectKind.CogLauncher) { parts.Add($"spin {d.spin:0.##}°/s"); parts.Add(d.cogCamera ? "custom camera" : "automatic camera"); }
            if (d.IsSolidShape) parts.Add(d.Surface == SurfaceType.Normal ? "normal surface" : SurfaceName(d.Surface).ToLowerInvariant());
            if (d.Kind == ObjectKind.Checkpoint) parts.Add("play from here");
            return string.Join(" · ", parts);
        }

        private string LookSummary(LevelObject obj)
        {
            var d = obj.Data;
            var parts = new List<string> { ColourName(d.color) };
            if (obj.CanTexture)
                parts.Add(string.IsNullOrEmpty(d.texture) ? "no texture" : SurfaceTextures.Get(d.texture)?.Name ?? d.texture);
            if (obj.HasGameModel && d.gameModel) parts.Add("game model");
            return string.Join(" · ", parts);
        }

        /// <summary>A colour's name: the nearest one in the panel's palette, or white / black / custom.</summary>
        private static string ColourName(Color c)
        {
            if (c.r > 0.92f && c.g > 0.92f && c.b > 0.92f) return "white";
            if (c.r < 0.12f && c.g < 0.12f && c.b < 0.12f) return "black";
            int best = -1;
            float bestDist = 0.25f;
            for (int i = 0; i < Palette.Length; i++)
            {
                float dist = Mathf.Abs(c.r - Palette[i].r) + Mathf.Abs(c.g - Palette[i].g) + Mathf.Abs(c.b - Palette[i].b);
                if (dist < bestDist) { bestDist = dist; best = i; }
            }
            return best >= 0 ? PaletteNames[best] : "custom colour";
        }

        // ---------------- styles ----------------

        private void EnsureInspectorStyles()
        {
            if (_foldStyle != null) return;
            _foldStyle = new GUIStyle(Theme.GhostButton)
            {
                alignment = TextAnchor.MiddleLeft, wordWrap = false, clipping = TextClipping.Clip, richText = true,
                fontSize = 14, padding = new RectOffset(26, 8, 6, 6), margin = new RectOffset(0, 0, 2, 2),
            };
            _foldStyle.normal.textColor = _foldStyle.hover.textColor = _foldStyle.active.textColor = Theme.Text;

            _infoStyle = new GUIStyle
            {
                font = Theme.Header.font, fontSize = 13, alignment = TextAnchor.MiddleCenter,
                fixedWidth = 24, fixedHeight = 24, margin = new RectOffset(4, 2, 5, 5), padding = new RectOffset(0, 0, 0, 0),
            };
            _infoStyle.normal.background = Theme.Round(new Color(1f, 1f, 1f, 0f), 11, Theme.Muted);
            _infoStyle.hover.background = _infoStyle.active.background = Theme.Round(Theme.SurfaceHover, 11, Theme.Text);
            _infoStyle.normal.textColor = Theme.Muted;
            _infoStyle.hover.textColor = _infoStyle.active.textColor = Theme.Text;
            _infoOnStyle = new GUIStyle(_infoStyle);
            _infoOnStyle.normal.background = Theme.Round(Theme.Accent, 11, null);
            _infoOnStyle.hover.background = _infoOnStyle.active.background = Theme.Round(Theme.AccentHover, 11, null);
            _infoOnStyle.normal.textColor = _infoOnStyle.hover.textColor = _infoOnStyle.active.textColor = Theme.OnAccent;

            _headerTitle = new GUIStyle(Theme.Header) { clipping = TextClipping.Clip };
            _headerButton = new GUIStyle(Theme.GhostButton) { fontSize = 12, padding = new RectOffset(8, 8, 4, 4), margin = new RectOffset(2, 2, 8, 2) };
            _headerDanger = new GUIStyle(Theme.DangerButton) { fontSize = 12, padding = new RectOffset(8, 8, 4, 4), margin = new RectOffset(2, 0, 8, 2) };

            _arrowClosed = Triangle(false);
            _arrowOpen = Triangle(true);
        }

        /// <summary>A small anti-aliased triangle, pointing right (closed) or down (open).</summary>
        private static Texture2D Triangle(bool down)
        {
            const int size = 12;
            var t = new Texture2D(size, size, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            // Corners in texture space (y up), going round anticlockwise.
            var a = down ? new Vector2(1.5f, 9.5f) : new Vector2(3f, 1.5f);
            var b = down ? new Vector2(6f, 2.5f) : new Vector2(10.5f, 6f);
            var c = down ? new Vector2(10.5f, 9.5f) : new Vector2(3f, 10.5f);
            var px = new Color[size * size];
            var colour = Theme.Muted;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                var p = new Vector2(x + 0.5f, y + 0.5f);
                float inside = Mathf.Min(EdgeDistance(p, a, b), Mathf.Min(EdgeDistance(p, b, c), EdgeDistance(p, c, a)));
                px[y * size + x] = new Color(colour.r, colour.g, colour.b, Mathf.Clamp01(inside + 0.5f));
            }
            t.SetPixels(px);
            t.Apply();
            return t;
        }

        /// <summary>How far <paramref name="p"/> is on the inner (left) side of the edge from a to b.</summary>
        private static float EdgeDistance(Vector2 p, Vector2 a, Vector2 b)
        {
            var e = b - a;
            return (e.x * (p.y - a.y) - e.y * (p.x - a.x)) / e.magnitude;
        }
    }
}
