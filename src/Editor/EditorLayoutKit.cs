using System;
using System.Collections.Generic;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The panel's layout kit. Unity's GUI doesn't wrap or shrink a row that's too wide: it stretches the whole
    /// panel and pushes everything past the right edge. So the panel's content is laid out against one measured
    /// width, kept on a stack: <see cref="AvailableWidth"/> is the room at the current point, and a card
    /// (<see cref="BeginCard"/>) narrows it for what's inside by its own padding. Everything that lays out side
    /// by side (tile grids, colour swatches, rows of buttons) goes through the helpers here, which wrap onto more
    /// lines instead of growing past that width. A row that still can't fit is reported once in the log.
    /// </summary>
    public partial class LevelEditorController
    {
        private readonly List<float> _widthStack = new List<float>();
        private readonly HashSet<string> _overflowWarned = new HashSet<string>();
        private GUIStyle _tileCaptionStyle, _tileNoteStyle, _tileBadgeStyle, _tileEditStyle;

        /// <summary>The width the panel's content has: the window less its padding, the scroll area's padding and its scrollbar.</summary>
        private float PanelInnerWidth
        {
            get
            {
                var skin = Theme.Skin;
                if (skin == null) return Mathf.Max(200f, _window.width - 60f);
                var bar = skin.verticalScrollbar;
                float scrollbar = (bar.fixedWidth > 0f ? bar.fixedWidth : 16f) + bar.margin.horizontal;
                return Mathf.Max(200f, _window.width - skin.window.padding.horizontal - skin.scrollView.padding.horizontal - scrollbar - 2f);
            }
        }

        /// <summary>The room at this point of the panel: its full width, less every card it's inside.</summary>
        private float AvailableWidth => _widthStack.Count > 0 ? _widthStack[_widthStack.Count - 1] : PanelInnerWidth;

        private void ResetWidths()
        {
            _widthStack.Clear();
            _widthStack.Add(PanelInnerWidth);
        }

        private void PushWidth(float width) => _widthStack.Add(Mathf.Max(80f, width));

        private void PopWidth()
        {
            if (_widthStack.Count > 1) _widthStack.RemoveAt(_widthStack.Count - 1);
        }

        /// <summary>A card (a padded box) exactly as wide as the room here; what's inside gets its inner width.</summary>
        private void BeginCard(GUIStyle style = null)
        {
            style = style ?? Theme.Card;
            float outer = AvailableWidth - style.margin.horizontal;
            GUILayout.BeginVertical(style, GUILayout.Width(outer));
            PushWidth(outer - style.padding.horizontal);
        }

        private void EndCard()
        {
            PopWidth();
            GUILayout.EndVertical();
        }

        /// <summary>
        /// After a row is drawn, compares how wide it really came out with the width it was given (margins and
        /// fixed sizes can add up past it) and logs once if it's wider: the check that catches layout mistakes.
        /// </summary>
        private void CheckRowWidth(string what, float planned)
        {
            if (Event.current.type != EventType.Repaint) return;
            float actual = GUILayoutUtility.GetLastRect().width;
            if (actual > planned + 1f && _overflowWarned.Add(what + " (measured)"))
                Plugin.Log.LogWarning($"Panel layout: {what} came out {actual:0} px wide but was given {planned:0} px.");
        }

        /// <summary>Logs once when something can't fit the room it has (so a layout mistake shows up straight away).</summary>
        private void WarnOverflow(string what, float needed)
        {
            if (needed <= AvailableWidth + 0.5f || !_overflowWarned.Add(what)) return;
            Plugin.Log.LogWarning($"Panel layout: {what} needs {needed:0} px but has {AvailableWidth:0} px.");
        }

        private void EnsureTileStyles()
        {
            if (_tileCaptionStyle != null) return;
            int small = Mathf.Max(10, Theme.Hint.fontSize - 1);
            // Names wrap onto two lines under their tile, cut off only past that.
            // No side margins: Unity adds a style's margins outside a fixed width, which would widen every column.
            _tileCaptionStyle = new GUIStyle(Theme.Hint) { wordWrap = true, clipping = TextClipping.Clip, alignment = TextAnchor.UpperCenter, fontSize = small, margin = new RectOffset(0, 0, 2, 0) };
            _tileCaptionStyle.fixedHeight = _tileCaptionStyle.lineHeight * 2f + 2f;
            _tileEditStyle = new GUIStyle(Theme.Small) { margin = new RectOffset(2, 0, 2, 0) };
            _tileNoteStyle = new GUIStyle(Theme.Hint) { wordWrap = true, alignment = TextAnchor.MiddleCenter, fontSize = small };
            _tileBadgeStyle = new GUIStyle(Theme.Hint) { alignment = TextAnchor.LowerRight, wordWrap = false, fontSize = small };
        }

        // ---------------- tile grid ----------------

        /// <summary>One square in a <see cref="TileGrid"/>.</summary>
        private class Tile
        {
            public Texture Picture;          // drawn inside the tile (scaled to fit)
            public bool Fill;                // or: fills the whole tile, cropped (texture swatches)
            public Action<Rect> Draw;        // or: draws the tile's face itself (a folder icon...)
            public string Placeholder = "…"; // shown while there's no picture
            public string Label;             // under the tile (wraps onto two lines)
            public string Badge;             // small text in the bottom-right corner ("×20")
            public string Tooltip;           // reported back when the mouse is over the tile
            public bool Ring;                // outlined (the chosen one)
            public Action Click;
            public Action Edit;              // adds a "..." button beside the label
        }

        /// <summary>
        /// Square tiles in rows that always fit the room here: as many columns of about <paramref name="target"/>
        /// pixels as fit, stretched to fill the width exactly. <paramref name="afterRow"/> runs after each row with
        /// the index of every tile in it, so a strip can open right under its tile. Returns the tile under the
        /// mouse (its tooltip or label), or null.
        /// </summary>
        private string TileGrid(IList<Tile> tiles, float target, Action<int> afterRow = null, bool captions = true)
        {
            EnsureTileStyles();
            const float gap = 6f;
            float width = AvailableWidth;
            WarnOverflow("tile grid", Mathf.Min(target, 40f)); // tiles shrink to fit; only a tiny room is a problem
            int columns = Mathf.Max(1, Mathf.FloorToInt((width + gap) / (target + gap)));
            float tile = Mathf.Floor((width - gap * (columns - 1)) / columns);
            string hovered = null;
            for (int start = 0; start < tiles.Count; start += columns)
            {
                int end = Mathf.Min(tiles.Count, start + columns);
                GUILayout.BeginHorizontal(GUILayout.Width(width));
                for (int i = start; i < end; i++)
                {
                    if (i > start) GUILayout.Space(gap);
                    var t = tiles[i];
                    GUILayout.BeginVertical(GUILayout.Width(tile));
                    var r = GUILayoutUtility.GetRect(tile, tile, GUILayout.Width(tile), GUILayout.Height(tile));
                    if (t.Draw != null) t.Draw(r);
                    else
                    {
                        GUI.Box(r, GUIContent.none, Theme.Row);
                        if (t.Picture != null && t.Fill) GUI.DrawTexture(r, t.Picture, ScaleMode.ScaleAndCrop);
                        else if (t.Picture != null) GUI.DrawTexture(new Rect(r.x + 3f, r.y + 3f, r.width - 6f, r.height - 6f), t.Picture, ScaleMode.ScaleToFit);
                        else if (!string.IsNullOrEmpty(t.Placeholder)) GUI.Label(r, t.Placeholder, _tileNoteStyle);
                    }
                    bool over = r.Contains(Event.current.mousePosition);
                    if (over) hovered = t.Tooltip ?? t.Label;
                    if (t.Ring || over) DrawTileRing(r);
                    if (t.Badge != null) GUI.Label(new Rect(r.x, r.y, r.width - 5f, r.height - 3f), t.Badge, _tileBadgeStyle);
                    if (GUI.Button(r, GUIContent.none, GUIStyle.none)) t.Click?.Invoke();
                    if (captions)
                    {
                        if (t.Edit != null)
                        {
                            GUILayout.BeginHorizontal(GUILayout.Width(tile));
                            GUILayout.Label(t.Label ?? "", _tileCaptionStyle, GUILayout.Width(Mathf.Max(10f, tile - 30f)));
                            if (GUILayout.Button(new GUIContent("...", "Rename, move or delete"), _tileEditStyle, GUILayout.Width(28))) t.Edit();
                            GUILayout.EndHorizontal();
                        }
                        else GUILayout.Label(t.Label ?? "", _tileCaptionStyle, GUILayout.Width(tile));
                    }
                    GUILayout.EndVertical();
                }
                GUILayout.EndHorizontal();
                CheckRowWidth("tile grid", width);
                if (afterRow != null) for (int i = start; i < end; i++) afterRow(i);
                GUILayout.Space(gap);
            }
            return hovered;
        }

        // ---------------- wrapping rows ----------------

        /// <summary>
        /// A label and a row of colour swatches that wraps onto more lines when the panel is narrow.
        /// Returns the colour clicked, or null.
        /// </summary>
        private Color? SwatchRow(string label, float labelWidth, IList<Color> colours, Color current, Func<Color, Color, bool> same)
        {
            var style = Theme.Swatch;
            float swatch = style.fixedWidth + style.margin.horizontal;
            WarnOverflow("colour row " + label, labelWidth + 4f + swatch);
            float labelSpace = labelWidth + GUI.skin.label.margin.horizontal;
            int perLine = Mathf.Max(1, Mathf.FloorToInt((AvailableWidth - labelSpace - 2f) / swatch));
            Color? picked = null;
            var old = GUI.backgroundColor;
            for (int start = 0; start < colours.Count; start += perLine)
            {
                GUILayout.BeginHorizontal(GUILayout.Width(AvailableWidth));
                if (start == 0) GUILayout.Label(label, GUILayout.Width(labelWidth));
                else GUILayout.Space(labelSpace);
                for (int i = start; i < Mathf.Min(colours.Count, start + perLine); i++)
                {
                    var c = colours[i];
                    GUI.backgroundColor = c;
                    if (GUILayout.Button(GUIContent.none, style)) picked = c;
                    if (same(c, current))
                    {
                        var r = GUILayoutUtility.GetLastRect();
                        GUI.backgroundColor = Color.white;
                        GUI.Box(new Rect(r.x - 3, r.y - 3, r.width + 6, r.height + 6), GUIContent.none, Theme.SwatchRing);
                    }
                }
                GUI.backgroundColor = old;
                GUILayout.FlexibleSpace();
                GUILayout.EndHorizontal();
                CheckRowWidth("colour row " + label, AvailableWidth);
            }
            GUI.backgroundColor = old;
            return picked;
        }

        /// <summary>One item in a <see cref="FlowRow"/>: a button (or, without an action, a plain label).</summary>
        private struct FlowItem
        {
            public string Text;
            public GUIStyle Style;
            public Action Click;
            public FlowItem(string text, GUIStyle style, Action click = null) { Text = text; Style = style; Click = click; }
        }

        /// <summary>Buttons and labels side by side, wrapping onto more lines rather than growing past the room here.</summary>
        private void FlowRow(IList<FlowItem> items)
        {
            float width = AvailableWidth, used = 0f;
            GUILayout.BeginHorizontal(GUILayout.Width(width));
            foreach (var item in items)
            {
                var style = item.Style ?? GUI.skin.label;
                var content = new GUIContent(item.Text);
                float natural = style.CalcSize(content).x + style.margin.horizontal;
                WarnOverflow("row item " + item.Text, natural); // a single item wider than the row gets squeezed
                float w = Mathf.Min(width, natural);
                if (used > 0f && used + w > width)
                {
                    GUILayout.FlexibleSpace();
                    GUILayout.EndHorizontal();
                    GUILayout.BeginHorizontal(GUILayout.Width(width));
                    used = 0f;
                }
                if (item.Click != null) { if (GUILayout.Button(content, style, GUILayout.MaxWidth(w))) item.Click(); }
                else GUILayout.Label(content, style, GUILayout.MaxWidth(w));
                used += w;
            }
            GUILayout.FlexibleSpace();
            GUILayout.EndHorizontal();
            CheckRowWidth("wrapping row", width);
        }
    }
}
