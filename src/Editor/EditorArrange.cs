using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Building tools in the panel. Arrange (two or more pieces): line them up, spread them out evenly, or mirror
    /// them. Array (one piece or more): make a row of copies, each moved and turned a step further than the last,
    /// for stairs, rows and rings. Every button is one undo step.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _arrangeOpen = true, _arrayOpen;
        private bool _mirrorInPlace;
        private int _arrayCount = 4;
        private Vector3 _arrayOffset = new Vector3(0f, 0.5f, 1f);
        private float _arrayTurn;
        private int _arrayAxis = 1;
        private bool _arrayTypedPivot;
        private Vector3 _arrayPivot;

        private static readonly string[] AxisNames = { "X", "Y", "Z" };

        /// <summary>
        /// A section title with a Show / Hide button. Returns whether it's open. The switch waits until after the
        /// panel is drawn (<see cref="Later"/>), so a pass never draws different controls from the layout before it.
        /// </summary>
        private bool FoldSection(string title, bool open, System.Action toggle)
        {
            GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
            Theme.Section(title);
            GUILayout.FlexibleSpace();
            if (GUILayout.Button(open ? "Hide" : "Show", Theme.Small, GUILayout.Width(64))) Later(toggle);
            GUILayout.EndHorizontal();
            return open;
        }

        // ---------------- panel ----------------

        /// <summary>Arrange (align, spread, mirror) and Array, for a selection of two or more pieces.</summary>
        private void DrawArrangeSection()
        {
            var pieces = SelectionList();
            if (pieces.Count < 2) return;

            if (FoldSection("Arrange", _arrangeOpen, () => _arrangeOpen = !_arrangeOpen))
            {
                BeginCard();
                GUILayout.Label("Line up", Theme.Hint);
                for (int axis = 0; axis < 3; axis++)
                {
                    int a = axis;
                    GUILayout.BeginHorizontal();
                    GUILayout.Label(AxisNames[a], GUILayout.Width(24));
                    if (GUILayout.Button(a == 1 ? "Bottoms" : "Min side")) Later(() => AlignSelection(a, 0));
                    if (GUILayout.Button("Centres")) Later(() => AlignSelection(a, 1));
                    if (GUILayout.Button(a == 1 ? "Tops" : "Max side")) Later(() => AlignSelection(a, 2));
                    GUILayout.EndHorizontal();
                }
                GUILayout.Label("Moves each piece along that axis so its low side, middle or high side lines up with the selection's lowest side, middle or highest side.", Theme.Hint);

                GUILayout.Space(4);
                GUILayout.Label("Spread out evenly", Theme.Hint);
                GUILayout.BeginHorizontal();
                for (int axis = 0; axis < 3; axis++)
                {
                    int a = axis;
                    if (GUILayout.Button("Along " + AxisNames[a])) Later(() => DistributeSelection(a));
                }
                GUILayout.EndHorizontal();
                GUILayout.Label("Spaces the pieces' centres evenly along the axis. The first and last pieces stay where they are. Needs three or more pieces.", Theme.Hint);

                GUILayout.Space(4);
                GUILayout.Label("Mirror", Theme.Hint);
                int mode = SegmentRow(_mirrorInPlace ? 1 : 0, new[] { "Make mirrored copies", "Flip these pieces" });
                if (mode >= 0) _mirrorInPlace = mode == 1;
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Mirror along X")) Later(() => MirrorSelection(0, !_mirrorInPlace));
                if (GUILayout.Button("Mirror along Z")) Later(() => MirrorSelection(2, !_mirrorInPlace));
                GUILayout.EndHorizontal();
                GUILayout.Label("Flips the pieces to the other side of the selection's centre, along X or along Z. Turns, ramp curves, launch directions, spins and motions are flipped too. Game props and game ramps are placed and turned to match, but their models aren't flipped.", Theme.Hint);
                EndCard();
            }
            DrawArraySection();
        }

        /// <summary>Array: copies of the selection (one piece or several) in a row, a ring or a spiral.</summary>
        private void DrawArraySection()
        {
            var pieces = SelectionList();
            if (pieces.Count == 0 || pieces.All(o => o.Kind == ObjectKind.Start)) return;
            if (!FoldSection("Array  ·  make copies", _arrayOpen, () => _arrayOpen = !_arrayOpen)) return;

            BeginCard();
            GUILayout.Label("Makes copies of the selection, each one moved by the offset and turned by the turn, a step further than the one before.", Theme.Hint);
            _arrayCount = Mathf.Clamp(Mathf.RoundToInt(FloatField("Copies", "arrN", _arrayCount, 1f)), 1, 200);
            _arrayOffset = VectorField("Offset", "arrOff", _arrayOffset, 0.5f);
            _arrayTurn = Mathf.Clamp(FloatField("Turn °", "arrTurn", _arrayTurn, 15f), -360f, 360f);

            GUILayout.Label("Turn around the axis", Theme.Hint);
            int axis = SegmentRow(_arrayAxis, new[] { "X", "Y (upright)", "Z" });
            if (axis >= 0) _arrayAxis = axis;

            GUILayout.Label("Turn around the point", Theme.Hint);
            int pivot = SegmentRow(_arrayTypedPivot ? 1 : 0, new[] { "Selection's centre", "A point I type" });
            if (pivot == 1 && !_arrayTypedPivot)
            {
                // Start from the selection's centre, so there's something sensible to edit. The point's fields
                // appear from the next pass on (Later), keeping this pass's controls the same as its layout.
                var centre = RoundVector(GroupBounds(pieces).center);
                Later(() => { _arrayPivot = centre; ClearArrayPivotText(); _arrayTypedPivot = true; });
            }
            else if (pivot == 0 && _arrayTypedPivot) Later(() => _arrayTypedPivot = false);
            if (_arrayTypedPivot)
            {
                _arrayPivot = VectorField("Point", "arrPiv", _arrayPivot, 0.5f);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Use the selection's centre", Theme.GhostButton))
                {
                    _arrayPivot = RoundVector(GroupBounds(pieces).center);
                    ClearArrayPivotText();
                }
                GUILayout.EndHorizontal();
            }

            if (GUILayout.Button($"Spread the turn round a full circle ({360f / (_arrayCount + 1):0.#}° each)", Theme.GhostButton))
            {
                _arrayTurn = 360f / (_arrayCount + 1);
                _fieldText.Remove("arrTurn");
            }
            GUILayout.Label("Stairs: Offset Y 0.5, Z 1, no turn. A ring of bumpers: one bumper, Offset 0, Turn 30° around Y, about a point you type in the middle of the ring.", Theme.Hint);

            int perCopy = pieces.Count(o => o.Kind != ObjectKind.Start);
            string what = perCopy == 1 ? (_arrayCount == 1 ? "1 copy" : $"{_arrayCount} copies") : $"{_arrayCount} × {perCopy} pieces";
            if (GUILayout.Button("Make " + what, Theme.AccentButton)) Later(() => MakeArray(pieces));
            EndCard();
        }

        private void ClearArrayPivotText()
        {
            for (int i = 0; i < 3; i++) _fieldText.Remove("arrPiv" + "xyz"[i]);
        }

        private static Vector3 RoundVector(Vector3 v) =>
            new Vector3(Mathf.Round(v.x * 100f) / 100f, Mathf.Round(v.y * 100f) / 100f, Mathf.Round(v.z * 100f) / 100f);

        // ---------------- align and spread ----------------

        /// <summary>Lines the selection up on <paramref name="axis"/>: by their low sides (0), middles (1) or high sides (2).</summary>
        private void AlignSelection(int axis, int where)
        {
            var pieces = SelectionList();
            if (pieces.Count < 2) return;
            var all = GroupBounds(pieces);
            float target = where == 0 ? all.min[axis] : where == 2 ? all.max[axis] : all.center[axis];
            var shifts = new List<(LevelObject o, float shift)>();
            foreach (var o in pieces)
            {
                var b = o.GetBounds();
                float current = where == 0 ? b.min[axis] : where == 2 ? b.max[axis] : b.center[axis];
                shifts.Add((o, target - current));
            }
            if (shifts.All(s => Mathf.Abs(s.shift) < 0.0005f)) { Toast("Already lined up"); return; }
            PushUndo();
            foreach (var s in shifts) MovePieceBy(s.o, WorldAxes[axis] * s.shift);
            string side = where == 1 ? "centres" : axis == 1 ? (where == 0 ? "bottoms" : "tops") : (where == 0 ? "min sides" : "max sides");
            Toast($"Lined up {pieces.Count} pieces by their {side} on {AxisNames[axis]}");
        }

        /// <summary>Spaces the selection's centres evenly along <paramref name="axis"/>, keeping the first and last.</summary>
        private void DistributeSelection(int axis)
        {
            var pieces = SelectionList();
            if (pieces.Count < 3) { Toast("Spreading out needs three or more pieces"); return; }
            var sorted = pieces.Select(o => (o, c: o.GetBounds().center[axis])).OrderBy(x => x.c).ToList();
            float first = sorted[0].c, last = sorted[sorted.Count - 1].c;
            float step = (last - first) / (sorted.Count - 1);
            PushUndo();
            for (int i = 1; i < sorted.Count - 1; i++)
                MovePieceBy(sorted[i].o, WorldAxes[axis] * (first + step * i - sorted[i].c));
            Toast($"Spread {pieces.Count} pieces evenly along {AxisNames[axis]}");
        }

        /// <summary>Moves a piece (and the pivot it turns around, if it has one).</summary>
        private static void MovePieceBy(LevelObject o, Vector3 shift)
        {
            if (shift.sqrMagnitude < 1e-10f || o.Data.locked) return; // locked pieces stay put
            var d = o.Data;
            var pos = d.position + shift;
            ShiftPivot(d, pos);
            d.position = pos;
            o.Refresh();
        }

        // ---------------- mirror ----------------

        /// <summary>Mirrors the selection across its centre along X (0) or Z (2), as copies or in place.</summary>
        private void MirrorSelection(int axis, bool copies)
        {
            var pieces = SelectionList();
            if (pieces.Count == 0) return;
            float centre = GroupBounds(pieces).center[axis];
            if (copies)
            {
                var made = pieces.Where(o => o.Kind != ObjectKind.Start).Select(o =>
                {
                    var c = o.Data.Clone();
                    MirrorData(c, axis, centre);
                    return c;
                }).ToList();
                if (made.Count == 0) { Toast("A level has only one Start"); return; }
                bool skipped = made.Count < pieces.Count;
                PlaceNewPieces(made, $"Made {made.Count} mirrored copies" + (skipped ? " (not the Start: a level has one)" : ""));
                return;
            }
            PushUndo();
            foreach (var o in pieces)
            {
                if (o.Data.locked) continue; // locked pieces stay put
                MirrorData(o.Data, axis, centre);
                o.Refresh();
            }
            Toast($"Mirrored {pieces.Count} pieces along {AxisNames[axis]}");
        }

        /// <summary>
        /// Mirrors one piece's data across the plane where coordinate <paramref name="axis"/> (0 = X, 2 = Z) equals
        /// <paramref name="centre"/>.
        /// <para>
        /// Sizes can't be negative, so the flip can't be a negative scale. A mirror M applied to a piece turned by R
        /// gives M·R, which isn't a turn; but M·R = (M·R·Fx)·Fx, where Fx flips the piece's own X and M·R·Fx is a
        /// proper turn. So each piece gets the turn M·R·Fx and is flipped along its own X: which changes nothing for
        /// pieces that are the same on both sides of their X (boxes, wedges, cylinders, spheres, pads, signs, launchers),
        /// and is done by hand for the rest: ramp points, a cog's spin and camera, and motions.
        /// </para>
        /// </summary>
        private static void MirrorData(LevelObjectData d, int axis, float centre)
        {
            var p = d.position;
            p[axis] = 2f * centre - p[axis];
            d.position = p;

            // M·R·Fx: forward and up are mirrored, right becomes their cross product.
            var r = Quaternion.Euler(d.rotation);
            var f = Flip(r * Vector3.forward, axis);
            var u = Flip(r * Vector3.up, axis);
            d.rotation = Quaternion.LookRotation(f, u).eulerAngles;

            // Ramps: the points (local) flip along X. Running them backwards keeps a quarter pipe's wall on the
            // mirrored side, and then each point's bank stays as it was (see the note below).
            if (d.Kind == ObjectKind.Ramp && d.points != null)
            {
                foreach (var pt in d.points) pt.position = new Vector3(-pt.position.x, pt.position.y, pt.position.z);
                d.points.Reverse();
            }

            // The cog's riding camera is in its own frame; its spin turns the other way in a mirror.
            d.cogCameraOffset = new Vector3(-d.cogCameraOffset.x, d.cogCameraOffset.y, d.cogCameraOffset.z);
            if (d.Kind == ObjectKind.CogLauncher) d.spin = -d.spin;

            switch (d.Motion)
            {
                case MotionType.Move:
                    d.moveOffset = Flip(d.moveOffset, axis);
                    break;
                case MotionType.Rotate:
                case MotionType.Swing:
                {
                    var pv = d.pivot;
                    pv[axis] = 2f * centre - pv[axis];
                    d.pivot = pv;
                    // A turn around an axis lying in the mirror (not across it) runs the other way.
                    if (d.axis != axis)
                    {
                        if (d.Motion == MotionType.Rotate)
                        {
                            d.rotateSpeed = -d.rotateSpeed;
                            d.phase = Mathf.Repeat(-d.phase, 1f);
                        }
                        else d.phase = Mathf.Repeat(d.phase + 0.5f, 1f); // -sin(x) = sin(x + half a swing)
                    }
                    break;
                }
            }
        }

        private static Vector3 Flip(Vector3 v, int axis)
        {
            v[axis] = -v[axis];
            return v;
        }

        // Why a reversed ramp keeps its bank: the track's right edge is worked out from the direction of travel.
        // Mirroring alone swaps right and left (so the bank would need its sign flipped, and a quarter pipe's one wall
        // would end up on the wrong side); running the points backwards swaps them back, so the mirrored right edge is
        // the new right edge and the same bank raises it.

        // ---------------- array ----------------

        /// <summary>Makes the array's copies of <paramref name="pieces"/> (not the Start) and selects them.</summary>
        private void MakeArray(List<LevelObject> pieces)
        {
            var sources = pieces.Where(o => o != null && _objects.Contains(o) && o.Kind != ObjectKind.Start).Select(o => o.Data).ToList();
            if (sources.Count == 0) { Toast("The Start can't be copied: a level has one"); return; }
            int total = sources.Count * _arrayCount;
            if (total > 1000) { Toast($"That's {total} pieces: make at most 1000 at once"); return; }
            var pivot = _arrayTypedPivot ? _arrayPivot : GroupBounds(pieces).center;
            var axis = WorldAxes[_arrayAxis];
            var copies = new List<LevelObjectData>(total);
            for (int k = 1; k <= _arrayCount; k++)
            {
                var turn = Quaternion.AngleAxis(_arrayTurn * k, axis);
                var shift = _arrayOffset * k;
                foreach (var src in sources) copies.Add(TurnedCopy(src, pivot, turn, shift));
            }
            bool skipped = sources.Count < pieces.Count;
            PlaceNewPieces(copies, $"Made {copies.Count} copies" + (skipped ? " (not the Start: a level has one)" : ""));
        }

        /// <summary>A copy of <paramref name="src"/> turned by <paramref name="turn"/> around <paramref name="pivot"/>, then moved by <paramref name="shift"/>.</summary>
        private static LevelObjectData TurnedCopy(LevelObjectData src, Vector3 pivot, Quaternion turn, Vector3 shift)
        {
            var c = src.Clone();
            c.position = pivot + turn * (src.position - pivot) + shift;
            c.rotation = (turn * Quaternion.Euler(src.rotation)).eulerAngles;
            switch (c.Motion)
            {
                case MotionType.Move:
                    c.moveOffset = turn * src.moveOffset;
                    break;
                case MotionType.Rotate:
                case MotionType.Swing:
                {
                    c.pivot = pivot + turn * (src.pivot - pivot) + shift;
                    // The motion's axis is one of the world's X, Y or Z: take the one the turned axis lies closest to.
                    var a = turn * src.AxisVector;
                    int best = 0;
                    for (int i = 1; i < 3; i++) if (Mathf.Abs(a[i]) > Mathf.Abs(a[best])) best = i;
                    c.axis = best;
                    if (a[best] < 0f)
                    {
                        // Turned upside down: the same motion around the flipped axis runs the other way round.
                        if (c.Motion == MotionType.Rotate) { c.rotateSpeed = -c.rotateSpeed; c.phase = Mathf.Repeat(-c.phase, 1f); }
                        else c.phase = Mathf.Repeat(c.phase + 0.5f, 1f);
                    }
                    break;
                }
            }
            return c;
        }

        /// <summary>
        /// Adds new pieces made from copied data (the same way paste and duplicate do) as one undo step,
        /// and makes them the selection.
        /// </summary>
        private void PlaceNewPieces(List<LevelObjectData> datas, string toast)
        {
            if (datas.Count == 0) return;
            datas = FreshCopies(datas); // copies get fresh group names and aren't hidden or locked
            PushUndo();
            var made = new List<LevelObject>(datas.Count);
            foreach (var data in datas)
            {
                var o = LevelObject.Create(data, _root);
                o.SetEditorVisible(true);
                _objects.Add(o);
                made.Add(o);
            }
            SetSelection(made, made[made.Count - 1]);
            Toast(toast);
        }
    }
}
