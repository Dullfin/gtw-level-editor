using System.Collections.Generic;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Placing objects in mouse mode: pick an object (top bar, Place tab or its key) and the ghost follows the mouse;
    /// a left click places it and keeps going, a right click without dragging (or picking the same object again) stops.
    /// Ramps are drawn point by point, as in fly mode, with the mouse instead of the crosshair.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _mousePlacing;
        private Vector2 _rightPressAt;

        private static List<RampPoint> DefaultRampPoints() => new List<RampPoint>
        {
            new RampPoint { position = new Vector3(0f, 2f, 0f), width = 3f },
            new RampPoint { position = new Vector3(2f, 1f, 5f), width = 3f },
            new RampPoint { position = new Vector3(0f, 0f, 10f), width = 3f },
        };

        private static LevelObjectData MousePlacingData(ObjectKind kind) => LevelObjectData.CreateDefault(kind);

        private void StartMousePlacing(ObjectKind kind)
        {
            if (!_cursorMode) { SetKind(kind); return; }
            if (kind != ObjectKind.Ramp || !_rampTool) SetKind(kind); // keeps a ramp already being drawn
            if (_ghost != null && kind != ObjectKind.Ramp) _ghost.gameObject.SetActive(false); // shown once it's under the mouse
            _mousePlacing = true;
            _drag = DragKind.None;
            _pressPending = _boxing = false;
            Toast(kind == ObjectKind.Ramp
                ? $"Drawing a ramp: click to add points, {EditorKeys.Name(EditorAction.FinishRamp)} or click the last point to finish, right-click to stop"
                : $"Placing {KindName(kind)}: click to place. {EditorKeys.Name(EditorAction.TurnLeft)}/{EditorKeys.Name(EditorAction.TurnRight)} turn, right-click to stop", 3f);
        }

        private void StopMousePlacing(bool quiet = false)
        {
            if (!_mousePlacing) return;
            _mousePlacing = false;
            if (_rampTool)
            {
                // Leaving mouse mode keeps a half-drawn ramp to carry on in fly mode; stopping here drops it.
                if (!quiet) { _draft.Clear(); DestroyGhost(); }
            }
            else if (_ghost != null) _ghost.gameObject.SetActive(!_cursorMode);
            if (!quiet) Toast("Stopped placing");
        }

        private void MousePlacingUpdate(Camera cam, bool typing, bool flying)
        {
            // A right click that doesn't turn the camera stops placing (or drops the ramp being drawn).
            if (Input.GetMouseButtonDown(1)) _rightPressAt = MousePos;
            if (Input.GetMouseButtonUp(1) && Vector2.Distance(MousePos, _rightPressAt) < 6f)
            {
                if (_rampTool && _draft.Count > 0) { _draft.Clear(); DestroyGhost(); Toast("Ramp dropped"); }
                else StopMousePlacing();
                return;
            }

            if (_rampTool)
            {
                if (flying || typing) return;
                RampDrawUpdate(Shift, MouseRay(cam), mouse: true);
                return;
            }

            if (_ghost == null) SpawnGhost(MousePlacingData(_kind));

            if (!typing && !flying && !Ctrl)
            {
                if (EditorKeys.Down(EditorAction.TurnLeft)) _ghostEuler.y -= 15f;
                if (EditorKeys.Down(EditorAction.TurnRight)) _ghostEuler.y += 15f;
                if (EditorKeys.Down(EditorAction.TiltBack)) _ghostEuler.x -= 15f;
                if (EditorKeys.Down(EditorAction.TiltForward)) _ghostEuler.x += 15f;
                if (EditorKeys.Down(EditorAction.ResetTurn)) _ghostEuler = LevelObjectData.CreateDefault(_kind).rotation;
                bool lower = EditorKeys.Down(EditorAction.LaunchSlower), raise = EditorKeys.Down(EditorAction.LaunchFaster);
                if ((lower || raise) && _ghost.Data.HasForce)
                {
                    _ghost.Data.force = Mathf.Clamp(_ghost.Data.force + (raise ? 1f : -1f) * (Shift ? 5f : 1f), 0f, 200f);
                    Toast($"{KindName(_kind)} launch: {_ghost.Data.force:0} m/s");
                }
            }

            bool overUi = MouseOverWindow();
            _ghost.gameObject.SetActive(!overUi);
            if (overUi) return;
            PositionGhost(MouseRay(cam), 400f, 15f);

            if (_mouseDown && !flying)
            {
                GUIUtility.keyboardControl = 0;
                PlaceGhost();
                // A picked-up or pasted ramp: PlaceGhost hands over to drawing new ramps.
            }
        }
    }
}
