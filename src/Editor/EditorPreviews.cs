using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Jump arcs while editing: where a jump pad, a Jump pad surface or a cog launcher throws you, drawn in the
    /// launcher path's yellow. The flight is stepped with the game's own gravity and air drag (TorquePhysics,
    /// as the player's ball uses), from a standstill and with no stick input, and stops where the ball would
    /// hit a piece of the level, below the kill height, or after 4 seconds.
    /// Each arc is cached and worked out again only when its piece (or the level's piece count) changes.
    /// </summary>
    public partial class LevelEditorController
    {
        public ConfigEntry<bool> ShowAllJumpArcs;

        private const float ArcSeconds = 4f;
        /// <summary>Seconds of flight per drawn (and collision-checked) segment.</summary>
        private const float ArcSegmentTime = 0.05f;
        private const int ArcMaxPoints = 120;
        /// <summary>Arcs of unselected pads worked out per frame at most, so turning on "every pad" never stalls a frame.</summary>
        private const int ArcRefreshesPerFrame = 6;
        /// <summary>The cog's grab disc reaches 0.555 of its size from the axis (LevelObject.CogGripMesh).</summary>
        private const float CogGripRadius = 0.555f;

        private class JumpArc
        {
            public int Signature;
            public bool Valid, Landed;
            public readonly List<Vector3> Points = new List<Vector3>();
        }

        private readonly Dictionary<LevelObject, JumpArc> _arcs = new Dictionary<LevelObject, JumpArc>();
        private readonly RaycastHit[] _arcHits = new RaycastHit[16];
        private readonly List<Vector2> _arcLandings = new List<Vector2>();
        private readonly List<LevelObject> _arcStale = new List<LevelObject>();
        private int _arcFrame = -1, _arcRefreshes;

        private bool AllJumpArcs => ShowAllJumpArcs != null && ShowAllJumpArcs.Value;

        /// <summary>The Controls tab's option.</summary>
        private void DrawJumpArcSetting()
        {
            if (ShowAllJumpArcs == null) return;
            bool all = GUILayout.Toggle(ShowAllJumpArcs.Value, "Show jump arcs for every pad");
            if (all != ShowAllJumpArcs.Value) ShowAllJumpArcs.Value = all;
        }

        /// <summary>Pieces that throw you in a known direction: jump pads, cogs and flat-topped or sloped Jump pad surfaces.</summary>
        private static bool HasJumpArc(LevelObjectData d)
        {
            switch (d.Kind)
            {
                case ObjectKind.JumpPad:
                case ObjectKind.CogLauncher:
                    return true;
                case ObjectKind.Platform:
                case ObjectKind.Cylinder:
                case ObjectKind.Sphere:
                case ObjectKind.Wedge:
                    return d.Surface == SurfaceType.JumpPad;
                default:
                    // Ramps and game ramps throw you along the surface where you land, which can be anything.
                    return false;
            }
        }

        private void DrawJumpArcs(Camera cam, float ui)
        {
            if (_arcFrame != Time.frameCount) { _arcFrame = Time.frameCount; _arcRefreshes = 0; }
            _arcLandings.Clear();
            BeginLineBatch();
            if (AllJumpArcs)
            {
                foreach (var o in _objects)
                    if (o != null && o != _selected && HasJumpArc(o.Data)) DrawJumpArc(cam, ui, o, faint: true);
            }
            if (_selected != null && HasJumpArc(_selected.Data)) DrawJumpArc(cam, ui, _selected, faint: false);
            if (_ghost != null && _ghost.gameObject.activeSelf && !_rampTool && HasJumpArc(_ghost.Data)) DrawJumpArc(cam, ui, _ghost, faint: false);
            EndLineBatch();
            var color = new Color(1f, 0.75f, 0.2f, 0.9f);
            foreach (var p in _arcLandings) Dot(p, 9f * ui, color);
            if (_arcs.Count > _objects.Count + 16) PurgeArcs();
        }

        private void DrawJumpArc(Camera cam, float ui, LevelObject o, bool faint)
        {
            var arc = ArcFor(o, urgent: !faint);
            if (arc == null || !arc.Valid || arc.Points.Count < 2) return;
            var color = faint ? new Color(1f, 0.75f, 0.2f, 0.45f) : new Color(1f, 0.75f, 0.2f, 0.9f);
            float width = (faint ? 2f : 3f) * ui;
            var pts = arc.Points;
            Vector2 prev = ToGui(cam, pts[0], out bool prevVis);
            for (int i = 1; i < pts.Count; i++)
            {
                var g = ToGui(cam, pts[i], out bool vis);
                if (vis && prevVis) Line(prev, g, color, width);
                prev = g;
                prevVis = vis;
            }
            if (arc.Landed && prevVis && !faint) _arcLandings.Add(prev);
        }

        /// <summary>The piece's cached arc, worked out again if the piece changed (unselected pads wait their turn).</summary>
        private JumpArc ArcFor(LevelObject o, bool urgent)
        {
            var player = GameBridge.Player;
            var tp = player != null ? player.TorquePhysics : null;
            float gravity = tp != null ? tp.GravityMagnitude : 9.8f;
            float ball = player != null ? Mathf.Clamp(player.BallRadius, 0.05f, 3f) : 0.5f;
            int sig = ArcSignature(o, gravity, ball);
            if (!_arcs.TryGetValue(o, out var arc)) { arc = new JumpArc { Signature = sig ^ 1 }; _arcs[o] = arc; }
            if (arc.Signature == sig) return arc;
            if (!urgent)
            {
                if (_arcRefreshes >= ArcRefreshesPerFrame) return arc; // keep showing the old one until its turn
                _arcRefreshes++;
            }
            arc.Signature = sig;
            arc.Points.Clear();
            arc.Landed = false;
            arc.Valid = LaunchOf(o, ball, out var start, out var velocity) && velocity.sqrMagnitude > 0.25f;
            if (arc.Valid) SimulateArc(o, tp, gravity, ball, start, velocity, arc);
            return arc;
        }

        private int ArcSignature(LevelObject o, float gravity, float ball)
        {
            var d = o.Data;
            var t = o.transform;
            unchecked
            {
                int h = 17;
                h = h * 31 + t.position.GetHashCode();
                h = h * 31 + t.rotation.GetHashCode();
                h = h * 31 + t.lossyScale.GetHashCode();
                h = h * 31 + (int)d.Kind;
                h = h * 31 + (int)d.Surface;
                h = h * 31 + d.force.GetHashCode();
                h = h * 31 + d.spin.GetHashCode();
                h = h * 31 + d.slopeCurve.GetHashCode();
                h = h * 31 + gravity.GetHashCode();
                h = h * 31 + ball.GetHashCode();
                // Something placed or deleted may now be in the way.
                h = h * 31 + _objects.Count;
                h = h * 31 + (_level.useKillHeight ? _level.killHeight.GetHashCode() : 7);
                return h;
            }
        }

        /// <summary>
        /// Where the ball's centre starts and how fast it leaves, matching the game code each piece uses:
        /// LevelObject.Launch adds force × direction (from a standstill, that is the whole speed); a cog lets go
        /// with the speed of its rim, at the top of the wheel.
        /// </summary>
        private static bool LaunchOf(LevelObject o, float ball, out Vector3 start, out Vector3 velocity)
        {
            var d = o.Data;
            var t = o.transform;
            start = t.position;
            velocity = Vector3.zero;
            switch (d.Kind)
            {
                case ObjectKind.CogLauncher:
                {
                    // It spins around its local up (LevelObjectLaunchers.FixedUpdateLauncher).
                    var axis = t.up;
                    var top = Vector3.ProjectOnPlane(Vector3.up, axis);
                    if (top.sqrMagnitude < 0.01f || Mathf.Abs(d.spin) < 1f) return false; // a flat turntable has no top to let go at
                    var scale = t.lossyScale;
                    float radius = CogGripRadius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) + ball;
                    var arm = top.normalized * radius;
                    start = t.position + arm;
                    velocity = Vector3.Cross(axis * (d.spin * Mathf.Deg2Rad), arm);
                    return true;
                }
                case ObjectKind.Wedge:
                {
                    if (d.force <= 0f) return false;
                    // The middle of the slope, thrown off along its normal (the contact normal there).
                    var mid = LevelObject.WedgeSlopePoint(d.slopeCurve, 0.5f, 0f);
                    var along = t.TransformVector(LevelObject.WedgeSlopePoint(d.slopeCurve, 0.52f, 0f) - LevelObject.WedgeSlopePoint(d.slopeCurve, 0.48f, 0f));
                    var normal = Vector3.Cross(along, t.right);
                    if (normal.sqrMagnitude < 1e-8f) return false;
                    normal.Normalize();
                    if (Vector3.Dot(normal, t.up) < 0f) normal = -normal;
                    start = t.TransformPoint(mid) + normal * ball;
                    velocity = normal * d.force;
                    return true;
                }
                default:
                {
                    // Jump pads and the launch zone above a platform, cylinder or sphere throw you along the piece's up.
                    if (d.force <= 0f) return false;
                    var up = t.up;
                    start = t.TransformPoint(new Vector3(0f, 0.5f, 0f)) + up * ball;
                    velocity = up * d.force;
                    return true;
                }
            }
        }

        /// <summary>Steps the flight like the physics does (gravity, then the game's air drag, then the move) and stops at the first piece it meets.</summary>
        private void SimulateArc(LevelObject self, Isto.GTW.Player.TorquePhysics tp, float gravity, float ball, Vector3 start, Vector3 velocity, JumpArc arc)
        {
            float dt = Mathf.Clamp(Time.fixedDeltaTime, 0.005f, 0.05f);
            int steps = Mathf.Max(1, Mathf.RoundToInt(ArcSegmentTime / dt));
            var curve = tp != null ? tp.DragSpeedCurve : null;
            float baseDrag = tp != null ? tp.VelocityDrag : 0f;
            bool kill = _level.useKillHeight;
            float killY = _level.killHeight;
            var pos = start;
            var v = velocity;
            arc.Points.Add(pos);
            for (float time = 0f; time < ArcSeconds && arc.Points.Count < ArcMaxPoints;)
            {
                var from = pos;
                for (int k = 0; k < steps; k++)
                {
                    v += Vector3.down * (gravity * dt);
                    float drag = baseDrag + (curve != null ? curve.Evaluate(v.magnitude) : 0f);
                    v *= Mathf.Clamp01(1f - drag * dt);
                    pos += v * dt;
                    time += dt;
                }
                if (ArcHit(self, from, pos, ball, out var hit))
                {
                    arc.Points.Add(hit);
                    arc.Landed = true;
                    return;
                }
                arc.Points.Add(pos);
                if (kill && pos.y < killY) return;
            }
        }

        /// <summary>Where the ball's centre stops if it meets a piece of the level (not the one throwing it) between a and b.</summary>
        private bool ArcHit(LevelObject self, Vector3 a, Vector3 b, float ball, out Vector3 hit)
        {
            hit = b;
            var d = b - a;
            float length = d.magnitude;
            if (length < 1e-4f) return false;
            var dir = d / length;
            int n = Physics.SphereCastNonAlloc(a, ball * 0.9f, dir, _arcHits, length, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < n; i++)
            {
                var h = _arcHits[i];
                if (h.distance <= 0f || h.distance >= best || h.collider == null) continue; // 0: overlapping at the start (the launching piece itself)
                var owner = h.collider.GetComponentInParent<LevelObject>();
                if (owner == null || owner == self) continue; // the player's ball and anything not part of the level
                best = h.distance;
            }
            if (best == float.MaxValue) return false;
            hit = a + dir * best;
            return true;
        }

        private void PurgeArcs()
        {
            _arcStale.Clear();
            foreach (var key in _arcs.Keys) if (key == null) _arcStale.Add(key);
            foreach (var key in _arcStale) _arcs.Remove(key);
            _arcStale.Clear();
        }
    }
}
