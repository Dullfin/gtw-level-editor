using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>Everything in the editor that a key does (besides choosing objects with the number keys).</summary>
    public enum EditorAction
    {
        // anywhere
        Snap, HidePlayer,
        // flying
        FlyUp, FlyDown, Fast,
        // placing
        TurnLeft, TurnRight, TiltBack, TiltForward, ResetTurn, LaunchSlower, LaunchFaster, DeleteAimed,
        // drawing a ramp
        BankLeft, BankRight, ResetRampPoint, RemoveRampPoint, FinishRamp,
        // mouse mode
        HandlesMove, HandlesRotate, HandlesScale, HandleSpace, DeleteSelected,
        CameraForward, CameraBack, CameraLeft, CameraRight, CameraDown, CameraUp,
        // with Ctrl held
        Undo, Redo, Copy, Paste, Duplicate, SelectAll,
        // added later (saved by name, so new ones go at the end)
        FocusSelection, Group,
        // playing
        RespawnCheckpoint,
        // choosing objects, in the order of LevelEditorController.Hotbar
        PickPlatform, PickRamp, PickWedge, PickCylinder, PickSphere, PickJumpPad, PickBumper, PickLauncher,
        PickWallLauncher, PickCogLauncher, PickCheckpoint, PickStart, PickFinish, PickKillZone, PickPendulum, PickSign,
    }

    /// <summary>
    /// The editor's key bindings: up to two keys per action, saved in the config's "Keys" section
    /// (e.g. "Delete, Backspace") and changed from the panel's Controls tab.
    /// </summary>
    internal static class EditorKeys
    {
        public sealed class Info
        {
            public EditorAction Action;
            public string Group;
            public string Label;
            public KeyCode[] Defaults;
            public ConfigEntry<string> Entry;
            public KeyCode Primary = KeyCode.None, Secondary = KeyCode.None;
            /// <summary>Object keys: Shift is part of the key (Shift+1 is not 1), so each slot says whether it needs Shift.</summary>
            public bool ExactShift;
            public bool[] DefaultShift = { false, false };
            public bool PrimaryShift, SecondaryShift;
        }

        public const string Anywhere = "Anywhere", Flying = "Flying", Placing = "Placing (fly mode)",
            Ramp = "Drawing a ramp", Mouse = "Mouse mode", WithCtrl = "With Ctrl held",
            Playing = "Playing", Objects = "Choosing objects";

        /// <summary>Groups whose keys work at the same time, so a key must not do two things in them.</summary>
        public static readonly string[][] ActiveTogether =
        {
            new[] { Anywhere, Flying, Placing, WithCtrl, Objects },
            new[] { Anywhere, Flying, Ramp, WithCtrl, Objects },
            new[] { Anywhere, Mouse, WithCtrl, Objects },
            new[] { Playing },
        };

        public static readonly List<Info> All = new List<Info>();
        private static readonly Dictionary<EditorAction, Info> ByAction = new Dictionary<EditorAction, Info>();

        private static void Add(EditorAction a, string group, string label, params KeyCode[] defaults)
        {
            var info = new Info { Action = a, Group = group, Label = label, Defaults = defaults };
            All.Add(info);
            ByAction[a] = info;
        }

        static EditorKeys()
        {
            Add(EditorAction.Snap, Anywhere, "Snapping on / off", KeyCode.G);
            Add(EditorAction.HidePlayer, Anywhere, "Hide my character", KeyCode.H);

            Add(EditorAction.FlyUp, Flying, "Fly up", KeyCode.Space);
            Add(EditorAction.FlyDown, Flying, "Fly down", KeyCode.LeftAlt);
            Add(EditorAction.Fast, Flying, "Fast (and with the wheel: height / width)", KeyCode.LeftShift);

            Add(EditorAction.TurnLeft, Placing, "Turn left", KeyCode.Q);
            Add(EditorAction.TurnRight, Placing, "Turn right", KeyCode.E);
            Add(EditorAction.TiltBack, Placing, "Tilt back", KeyCode.R);
            Add(EditorAction.TiltForward, Placing, "Tilt forward", KeyCode.F);
            Add(EditorAction.ResetTurn, Placing, "Reset turn and distance", KeyCode.T);
            Add(EditorAction.LaunchSlower, Placing, "Launch speed down", KeyCode.LeftBracket);
            Add(EditorAction.LaunchFaster, Placing, "Launch speed up", KeyCode.RightBracket);
            Add(EditorAction.DeleteAimed, Placing, "Delete the aimed object", KeyCode.Delete, KeyCode.Backspace);

            Add(EditorAction.BankLeft, Ramp, "Bank left", KeyCode.Q);
            Add(EditorAction.BankRight, Ramp, "Bank right", KeyCode.E);
            Add(EditorAction.ResetRampPoint, Ramp, "Reset height, bank and distance", KeyCode.T);
            Add(EditorAction.RemoveRampPoint, Ramp, "Remove the last point", KeyCode.Backspace);
            Add(EditorAction.FinishRamp, Ramp, "Finish the ramp", KeyCode.Return, KeyCode.KeypadEnter);

            Add(EditorAction.HandlesMove, Mouse, "Move handles", KeyCode.W);
            Add(EditorAction.HandlesRotate, Mouse, "Rotate handles", KeyCode.E);
            Add(EditorAction.HandlesScale, Mouse, "Scale handles", KeyCode.R);
            Add(EditorAction.HandleSpace, Mouse, "Handles along the world or the piece's own axes", KeyCode.X);
            Add(EditorAction.DeleteSelected, Mouse, "Delete the selection", KeyCode.Delete);
            Add(EditorAction.CameraForward, Mouse, "Camera forward (right mouse held)", KeyCode.W);
            Add(EditorAction.CameraBack, Mouse, "Camera back", KeyCode.S);
            Add(EditorAction.CameraLeft, Mouse, "Camera left", KeyCode.A);
            Add(EditorAction.CameraRight, Mouse, "Camera right", KeyCode.D);
            Add(EditorAction.CameraDown, Mouse, "Camera down", KeyCode.Q);
            Add(EditorAction.CameraUp, Mouse, "Camera up", KeyCode.E, KeyCode.Space);
            Add(EditorAction.FocusSelection, Mouse, "Frame the camera on the selection", KeyCode.F);

            Add(EditorAction.Undo, WithCtrl, "Undo (Ctrl+Shift: redo)", KeyCode.Z);
            Add(EditorAction.Redo, WithCtrl, "Redo", KeyCode.Y);
            Add(EditorAction.Copy, WithCtrl, "Copy", KeyCode.C);
            Add(EditorAction.Paste, WithCtrl, "Paste", KeyCode.V);
            Add(EditorAction.Duplicate, WithCtrl, "Duplicate", KeyCode.D);
            Add(EditorAction.SelectAll, WithCtrl, "Select everything (mouse mode)", KeyCode.A);
            Add(EditorAction.Group, WithCtrl, "Group the selection (Ctrl+Shift: ungroup)", KeyCode.G);

            Add(EditorAction.RespawnCheckpoint, Playing, "Back to the last checkpoint", KeyCode.T);

            var digits = new[] { KeyCode.Alpha1, KeyCode.Alpha2, KeyCode.Alpha3, KeyCode.Alpha4, KeyCode.Alpha5, KeyCode.Alpha6, KeyCode.Alpha7, KeyCode.Alpha8, KeyCode.Alpha9, KeyCode.Alpha0 };
            string[] names = { "Platform", "Ramp", "Wedge", "Cylinder", "Sphere", "Jump pad", "Bumper", "Launcher", "Wall launcher", "Cog launcher", "Checkpoint", "Start", "Finish", "Kill zone", "Pendulum", "Sign" };
            for (int i = 0; i < names.Length; i++)
            {
                Add(EditorAction.PickPlatform + i, Objects, names[i], i < 10 ? digits[i] : digits[i - 10]);
                var info = All[All.Count - 1];
                info.ExactShift = true;
                info.DefaultShift = new[] { i >= 10, false };
            }
        }

        /// <summary>Binds every action to the config; missing or unreadable entries use the defaults.</summary>
        public static void Bind(ConfigFile config)
        {
            foreach (var info in All)
            {
                info.Entry = config.Bind("Keys", info.Action.ToString(), Format(info.Defaults, info.DefaultShift),
                    $"{info.Group}: {info.Label}. One or two Unity key names separated by a comma{(info.ExactShift ? ", each optionally with \"Shift+\" in front" : "")}; empty for none. Change it in the editor panel's Controls tab.");
                Parse(info);
            }
        }

        private static void Parse(Info info)
        {
            info.Primary = info.Secondary = KeyCode.None;
            info.PrimaryShift = info.SecondaryShift = false;
            var parts = (info.Entry?.Value ?? "").Split(',');
            int n = 0;
            foreach (var raw in parts)
            {
                var s = raw.Trim();
                bool shift = false;
                if (s.StartsWith("Shift+", StringComparison.OrdinalIgnoreCase)) { shift = info.ExactShift; s = s.Substring(6).Trim(); }
                if (s.Length == 0 || !Enum.TryParse(s, true, out KeyCode k) || k == KeyCode.None) continue;
                if (n == 0) { info.Primary = k; info.PrimaryShift = shift; }
                else if (n == 1) { info.Secondary = k; info.SecondaryShift = shift; }
                n++;
            }
        }

        private static string Format(KeyCode[] keys, bool[] shifts = null)
        {
            var list = new List<string>();
            for (int i = 0; i < keys.Length; i++)
                if (keys[i] != KeyCode.None) list.Add((shifts != null && i < shifts.Length && shifts[i] ? "Shift+" : "") + keys[i]);
            return string.Join(", ", list);
        }

        public static Info Get(EditorAction a) => ByAction[a];

        public static void Set(EditorAction a, int slot, KeyCode key, bool shift = false)
        {
            var info = Get(a);
            shift = shift && info.ExactShift && key != KeyCode.None;
            if (slot == 0) { info.Primary = key; info.PrimaryShift = shift; } else { info.Secondary = key; info.SecondaryShift = shift; }
            if (info.Primary == KeyCode.None && info.Secondary != KeyCode.None)
            {
                info.Primary = info.Secondary; info.PrimaryShift = info.SecondaryShift;
                info.Secondary = KeyCode.None; info.SecondaryShift = false;
            }
            if (info.Entry != null) info.Entry.Value = Format(new[] { info.Primary, info.Secondary }, new[] { info.PrimaryShift, info.SecondaryShift });
        }

        private static bool ShiftHeld => Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift);

        public static void ResetAll()
        {
            foreach (var info in All)
            {
                if (info.Entry != null) info.Entry.Value = Format(info.Defaults, info.DefaultShift);
                Parse(info);
            }
        }

        public static bool Down(EditorAction a)
        {
            var i = Get(a);
            if (i.ExactShift)
            {
                bool shift = ShiftHeld;
                return (i.Primary != KeyCode.None && Input.GetKeyDown(i.Primary) && shift == i.PrimaryShift)
                    || (i.Secondary != KeyCode.None && Input.GetKeyDown(i.Secondary) && shift == i.SecondaryShift);
            }
            return (i.Primary != KeyCode.None && Input.GetKeyDown(i.Primary)) || (i.Secondary != KeyCode.None && Input.GetKeyDown(i.Secondary));
        }

        public static bool Held(EditorAction a)
        {
            var i = Get(a);
            return (i.Primary != KeyCode.None && Input.GetKey(i.Primary)) || (i.Secondary != KeyCode.None && Input.GetKey(i.Secondary));
        }

        /// <summary>The action's keys for the help texts, e.g. "Delete" or "Return / KeypadEnter".</summary>
        public static string Name(EditorAction a)
        {
            var i = Get(a);
            if (i.Primary == KeyCode.None) return "unbound";
            return i.Secondary == KeyCode.None ? SlotName(i, 0) : SlotName(i, 0) + " / " + SlotName(i, 1);
        }

        /// <summary>One slot's key, with "Shift+" in front when the object key needs Shift.</summary>
        public static string SlotName(Info i, int slot)
        {
            var k = slot == 0 ? i.Primary : i.Secondary;
            bool shift = slot == 0 ? i.PrimaryShift : i.SecondaryShift;
            return (shift && k != KeyCode.None ? "Shift+" : "") + KeyName(k);
        }

        /// <summary>Short, readable key names.</summary>
        public static string KeyName(KeyCode k)
        {
            switch (k)
            {
                case KeyCode.None: return "—";
                case KeyCode.LeftBracket: return "[";
                case KeyCode.RightBracket: return "]";
                case KeyCode.Return: return "Enter";
                case KeyCode.KeypadEnter: return "Num Enter";
                case KeyCode.LeftAlt: return "Alt";
                case KeyCode.RightAlt: return "Right Alt";
                case KeyCode.LeftShift: return "Shift";
                case KeyCode.RightShift: return "Right Shift";
                case KeyCode.LeftControl: return "Ctrl";
                case KeyCode.RightControl: return "Right Ctrl";
                case KeyCode.Semicolon: return ";";
                case KeyCode.Quote: return "'";
                case KeyCode.Comma: return ",";
                case KeyCode.Period: return ".";
                case KeyCode.Slash: return "/";
                case KeyCode.Backslash: return "\\";
                case KeyCode.Minus: return "-";
                case KeyCode.Equals: return "=";
                case KeyCode.BackQuote: return "`";
            }
            var s = k.ToString();
            if (s.StartsWith("Alpha")) return s.Substring(5);
            if (s.StartsWith("Keypad")) return "Num " + s.Substring(6);
            return s;
        }

        /// <summary>Other actions that share a key with <paramref name="info"/> while both are active.</summary>
        public static List<Info> Conflicts(Info info)
        {
            var result = new List<Info>();
            foreach (var other in All)
            {
                if (other == info || !ActiveAtOnce(info.Group, other.Group)) continue;
                if (Shares(info, other)) result.Add(other);
            }
            return result;
        }

        private static bool Shares(Info a, Info b)
        {
            var ak = new[] { a.Primary, a.Secondary };
            var ash = new[] { a.PrimaryShift, a.SecondaryShift };
            var bk = new[] { b.Primary, b.Secondary };
            var bsh = new[] { b.PrimaryShift, b.SecondaryShift };
            for (int x = 0; x < 2; x++)
                for (int y = 0; y < 2; y++)
                {
                    if (ak[x] == KeyCode.None || ak[x] != bk[y]) continue;
                    // Two object keys only clash when they agree on Shift too.
                    if (a.ExactShift && b.ExactShift && ash[x] != bsh[y]) continue;
                    return true;
                }
            return false;
        }

        private static bool ActiveAtOnce(string a, string b)
        {
            // Ctrl shortcuts only fire with Ctrl held, so they only clash with each other.
            if ((a == WithCtrl) != (b == WithCtrl)) return false;
            foreach (var set in ActiveTogether)
                if (Array.IndexOf(set, a) >= 0 && Array.IndexOf(set, b) >= 0) return true;
            return false;
        }
    }
}
