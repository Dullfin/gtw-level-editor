using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// World or Local handles (toggled with X). World: the move and scale handles and the rotate rings
    /// line up with the world's X, Y and Z. Local: they line up with the selected piece's own axes, so a
    /// tilted launcher's blue arrow runs along its track. Snapping moves in whole grid steps along a
    /// tilted axis, and works as before on an axis that lines up with the world.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _localHandles;
        private Rect _handleChipRect;
        /// <summary>Which of the piece's sizes (X, Y or Z) the scale handle being dragged changes.</summary>
        private int _dragScaleIndex;

        private void ToggleHandleSpace()
        {
            _localHandles = !_localHandles;
            Toast(_localHandles ? "Handles follow the piece's own axes (Local)" : "Handles follow the world axes (World)");
        }

        /// <summary>The direction (world space) of handle <paramref name="i"/>: a world axis, or the piece's own in Local mode.</summary>
        private Vector3 HandleAxis(int i) =>
            _localHandles && _selected != null ? _selected.transform.rotation * WorldAxes[i] : WorldAxes[i];

        /// <summary>The world axis (0-2) that <paramref name="v"/> runs along, either way, or -1 if it's tilted.</summary>
        private static int AlignedWorldAxis(Vector3 v)
        {
            for (int i = 0; i < 3; i++)
                if (Mathf.Abs(v[i]) > 0.9999f) return i;
            return -1;
        }

        /// <summary>
        /// The piece's size (X, Y or Z) that scale handle <paramref name="handle"/> changes. Local: its own.
        /// World: the handle points along a world axis, and changes whichever of the piece's sizes lies
        /// closest to that axis (each handle a different one).
        /// </summary>
        private int ScaleComponent(int handle)
        {
            if (_localHandles || _selected == null) return handle;
            var rot = _selected.transform.rotation;
            var dots = new float[3, 3];
            for (int w = 0; w < 3; w++)
                for (int l = 0; l < 3; l++)
                    dots[w, l] = Mathf.Abs(Vector3.Dot(WorldAxes[w], rot * WorldAxes[l]));
            // Greedy pairing, best match first, so two handles never share one size.
            var worldTaken = new bool[3];
            var localTaken = new bool[3];
            var pick = new[] { 0, 1, 2 };
            for (int n = 0; n < 3; n++)
            {
                int bw = -1, bl = -1;
                float best = -1f;
                for (int w = 0; w < 3; w++)
                    for (int l = 0; l < 3; l++)
                        if (!worldTaken[w] && !localTaken[l] && dots[w, l] > best) { best = dots[w, l]; bw = w; bl = l; }
                worldTaken[bw] = localTaken[bl] = true;
                pick[bw] = bl;
            }
            return pick[handle];
        }

        /// <summary>The plane the yellow square drags along: the ground, or in Local mode the tilted piece's own X/Z plane.</summary>
        private Vector3 PlaneHandleNormal()
        {
            if (!_localHandles || _selected == null) return Vector3.up;
            var up = HandleAxis(1);
            return AlignedWorldAxis(up) == 1 ? Vector3.up : up;
        }

        /// <summary>
        /// Where a drag along <paramref name="axis"/> by <paramref name="dist"/> metres from <paramref name="start"/> lands,
        /// snapped. Along a world axis: the usual snapping (faces of nearby pieces, else the grid; grid only without a
        /// <paramref name="mover"/>). Along a tilted axis: whole grid steps from where the drag began.
        /// </summary>
        private Vector3 SnapMoveAlong(LevelObject mover, Vector3 start, Vector3 axis, float dist)
        {
            int w = AlignedWorldAxis(axis);
            if (w >= 0)
            {
                // Exactly along the world axis, so the other two coordinates don't creep.
                var exact = WorldAxes[w] * Mathf.Sign(axis[w]);
                var p = start + exact * dist;
                var bounds = mover != null ? BoundsAt(mover, p) : new Bounds(p, Vector3.zero);
                return SnapPosition(mover, bounds, p, w == 0, w == 1, w == 2);
            }
            _snapTargets.Clear();
            _snapTargetsFrame = Time.frameCount;
            return start + axis * (_snap ? Snap(dist) : dist);
        }

        /// <summary>
        /// The yellow square's drag: <paramref name="delta"/> is how far the mouse moved on the drag plane. On the
        /// ground it keeps the height and snaps as usual; on a tilted piece's own plane it snaps in grid steps along
        /// the piece's X and Z.
        /// </summary>
        private Vector3 PlaneDragTarget(Camera cam, Vector3 delta, LevelObject mover)
        {
            var n = _dragAxisVec;
            if (_dragPlaneNormal != n) delta = HorizontalFromScreen(cam, delta);
            if (n == Vector3.up)
            {
                var pos = _dragStartPos + delta;
                pos.y = _dragStartPos.y;
                if (mover != null) return SnapPosition(mover, BoundsAt(mover, pos), pos, true, false, true);
                if (_snap) { pos.x = Snap(pos.x); pos.z = Snap(pos.z); }
                return pos;
            }
            var ax = HandleAxis(0);
            var az = HandleAxis(2);
            float a = Vector3.Dot(delta, ax), b = Vector3.Dot(delta, az);
            _snapTargets.Clear();
            _snapTargetsFrame = Time.frameCount;
            if (_snap) { a = Snap(a); b = Snap(b); }
            return _dragStartPos + ax * a + az * b;
        }

        // ---------------- indicator and settings ----------------

        /// <summary>A small button by the object bar showing World or Local; click it (or press X) to switch.</summary>
        private void DrawHandleSpaceChip()
        {
            _handleChipRect = default;
            if (!_cursorMode || _rampTool) return;
            const float w = 112f, h = 54f, gap = 8f;
            Rect r;
            if (Docked && _hotbarRect.x - DockToolbarRect.x >= w + ToolbarPad + gap)
                r = new Rect(DockToolbarRect.x + ToolbarPad, (ToolbarHeight - h) / 2f, w, h);
            else
            {
                var view = GameViewRect;
                r = new Rect(view.x + 12f, view.y + 12f, w, h);
            }
            _handleChipRect = r;
            string key = $"<size=11><color={Theme.MutedHex}>Axes  {EditorKeys.Name(EditorAction.HandleSpace)}</color></size>";
            if (GUI.Button(r, $"{key}\n{(_localHandles ? "Local" : "World")}", _hotbarStyle ?? Theme.Chip)) ToggleHandleSpace();
        }

        /// <summary>The World / Local choice, for the Controls tab.</summary>
        private void DrawHandleSpaceSettings()
        {
            Theme.Section("Handles");
            BeginCard();
            int pick = SegmentRow(_localHandles ? 1 : 0, new[] { "World axes", "The piece's own axes" });
            if (pick == 0 && _localHandles) ToggleHandleSpace();
            else if (pick == 1 && !_localHandles) ToggleHandleSpace();
            GUILayout.Label($"Which way the move and scale handles and the rotate rings point. World: always along the world's X, Y and Z. Local: along the selected piece's own axes, so on a tilted launcher the blue arrow runs along its track. {EditorKeys.Name(EditorAction.HandleSpace)} switches, and the button beside the object bar shows which is on. With snapping, a tilted axis moves in whole grid steps.", Theme.Hint);
            EndCard();
        }
    }
}
