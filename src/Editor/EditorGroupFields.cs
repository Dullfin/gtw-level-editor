using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The settings a multi-selection shares: colour, surface (and the ice sliders), launch speed, the game's
    /// model, and motion. Only fields that every selected piece has are shown. A field whose values differ
    /// shows "—"; setting it gives every piece that value. A burst of changes (typing, dragging a slider)
    /// makes one undo step.
    /// </summary>
    public partial class LevelEditorController
    {
        private const string Mixed = "—";
        private float _groupEditTime = -10f;

        private void DrawGroupSharedFields(List<LevelObject> pieces)
        {
            pieces = pieces.Where(o => o != null).ToList();
            if (pieces.Count == 0) return;
            var datas = pieces.Select(o => o.Data).ToList();
            Theme.Section("Shared settings");
            BeginCard();
            GUILayout.Label($"Changes here apply to every selected piece. {Mixed} means their values differ.", Theme.Hint);

            // Colour
            var first = datas[0].color;
            bool colourMixed = datas.Any(d => !SameColour(d.color, first));
            var colour = SwatchRow(colourMixed ? "Colour  " + Mixed : "Colour", 90f, Palette, colourMixed ? new Color(-1f, -1f, -1f) : first, SameColour);
            if (colour.HasValue) { var c = colour.Value; GroupEdit(pieces, d => d.color = c, false); }

            // Use the game's model
            if (pieces.All(o => o.HasGameModel))
            {
                bool allOn = datas.All(d => d.gameModel);
                bool modelMixed = !allOn && datas.Any(d => d.gameModel);
                bool on = GUILayout.Toggle(allOn, "Use the game's model" + (modelMixed ? "  " + Mixed : ""));
                if (on != allOn) GroupEdit(pieces, d => d.gameModel = on, false);
            }

            // Launch speed
            if (datas.All(d => d.HasForce))
                GroupNumberField("Launch m/s", "g:force", pieces, d => d.force, (d, v) => d.force = Mathf.Max(0f, v), 1f);

            // Surface
            if (datas.All(d => d.IsSolidShape))
            {
                GUILayout.Space(2);
                var surface = datas[0].Surface;
                bool surfaceMixed = datas.Any(d => d.Surface != surface);
                GUILayout.Label(surfaceMixed ? "Surface  " + Mixed : "Surface", Theme.Hint);
                var surfaces = (SurfaceType[])Enum.GetValues(typeof(SurfaceType));
                int chosen = SegmentRow(surfaceMixed ? -1 : Array.IndexOf(surfaces, surface), Array.ConvertAll(surfaces, SurfaceName));
                if (chosen >= 0 && (surfaceMixed || surfaces[chosen] != surface))
                {
                    var s = surfaces[chosen];
                    GroupEdit(pieces, d => { if (d.Surface != s) SetSurface(d, s); }, false);
                }
                else if (!surfaceMixed && surface == SurfaceType.Slippery)
                {
                    GroupPercentSlider("Friction", pieces, d => d.iceFriction, (d, v) => d.iceFriction = v);
                    GroupPercentSlider("Steering", pieces, d => d.iceSteering, (d, v) => d.iceSteering = v);
                    GroupPercentSlider("Air drag", pieces, d => d.iceDrag, (d, v) => d.iceDrag = v);
                }
            }
            EndCard();

            if (datas.All(d => d.CanMove)) DrawGroupMotion(pieces, datas);
        }

        private void DrawGroupMotion(List<LevelObject> pieces, List<LevelObjectData> datas)
        {
            Theme.Section("Shared motion");
            BeginCard();
            var motion = datas[0].Motion;
            bool mixed = datas.Any(d => d.Motion != motion);
            if (mixed) GUILayout.Label("Motion  " + Mixed, Theme.Hint);
            var motions = (MotionType[])Enum.GetValues(typeof(MotionType));
            int pick = SegmentRow(mixed ? -1 : Array.IndexOf(motions, motion), Array.ConvertAll(motions, m => m.ToString()));
            if (pick >= 0 && (mixed || motions[pick] != motion))
            {
                var m = motions[pick];
                GroupEdit(pieces, d => SetMotion(d, m), false);
            }
            else if (!mixed && motion != MotionType.None)
            {
                switch (motion)
                {
                    case MotionType.Move:
                        GroupVectorField("Offset", "g:mvo", pieces, d => d.moveOffset, (d, v) => d.moveOffset = v);
                        GroupNumberField("Travel s", "g:mvt", pieces, d => d.moveTime, (d, v) => d.moveTime = Mathf.Max(0.1f, v), 0.25f);
                        GroupNumberField("Pause s", "g:mvp", pieces, d => d.movePause, (d, v) => d.movePause = Mathf.Max(0f, v), 0.25f);
                        break;
                    case MotionType.Rotate:
                    case MotionType.Swing:
                        GroupAxisRow(pieces, datas);
                        if (motion == MotionType.Rotate)
                            GroupNumberField("Speed °/s", "g:rs", pieces, d => d.rotateSpeed, (d, v) => d.rotateSpeed = Mathf.Clamp(v, -720f, 720f), 5f);
                        else
                        {
                            GroupNumberField("Swing °", "g:sa", pieces, d => d.swingAngle, (d, v) => d.swingAngle = Mathf.Clamp(v, 1f, 180f), 5f);
                            GroupNumberField("Period s", "g:sp", pieces, d => d.swingPeriod, (d, v) => d.swingPeriod = Mathf.Clamp(v, 0.2f, 60f), 0.25f);
                        }
                        GUILayout.Label("Each piece keeps its own pivot. Select one piece to move its pivot.", Theme.Hint);
                        break;
                }
                GroupNumberField("Start offset", "g:ph", pieces, d => d.phase, (d, v) => d.phase = Mathf.Repeat(v, 1f), 0.05f);
            }
            EndCard();
        }

        /// <summary>
        /// Gives every piece in <paramref name="pieces"/> a change, refreshes them and counts it as unsaved.
        /// A single choice (a colour, a surface) is its own undo step; with <paramref name="burst"/>, changes
        /// less than 1.5 s apart (typing, slider drags, − / +) share one step.
        /// </summary>
        private void GroupEdit(List<LevelObject> pieces, Action<LevelObjectData> change, bool burst)
        {
            if (!burst || Time.unscaledTime - _groupEditTime > 1.5f) PushUndo();
            _groupEditTime = burst ? Time.unscaledTime : -10f;
            MarkChanged();
            foreach (var o in pieces)
            {
                change(o.Data);
                o.Refresh();
            }
        }

        /// <summary>A number box with − / + for a value the pieces share ("—" while they differ).</summary>
        private void GroupNumberField(string label, string key, List<LevelObject> pieces, Func<LevelObjectData, float> get,
                                      Action<LevelObjectData, float> set, float step)
        {
            float first = get(pieces[0].Data);
            bool mixed = pieces.Any(o => !Mathf.Approximately(get(o.Data), first));
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            if (GroupNumberBox(key, first, mixed, GUILayout.MinWidth(80), out var typed))
                GroupEdit(pieces, d => set(d, typed), true);
            // − / + step each piece from its own value, so differing values stay apart.
            if (GUILayout.Button("−", Theme.Small, GUILayout.Width(34))) { GroupEdit(pieces, d => set(d, get(d) - step), true); _fieldText.Remove(key); }
            if (GUILayout.Button("+", Theme.Small, GUILayout.Width(34))) { GroupEdit(pieces, d => set(d, get(d) + step), true); _fieldText.Remove(key); }
            GUILayout.EndHorizontal();
        }

        /// <summary>
        /// The text box of a shared number: shows the value, or "—" while the pieces differ. Returns true with the
        /// number when one was typed (a leading "—" left in the box is ignored).
        /// </summary>
        private bool GroupNumberBox(string key, float value, bool mixed, GUILayoutOption option, out float typed)
        {
            typed = 0f;
            if (!_fieldText.TryGetValue(key, out var text)) text = mixed ? Mixed : value.ToString("0.##", CultureInfo.InvariantCulture);
            var newText = GUILayout.TextField(text, option);
            if (newText == text) return false;
            _fieldText[key] = newText;
            return float.TryParse(newText.Replace(Mixed, "").Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out typed);
        }

        /// <summary>X / Y / Z boxes for a vector the pieces share; each axis shows "—" on its own while it differs.</summary>
        private void GroupVectorField(string label, string key, List<LevelObject> pieces, Func<LevelObjectData, Vector3> get, Action<LevelObjectData, Vector3> set)
        {
            var first = get(pieces[0].Data);
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(70));
            for (int i = 0; i < 3; i++)
            {
                int axis = i;
                bool mixed = pieces.Any(o => !Mathf.Approximately(get(o.Data)[axis], first[axis]));
                var old = Theme.AxisLabel.normal.textColor;
                Theme.AxisLabel.normal.textColor = AxisColours[axis];
                GUILayout.Label("XYZ"[axis].ToString(), Theme.AxisLabel, GUILayout.Width(18), GUILayout.Height(32));
                Theme.AxisLabel.normal.textColor = old;
                if (GroupNumberBox(key + "xyz"[axis], first[axis], mixed, GUILayout.MinWidth(50), out var typed))
                    GroupEdit(pieces, d => { var v = get(d); v[axis] = typed; set(d, v); }, true);
            }
            GUILayout.EndHorizontal();
        }

        /// <summary>A 0-100% slider for a value the pieces share; the percentage reads "—" while they differ.</summary>
        private void GroupPercentSlider(string label, List<LevelObject> pieces, Func<LevelObjectData, float> get, Action<LevelObjectData, float> set)
        {
            float first = get(pieces[0].Data);
            bool mixed = pieces.Any(o => !Mathf.Approximately(get(o.Data), first));
            GUILayout.BeginHorizontal();
            GUILayout.Label(label, GUILayout.Width(110));
            // Only a real move of the slider counts: GUI.changed is set by the slider itself.
            bool changedBefore = GUI.changed;
            GUI.changed = false;
            float value = GUILayout.HorizontalSlider(Mathf.Clamp01(first), 0f, 1f, GUILayout.ExpandWidth(true));
            bool moved = GUI.changed;
            GUI.changed |= changedBefore;
            GUILayout.Label(mixed ? Mixed : $"{first * 100f:0}%", GUILayout.Width(64));
            GUILayout.EndHorizontal();
            if (moved)
            {
                value = Mathf.Round(value * 20f) / 20f;
                GroupEdit(pieces, d => set(d, value), true);
            }
        }

        /// <summary>The turning axis (X / Y / Z) for pieces that rotate or swing; none is lit while they differ.</summary>
        private void GroupAxisRow(List<LevelObject> pieces, List<LevelObjectData> datas)
        {
            int axis = datas[0].axis;
            bool mixed = datas.Any(d => d.axis != axis);
            GUILayout.BeginHorizontal();
            GUILayout.Label(mixed ? "Axis  " + Mixed : "Axis", GUILayout.Width(70));
            for (int i = 0; i < 3; i++)
            {
                bool on = !mixed && axis == i;
                if (GUILayout.Toggle(on, "XYZ"[i].ToString(), Theme.Segment) && !on)
                {
                    int a = i;
                    GroupEdit(pieces, d => d.axis = a, false);
                }
            }
            GUILayout.EndHorizontal();
        }
    }
}
