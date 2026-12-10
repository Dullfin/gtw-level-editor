using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The Pieces tab (an outliner): every piece in the level as a list, with a search box, an eye to hide a piece
    /// while editing and a lock to keep it from being clicked or moved in the world. Pieces can have names, and
    /// saved groups (a name kept on each piece) sit under a folder row and are selected together when one of
    /// them is clicked in the world. F (or double-clicking a row) frames the mouse-mode camera on the selection.
    /// <para>
    /// The list only lays out the rows that can be seen. IMGUI runs a layout pass and then the event pass (repaint,
    /// click...), and both must make the same layout calls, so the rows and the visible range are worked out once
    /// in the layout pass and reused by the passes that follow it.
    /// </para>
    /// </summary>
    public partial class LevelEditorController
    {
        private static bool Alt => Input.GetKey(KeyCode.LeftAlt) || Input.GetKey(KeyCode.RightAlt);

        // =====================================================================
        // Hide and lock in the world
        // =====================================================================

        /// <summary>Whether a click, a box or the crosshair can pick the piece: not hidden and not locked.</summary>
        private static bool PickableInWorld(LevelObject o) => o != null && !o.Data.editorHidden && !o.Data.locked;

        /// <summary>A collider of a hidden piece: the crosshair and placing look straight through it while editing.</summary>
        private bool HiddenInEditor(Collider c)
        {
            if (!IsEditing || c == null) return false;
            var o = c.GetComponentInParent<LevelObject>();
            return o != null && o != _ghost && o.Data.editorHidden;
        }

        /// <summary>A new piece made from copied data (a duplicate, a paste, the next piece to place): on its own, shown and unlocked.</summary>
        private static void MakeLoneCopy(LevelObjectData d)
        {
            if (d == null) return;
            d.group = "";
            d.editorHidden = false;
            d.locked = false;
        }

        /// <summary>
        /// Copies for pasting, duplicating or placing a prefab. They're shown and unlocked, and each saved group
        /// among them gets a fresh name ("Bridge copy", "Bridge copy 2"...), so the copies form their own group
        /// instead of joining the original one. A group with only one piece among the copies is dropped.
        /// </summary>
        private List<LevelObjectData> FreshCopies(List<LevelObjectData> source)
        {
            var counts = new Dictionary<string, int>();
            foreach (var d in source)
                if (!string.IsNullOrEmpty(d.group)) counts[d.group] = counts.TryGetValue(d.group, out var n) ? n + 1 : 1;
            var used = UsedGroupNames();
            var renamed = new Dictionary<string, string>();
            var result = new List<LevelObjectData>(source.Count);
            foreach (var d in source)
            {
                var c = d.Clone();
                string group = c.group;
                MakeLoneCopy(c);
                if (!string.IsNullOrEmpty(group) && counts[group] > 1)
                {
                    if (!renamed.TryGetValue(group, out var fresh))
                    {
                        fresh = CopyGroupName(group, used);
                        used.Add(fresh);
                        renamed[group] = fresh;
                    }
                    c.group = fresh;
                }
                result.Add(c);
            }
            return result;
        }

        private HashSet<string> UsedGroupNames()
        {
            var used = new HashSet<string>();
            foreach (var o in _objects)
                if (o != null && !string.IsNullOrEmpty(o.Data.group)) used.Add(o.Data.group);
            return used;
        }

        private static readonly Regex CopySuffix = new Regex(@" copy( \d+)?$");

        /// <summary>"Bridge" becomes "Bridge copy", then "Bridge copy 2" and so on, whichever isn't taken.</summary>
        private static string CopyGroupName(string group, HashSet<string> used)
        {
            string root = CopySuffix.Replace(group, "");
            for (int n = 1; ; n++)
            {
                string name = n == 1 ? root + " copy" : $"{root} copy {n}";
                if (!used.Contains(name)) return name;
            }
        }

        /// <summary>The first of "Group 1", "Group 2"... that no piece uses.</summary>
        private string NewGroupName()
        {
            var used = UsedGroupNames();
            for (int n = 1; ; n++)
                if (!used.Contains("Group " + n)) return "Group " + n;
        }

        /// <summary>The pieces of a saved group, in list order.</summary>
        private List<LevelObject> GroupMembers(string group) =>
            _objects.Where(o => o != null && o.Data.group == group).ToList();

        // =====================================================================
        // Saved groups in the world
        // =====================================================================

        /// <summary>
        /// A click on a piece of a saved group selects the whole group (the ones that can be picked: not hidden or
        /// locked), with the clicked piece carrying the handles. Alt+click picks the piece alone. False if it isn't grouped.
        /// </summary>
        private bool SelectSavedGroup(LevelObject hit)
        {
            if (Alt || hit == null || string.IsNullOrEmpty(hit.Data.group)) return false;
            var members = GroupMembers(hit.Data.group).Where(PickableInWorld).ToList();
            if (members.Count < 2) return false;
            SetSelection(members, hit);
            return true;
        }

        /// <summary>Shift+click on a piece of a saved group: adds the whole group to the selection, or takes it out.</summary>
        private bool ToggleSavedGroup(LevelObject hit)
        {
            if (Alt || hit == null || string.IsNullOrEmpty(hit.Data.group)) return false;
            var members = GroupMembers(hit.Data.group).Where(PickableInWorld).ToList();
            if (members.Count < 2) return false;
            var current = SelectionList();
            if (current.Contains(hit))
            {
                current.RemoveAll(members.Contains);
                SetSelection(current, current.Contains(_selected) ? _selected : current.LastOrDefault());
            }
            else
            {
                current.AddRange(members.Where(m => !current.Contains(m)));
                SetSelection(current, hit);
            }
            return true;
        }

        /// <summary>Ctrl+G or the Group button: asks for a name in mouse mode; while flying it takes the next free name.</summary>
        private void StartGroupSelection()
        {
            var pieces = SelectionList();
            if (pieces.Count < 2) { Toast("Select two or more pieces to group them"); return; }
            if (!_cursorMode)
            {
                MakeGroup(pieces, NewGroupName());
                return;
            }
            // Pieces that already share one group offer its name; otherwise the next free one.
            var groups = pieces.Select(o => o.Data.group).Distinct().ToList();
            OpenNamePrompt(NamePrompt.NewGroup, groups.Count == 1 && groups[0] != "" ? groups[0] : NewGroupName(), null, pieces);
            if (_panelTab != PanelTab.Object && _panelTab != PanelTab.Pieces) SetPanelTab(PanelTab.Pieces);
        }

        private void MakeGroup(List<LevelObject> pieces, string name)
        {
            pieces = pieces.Where(o => o != null && _objects.Contains(o)).ToList();
            if (pieces.Count == 0) return;
            PushUndo();
            foreach (var o in pieces) o.Data.group = name;
            _closedGroups.Remove(name);
            Toast($"Grouped {pieces.Count} pieces as \"{name}\". Click one to select them all; Alt+click picks one.", 4f);
        }

        /// <summary>Ctrl+Shift+G: takes the selected pieces out of their groups.</summary>
        private void UngroupSelection()
        {
            var pieces = SelectionList().Where(o => !string.IsNullOrEmpty(o.Data.group)).ToList();
            if (pieces.Count == 0) { Toast("Nothing selected is in a group"); return; }
            PushUndo();
            foreach (var o in pieces) o.Data.group = "";
            Toast(pieces.Count == 1 ? "Took 1 piece out of its group" : $"Ungrouped {pieces.Count} pieces");
        }

        private void RenameGroup(string oldName, string newName)
        {
            if (newName == oldName) return;
            var members = GroupMembers(oldName);
            if (members.Count == 0) return;
            bool merges = _objects.Any(o => o != null && o.Data.group == newName);
            PushUndo();
            foreach (var o in members) o.Data.group = newName;
            if (_closedGroups.Remove(oldName) && !merges) _closedGroups.Add(newName);
            Toast(merges ? $"Moved {members.Count} pieces into \"{newName}\"" : $"Renamed the group to \"{newName}\"");
        }

        // =====================================================================
        // Keys, and framing the camera
        // =====================================================================

        private Vector3 _focusFrom, _focusTo;
        /// <summary>0-1 while the camera glides to a framed selection; -1 when it isn't moving.</summary>
        private float _focusT = -1f;
        private const float FocusGlideSeconds = 0.25f;

        /// <summary>Called every editor frame: Ctrl+G / Ctrl+Shift+G, F, and the camera's glide.</summary>
        private void UpdatePiecesKeys(bool typing)
        {
            if (!typing && Ctrl && EditorKeys.Down(EditorAction.Group))
            {
                if (Shift) UngroupSelection(); else StartGroupSelection();
            }
            if (!typing && !Ctrl && _cursorMode && !Input.GetMouseButton(1) && EditorKeys.Down(EditorAction.FocusSelection))
                FocusSelection();

            if (_focusT < 0f) return;
            var cam = Camera.main;
            // Looking around (right mouse) takes the camera back.
            if (cam == null || !_cursorMode || Input.GetMouseButton(1)) { _focusT = -1f; return; }
            _focusT = Mathf.Min(1f, _focusT + Time.unscaledDeltaTime / FocusGlideSeconds);
            float k = 1f - Mathf.Pow(1f - _focusT, 3f); // eases out
            cam.transform.position = Vector3.Lerp(_focusFrom, _focusTo, k);
            if (_focusT >= 1f) _focusT = -1f;
        }

        /// <summary>
        /// Mouse mode: glides the camera back or forward along the way it looks until the selection fills the view.
        /// The mouse-mode camera is moved directly (the game's camera brain is off), as right-mouse flying does.
        /// </summary>
        private void FocusSelection()
        {
            var cam = Camera.main;
            if (!_cursorMode || cam == null) return;
            var pieces = SelectionList();
            if (pieces.Count == 0) { Toast("Select something to frame it"); return; }
            var box = GroupBounds(pieces);
            float radius = Mathf.Max(0.5f, box.extents.magnitude);
            float halfV = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
            float halfH = Mathf.Atan(Mathf.Tan(halfV) * Mathf.Max(0.1f, cam.aspect));
            float distance = Mathf.Clamp(radius / Mathf.Sin(Mathf.Min(halfV, halfH)) * 1.05f, 2.5f, 500f);
            _focusFrom = cam.transform.position;
            _focusTo = box.center - cam.transform.forward * distance;
            _focusT = 0f;
        }

        // =====================================================================
        // The name box (a new group's name, or renaming one)
        // =====================================================================

        private enum NamePrompt { None, NewGroup, RenameGroup }
        private NamePrompt _namePrompt;
        private string _namePromptText = "";
        private string _namePromptGroup;          // the group being renamed
        private List<LevelObject> _namePromptPieces; // the pieces being grouped
        private bool _namePromptFocus;
        private const string NamePromptControl = "LE_GroupName";

        private void OpenNamePrompt(NamePrompt kind, string text, string group, List<LevelObject> pieces)
        {
            _namePrompt = kind;
            _namePromptText = text ?? "";
            _namePromptGroup = group;
            _namePromptPieces = pieces;
            _namePromptFocus = true;
        }

        private void CloseNamePrompt()
        {
            _namePrompt = NamePrompt.None;
            _namePromptPieces = null;
            _namePromptGroup = null;
            GUIUtility.keyboardControl = 0; // so the editor's keys work again
        }

        private void ConfirmNamePrompt()
        {
            string name = (_namePromptText ?? "").Trim();
            if (name.Length == 0) { Toast("Type a name for the group"); return; }
            if (_namePrompt == NamePrompt.NewGroup && _namePromptPieces != null) MakeGroup(_namePromptPieces, name);
            else if (_namePrompt == NamePrompt.RenameGroup && _namePromptGroup != null) RenameGroup(_namePromptGroup, name);
            CloseNamePrompt();
        }

        /// <summary>The open name box, if any: a text box with OK and Cancel. Enter confirms.</summary>
        private void DrawNamePrompt()
        {
            if (_namePrompt == NamePrompt.None) return;
            bool rename = _namePrompt == NamePrompt.RenameGroup;
            Theme.Section(rename ? "Rename group" : $"Group {_namePromptPieces?.Count ?? 0} pieces");
            BeginCard();
            var e = Event.current;
            bool enter = e.type == EventType.KeyDown && (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                         && GUI.GetNameOfFocusedControl() == NamePromptControl;
            if (enter) e.Use();
            GUI.SetNextControlName(NamePromptControl);
            _namePromptText = GUILayout.TextField(_namePromptText ?? "", 60, GUILayout.Width(AvailableWidth - GUI.skin.textField.margin.horizontal));
            if (_namePromptFocus && e.type == EventType.Repaint)
            {
                GUI.FocusControl(NamePromptControl);
                _namePromptFocus = false;
            }
            GUILayout.Label(rename
                ? "Giving it the name of another group puts these pieces into that group."
                : "Clicking any piece of a group in the world selects all of it. Alt+click picks one piece.", Theme.Hint);
            GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
            if (GUILayout.Button(rename ? "Rename" : "Group", Theme.AccentButton) || enter) Later(ConfirmNamePrompt);
            if (GUILayout.Button("Cancel", Theme.GhostButton)) Later(CloseNamePrompt);
            GUILayout.EndHorizontal();
            EndCard();
        }

        // =====================================================================
        // Panel hooks in the Object tab
        // =====================================================================

        /// <summary>The Object tab: the piece's optional name, and a note when it's grouped, hidden or locked.</summary>
        private void DrawPieceNameField(LevelObject obj)
        {
            var d = obj.Data;
            GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
            GUILayout.Label("Name", GUILayout.Width(70));
            float field = AvailableWidth - 70f - GUI.skin.label.margin.horizontal - GUI.skin.textField.margin.horizontal - 2f;
            d.name = GUILayout.TextField(d.name ?? "", 60, GUILayout.Width(Mathf.Max(40f, field)));
            GUILayout.EndHorizontal();
            string note = "";
            if (!string.IsNullOrEmpty(d.group)) note += $"In the group \"{d.group}\". ";
            if (d.locked) note += "Locked: it can't be clicked, moved or deleted in the world. ";
            if (d.editorHidden) note += "Hidden while editing. ";
            GUILayout.Label(note.Length > 0 ? note + "Change this in the Pieces tab." : "Optional: shown in the Pieces tab.", Theme.Hint);
        }

        /// <summary>The multi-selection panel: Group and Ungroup, and the name box when it's open.</summary>
        private void DrawSavedGroupButtons(List<LevelObject> pieces)
        {
            GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
            if (GUILayout.Button("Group…")) Later(StartGroupSelection);
            if (pieces.Any(o => !string.IsNullOrEmpty(o.Data.group)) && GUILayout.Button("Ungroup", Theme.GhostButton)) Later(UngroupSelection);
            GUILayout.EndHorizontal();
            DrawNamePrompt();
        }

        // =====================================================================
        // The Pieces tab
        // =====================================================================

        private struct OutlinerRow
        {
            public bool Folder;
            public LevelObject Obj;  // a piece row
            public string Group;     // a folder row's group
            public int Count;        // a folder row's number of pieces
            public bool Indent;      // a piece inside a folder
        }

        private const float OutlinerRowHeight = 28f, OutlinerIcon = 28f, OutlinerIndent = 18f, OutlinerArrow = 20f, OutlinerRename = 70f;
        private const string SearchControl = "LE_PieceSearch";

        private string _outlinerSearch = "";
        private readonly HashSet<string> _closedGroups = new HashSet<string>();
        private readonly List<OutlinerRow> _outlinerRows = new List<OutlinerRow>();
        private readonly HashSet<LevelObject> _outlinerSelection = new HashSet<LevelObject>();
        private int _outlinerFirst, _outlinerLast, _outlinerHidden, _outlinerLocked;
        /// <summary>Where the list starts in the panel's scroll area, measured in the last repaint.</summary>
        private float _outlinerTop;
        /// <summary>The selection the list last showed; a new one picked in the world scrolls the list to it.</summary>
        private LevelObject _outlinerSeen;
        private bool _outlinerPicked;

        private GUIStyle _outlinerLabel, _outlinerPlaceholder, _outlinerButton;
        private static Texture2D _eyeIcon, _eyeOffIcon, _lockIcon, _arrowRight, _arrowDown;

        private void DrawPiecesTab()
        {
            var e = Event.current;
            EnsureOutlinerStyles();
            DrawNamePrompt();

            if (e.type == EventType.Layout) BuildOutlinerRows();
            string counts = $"{_objects.Count} piece{(_objects.Count == 1 ? "" : "s")}"
                            + (_outlinerHidden > 0 ? $"  ·  {_outlinerHidden} hidden" : "")
                            + (_outlinerLocked > 0 ? $"  ·  {_outlinerLocked} locked" : "");
            Theme.Section(counts);

            // The search box. The clear button always shows, so typing never adds or removes a control mid-pass.
            float clear = 34f;
            GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
            GUI.SetNextControlName(SearchControl);
            float field = AvailableWidth - clear - GUI.skin.textField.margin.horizontal - Theme.GhostButton.margin.horizontal - 2f;
            _outlinerSearch = GUILayout.TextField(_outlinerSearch ?? "", 60, GUILayout.Width(Mathf.Max(40f, field)));
            if (GUILayout.Button(new GUIContent("×", "Clear the search"), Theme.GhostButton, GUILayout.Width(clear)))
            {
                _outlinerSearch = "";
                GUIUtility.keyboardControl = 0;
            }
            GUILayout.EndHorizontal();
            if (string.IsNullOrEmpty(_outlinerSearch) && e.type == EventType.Repaint && GUI.GetNameOfFocusedControl() != SearchControl)
            {
                var r = GUILayoutUtility.GetLastRect();
                GUI.Label(new Rect(r.x + 12f, r.y + 3f, Mathf.Max(10f, field - 12f), r.height - 6f), "Search by name or kind", _outlinerPlaceholder);
            }

            if (_outlinerRows.Count == 0)
                GUILayout.Label(_objects.Count == 0 ? "The level is empty." : "Nothing matches the search.", Theme.Hint);
            DrawOutlinerRows();

            GUILayout.Space(6);
            GUILayout.Label(
                $"Click a piece to select it, Shift+click to add it. Click a folder to select its group. Double-click, or press {EditorKeys.Name(EditorAction.FocusSelection)}, to frame the camera on the selection. " +
                "The eye hides a piece while editing; the lock stops it being clicked, moved or deleted in the world (you can still pick it here and change it in the Object tab). " +
                $"Group the selection with Ctrl+{EditorKeys.Name(EditorAction.Group)} (Ctrl+Shift+{EditorKeys.Name(EditorAction.Group)} ungroups).",
                Theme.Hint);
        }

        /// <summary>Layout pass only: the rows to show (after the search), and which of them can be seen.</summary>
        private void BuildOutlinerRows()
        {
            _outlinerRows.Clear();
            _outlinerSelection.Clear();
            foreach (var o in SelectionList()) _outlinerSelection.Add(o);

            // A new selection made in the world: open its folder, and scroll to it further down.
            bool reveal = _selected != _outlinerSeen && !_outlinerPicked && _selected != null;
            _outlinerSeen = _selected;
            _outlinerPicked = false;
            if (reveal && !string.IsNullOrEmpty(_selected.Data.group)) _closedGroups.Remove(_selected.Data.group);

            string query = (_outlinerSearch ?? "").Trim();
            bool searching = query.Length > 0;
            _outlinerHidden = _outlinerLocked = 0;

            // Grouped pieces gather under their folder, placed where the group's first piece is in the list.
            var groups = new Dictionary<string, List<LevelObject>>();
            var order = new List<object>(_objects.Count);
            foreach (var o in _objects)
            {
                if (o == null) continue;
                var d = o.Data;
                if (d.editorHidden) _outlinerHidden++;
                if (d.locked) _outlinerLocked++;
                if (string.IsNullOrEmpty(d.group)) { order.Add(o); continue; }
                if (!groups.TryGetValue(d.group, out var list))
                {
                    groups[d.group] = list = new List<LevelObject>();
                    order.Add(d.group);
                }
                list.Add(o);
            }

            foreach (var item in order)
            {
                if (item is LevelObject piece)
                {
                    if (!searching || PieceMatches(piece, query)) _outlinerRows.Add(new OutlinerRow { Obj = piece });
                    continue;
                }
                var group = (string)item;
                var members = groups[group];
                bool groupMatches = searching && group.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
                var shown = searching && !groupMatches ? members.Where(m => PieceMatches(m, query)).ToList() : members;
                if (shown.Count == 0) continue;
                _outlinerRows.Add(new OutlinerRow { Folder = true, Group = group, Count = members.Count });
                if (!searching && _closedGroups.Contains(group)) continue;
                foreach (var m in shown) _outlinerRows.Add(new OutlinerRow { Obj = m, Indent = true });
            }

            float view = Mathf.Max(200f, _window.height); // never less than the panel's visible height
            if (reveal)
            {
                int index = _outlinerRows.FindIndex(r => !r.Folder && r.Obj == _selected);
                if (index >= 0)
                {
                    float y = _outlinerTop + index * OutlinerRowHeight;
                    if (y < _scroll.y || y + OutlinerRowHeight > _scroll.y + view * 0.75f)
                        _scroll.y = Mathf.Max(0f, y - view * 0.3f);
                }
            }

            // Only the rows on screen, with two spare at each end.
            float rel = _scroll.y - _outlinerTop;
            int count = _outlinerRows.Count;
            _outlinerFirst = Mathf.Clamp(Mathf.FloorToInt(rel / OutlinerRowHeight) - 2, 0, count);
            _outlinerLast = Mathf.Clamp(Mathf.CeilToInt((rel + view) / OutlinerRowHeight) + 2, _outlinerFirst, count);
        }

        /// <summary>The list text of a piece: its name, or its kind.</summary>
        private static string PieceLabel(LevelObject o) => string.IsNullOrEmpty(o.Data.name) ? KindName(o.Kind) : o.Data.name;

        private static bool PieceMatches(LevelObject o, string query) =>
            (!string.IsNullOrEmpty(o.Data.name) && o.Data.name.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0)
            || KindName(o.Kind).IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>The visible rows at a fixed height, with empty space standing in for the rest.</summary>
        private void DrawOutlinerRows()
        {
            float width = AvailableWidth;
            int count = _outlinerRows.Count;
            int first = Mathf.Min(_outlinerFirst, count), last = Mathf.Clamp(_outlinerLast, first, count);
            GUILayout.BeginVertical(GUILayout.Width(width));
            var top = GUILayoutUtility.GetRect(width, 0f, GUILayout.Width(width), GUILayout.Height(0f));
            if (Event.current.type == EventType.Repaint) _outlinerTop = top.y;
            if (first > 0) GUILayout.Space(first * OutlinerRowHeight);
            for (int i = first; i < last; i++)
            {
                var r = GUILayoutUtility.GetRect(width, OutlinerRowHeight, GUILayout.Width(width), GUILayout.Height(OutlinerRowHeight));
                DrawOutlinerRow(r, _outlinerRows[i]);
            }
            if (last < count) GUILayout.Space((count - last) * OutlinerRowHeight);
            GUILayout.EndVertical();
        }

        private void DrawOutlinerRow(Rect r, OutlinerRow row)
        {
            if (!row.Folder && row.Obj == null) return; // removed since the layout pass
            var e = Event.current;
            List<LevelObject> members = null;
            bool hidden, locked, selected;
            if (row.Folder)
            {
                members = GroupMembers(row.Group);
                if (members.Count == 0) return;
                hidden = members.All(m => m.Data.editorHidden);
                locked = members.All(m => m.Data.locked);
                selected = members.All(_outlinerSelection.Contains);
            }
            else
            {
                hidden = row.Obj.Data.editorHidden;
                locked = row.Obj.Data.locked;
                selected = _outlinerSelection.Contains(row.Obj);
            }

            var eye = new Rect(r.x, r.y, OutlinerIcon, r.height);
            var lockRect = new Rect(eye.xMax, r.y, OutlinerIcon, r.height);
            float x = lockRect.xMax + (row.Indent ? OutlinerIndent : 0f);
            var arrow = new Rect(x, r.y, row.Folder ? OutlinerArrow : 0f, r.height);
            x = arrow.xMax;
            var rename = row.Folder ? new Rect(r.xMax - OutlinerRename, r.y + 2f, OutlinerRename, r.height - 4f) : new Rect();
            var label = new Rect(x, r.y, Mathf.Max(0f, (row.Folder ? rename.x - 4f : r.xMax) - x), r.height);

            if (e.type == EventType.Repaint)
            {
                var old = GUI.color;
                bool hover = r.Contains(e.mousePosition);
                if (selected || hover || row.Folder)
                {
                    GUI.color = selected ? new Color(Theme.Accent.r, Theme.Accent.g, Theme.Accent.b, 0.22f)
                              : new Color(1f, 1f, 1f, hover ? 0.07f : 0.035f);
                    GUI.DrawTexture(r, Texture2D.whiteTexture);
                }
                GUI.color = new Color(1f, 1f, 1f, hidden ? 0.35f : eye.Contains(e.mousePosition) ? 1f : 0.7f);
                DrawIcon(eye, hidden ? _eyeOffIcon : _eyeIcon);
                GUI.color = locked ? Theme.Accent : new Color(1f, 1f, 1f, lockRect.Contains(e.mousePosition) ? 0.6f : 0.18f);
                DrawIcon(lockRect, _lockIcon);
                if (row.Folder)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.75f);
                    bool open = !_closedGroups.Contains(row.Group) || (_outlinerSearch ?? "").Trim().Length > 0;
                    DrawIcon(arrow, open ? _arrowDown : _arrowRight);
                }
                GUI.color = new Color(1f, 1f, 1f, hidden ? 0.45f : 1f);
                string text = row.Folder
                    ? $"<b>{row.Group}</b>  <color={Theme.MutedHex}>{row.Count} pieces</color>"
                    : string.IsNullOrEmpty(row.Obj.Data.name) ? KindName(row.Obj.Kind)
                    : $"{row.Obj.Data.name}  <color={Theme.MutedHex}>{KindName(row.Obj.Kind)}</color>";
                GUI.Label(label, text, _outlinerLabel);
                GUI.color = old;
            }

            if (row.Folder && GUI.Button(rename, "Rename", _outlinerButton))
            {
                var g = row.Group;
                Later(() => OpenNamePrompt(NamePrompt.RenameGroup, g, g, null));
            }

            if (e.type != EventType.MouseDown || e.button != 0 || !r.Contains(e.mousePosition)) return;
            var mouse = e.mousePosition;
            bool shift = e.shift, twice = e.clickCount >= 2;
            var obj = row.Obj;
            string group = row.Group;
            e.Use();
            GUIUtility.keyboardControl = 0; // leave the search box, so F and the other keys work
            if (eye.Contains(mouse)) Later(() => SetHidden(row.Folder ? GroupMembers(group) : new List<LevelObject> { obj }, !hidden));
            else if (lockRect.Contains(mouse)) Later(() => SetLocked(row.Folder ? GroupMembers(group) : new List<LevelObject> { obj }, !locked));
            else if (row.Folder && arrow.Contains(mouse))
                Later(() => { if (!_closedGroups.Remove(group)) _closedGroups.Add(group); });
            else if (row.Folder) Later(() => ClickFolderRow(group, shift, twice));
            else Later(() => ClickPieceRow(obj, shift, twice));
        }

        private static void DrawIcon(Rect cell, Texture2D icon)
        {
            const float size = 18f;
            GUI.DrawTexture(new Rect(cell.x + (cell.width - size) * 0.5f, cell.y + (cell.height - size) * 0.5f, size, size), icon);
        }

        private void ClickPieceRow(LevelObject obj, bool shift, bool twice)
        {
            if (obj == null || !_objects.Contains(obj)) return;
            _outlinerPicked = true;
            if (shift) ToggleInSelection(obj);
            else Select(obj);
            if (twice) FocusSelection();
        }

        private void ClickFolderRow(string group, bool shift, bool twice)
        {
            var members = GroupMembers(group);
            if (members.Count == 0) return;
            _outlinerPicked = true;
            if (shift)
            {
                var current = SelectionList();
                current.AddRange(members.Where(m => !current.Contains(m)));
                SetSelection(current, members.Contains(_selected) ? _selected : members[members.Count - 1]);
            }
            else SetSelection(members, members.Contains(_selected) ? _selected : members[members.Count - 1]);
            if (twice) FocusSelection();
        }

        private void SetHidden(List<LevelObject> pieces, bool hide)
        {
            pieces = pieces.Where(o => o != null && _objects.Contains(o) && o.Data.editorHidden != hide).ToList();
            if (pieces.Count == 0) return;
            PushUndo();
            foreach (var o in pieces)
            {
                o.Data.editorHidden = hide;
                o.ApplyEditorHidden();
            }
        }

        private void SetLocked(List<LevelObject> pieces, bool locked)
        {
            pieces = pieces.Where(o => o != null && _objects.Contains(o) && o.Data.locked != locked).ToList();
            if (pieces.Count == 0) return;
            PushUndo();
            foreach (var o in pieces) o.Data.locked = locked;
            if (locked) _drag = DragKind.None;
        }

        // ---------------- styles and icons ----------------

        private void EnsureOutlinerStyles()
        {
            if (_outlinerLabel == null)
            {
                _outlinerLabel = new GUIStyle(GUI.skin.label)
                {
                    wordWrap = false, clipping = TextClipping.Clip, richText = true, alignment = TextAnchor.MiddleLeft,
                    padding = new RectOffset(4, 4, 0, 0), margin = new RectOffset(0, 0, 0, 0),
                };
                _outlinerPlaceholder = new GUIStyle(_outlinerLabel);
                _outlinerPlaceholder.normal.textColor = Theme.Muted;
                _outlinerButton = new GUIStyle(Theme.GhostButton) { fontSize = 12, padding = new RectOffset(4, 4, 2, 2), margin = new RectOffset(0, 0, 0, 0) };
            }
            if (_eyeIcon != null) return;
            // Drawn here rather than taken from the font, which may not have these symbols. Coordinates run -1 to 1, y up.
            _eyeIcon = MakeIcon((u, v) => EyeShape(u, v));
            _eyeOffIcon = MakeIcon((u, v) =>
            {
                float slash = Mathf.Abs(u + v) / 1.4142f; // the line from top left to bottom right
                return slash < 0.1f && Mathf.Abs(u) < 0.8f || (EyeShape(u, v) && slash > 0.22f);
            });
            _lockIcon = MakeIcon((u, v) =>
            {
                bool body = Mathf.Abs(u) < 0.62f && v > -0.85f && v < 0.08f && !(u * u + (v + 0.36f) * (v + 0.36f) < 0.018f);
                float ring = Mathf.Sqrt(u * u + (v - 0.08f) * (v - 0.08f));
                bool shackle = v >= 0.08f && ring < 0.46f && ring > 0.28f;
                return body || shackle;
            });
            _arrowRight = MakeIcon((u, v) => u > -0.35f && Mathf.Abs(v) < 0.6f * (0.55f - u) / 0.9f);
            _arrowDown = MakeIcon((u, v) => v < 0.35f && Mathf.Abs(u) < 0.6f * (v + 0.55f) / 0.9f);
        }

        private static bool EyeShape(float u, float v)
        {
            float outer = 0.58f * (1f - u * u);
            bool outline = Mathf.Abs(v) < outer && Mathf.Abs(v) > outer - 0.17f && Mathf.Abs(u) < 0.98f;
            bool pupil = u * u + v * v < 0.27f * 0.27f;
            return outline || pupil;
        }

        /// <summary>A white 32×32 icon from a shape test, smoothed by testing 4×4 points per pixel.</summary>
        private static Texture2D MakeIcon(Func<float, float, bool> inside)
        {
            const int size = 32, sub = 4;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    int hits = 0;
                    for (int sy = 0; sy < sub; sy++)
                        for (int sx = 0; sx < sub; sx++)
                        {
                            float u = (x + (sx + 0.5f) / sub) / size * 2f - 1f;
                            float v = (y + (sy + 0.5f) / sub) / size * 2f - 1f;
                            if (inside(u, v)) hits++;
                        }
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)(255 * hits / (sub * sub)));
                }
            tex.SetPixels32(pixels);
            tex.Apply();
            return tex;
        }
    }
}
