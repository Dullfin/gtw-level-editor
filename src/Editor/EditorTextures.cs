using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The panel's texture picker: the game's surface textures as tiles (grid-like ones first), with a search
    /// box and pages, "None" for plain colour, and how many metres one repeat covers. Used for one piece, or for
    /// every piece in a selection at once.
    /// </summary>
    public partial class LevelEditorController
    {
        private const int TexturePageSize = 24;
        private string _textureSearch = "";
        private int _texturePage;
        private float _groupTextureEditTime = -10f;
        private GUIStyle _textureTileNote;

        private void DrawTextureFields(List<LevelObject> pieces, bool group)
        {
            var targets = pieces.Where(o => o != null && o.CanTexture).ToList();
            if (targets.Count == 0) return;
            var first = targets[0].Data;
            string current = first.texture ?? "";
            bool mixed = targets.Any(o => (o.Data.texture ?? "") != current);
            if (_textureTileNote == null) _textureTileNote = new GUIStyle(Theme.Hint) { alignment = TextAnchor.MiddleCenter, wordWrap = false };

            GUILayout.Space(4);
            GUILayout.BeginHorizontal();
            GUILayout.Label("Texture", GUILayout.Width(70));
            string name = mixed ? "Mixed"
                        : current.Length == 0 ? "None (plain colour)"
                        : SurfaceTextures.Get(current)?.Name ?? current + " (not in this world)";
            GUILayout.Label(name, Theme.Hint, GUILayout.ExpandWidth(true));
            if ((current.Length > 0 || mixed) && GUILayout.Button("None", Theme.GhostButton, GUILayout.Width(64))) ApplyTexture(targets, "", group);
            GUILayout.EndHorizontal();

            var all = SurfaceTextures.All;
            if (!GameArt.HasCopy) DrawGameArtOffer();
            if (all.Count == 0)
            {
                GUILayout.Label("No game textures were found in this world's loaded files.", Theme.Hint);
                return;
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label("Search", GUILayout.Width(70));
            string search = GUILayout.TextField(_textureSearch ?? "", 40);
            if (search != _textureSearch) { _textureSearch = search; _texturePage = 0; }
            GUILayout.EndHorizontal();

            IList<SurfaceTextures.Entry> matches = string.IsNullOrEmpty(_textureSearch)
                ? (IList<SurfaceTextures.Entry>)all.ToList()
                : all.Where(e => e.Name.IndexOf(_textureSearch, StringComparison.OrdinalIgnoreCase) >= 0).ToList();
            int pages = Mathf.Max(1, Mathf.CeilToInt(matches.Count / (float)TexturePageSize));
            _texturePage = Mathf.Clamp(_texturePage, 0, pages - 1);

            int start = _texturePage * TexturePageSize, end = Mathf.Min(matches.Count, start + TexturePageSize);
            var tiles = new List<Tile>();
            for (int i = start; i < end; i++)
            {
                var e = matches[i];
                tiles.Add(new Tile
                {
                    Picture = SurfaceTextures.Peek(e),
                    Fill = true,
                    Placeholder = e.Failed ? "×" : "…",
                    Tooltip = e.Name,
                    Ring = !mixed && e.Key == current,
                    Click = () => ApplyTexture(targets, e.Key, group),
                });
            }
            string hovered = TileGrid(tiles, 48f, captions: false);
            if (matches.Count == 0) GUILayout.Label("No textures match.", Theme.Hint);
            GUILayout.Label(hovered ?? " ", Theme.Hint);

            if (pages > 1)
            {
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("‹", Theme.GhostButton, GUILayout.Width(36))) _texturePage = Mathf.Max(0, _texturePage - 1);
                GUILayout.Label($"Page {_texturePage + 1} of {pages}  ·  {matches.Count} textures", Theme.Hint, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("›", Theme.GhostButton, GUILayout.Width(36))) _texturePage = Mathf.Min(pages - 1, _texturePage + 1);
                GUILayout.EndHorizontal();
            }

            if (!mixed && current.Length > 0)
            {
                float size = Mathf.Clamp(FloatField("Texture m", "texsize", first.textureSize, 0.5f), 0.1f, 100f);
                if (!Mathf.Approximately(size, first.textureSize))
                {
                    if (group && Time.unscaledTime - _groupTextureEditTime > 1.5f) PushUndo(); // one undo step per burst of changes
                    _groupTextureEditTime = Time.unscaledTime;
                    MarkChanged();
                    foreach (var o in targets) { o.Data.textureSize = size; o.Refresh(); }
                }
            }
            GUILayout.Label("The game's own materials, with their surface detail and shine. The colour tints them: white shows them as in the game. Texture m is how many metres one repeat covers.", Theme.Hint);
        }

        /// <summary>The button that makes the one-time copy of the game's scene-only materials and props.</summary>
        private void DrawGameArtOffer()
        {
            if (_artBuilding)
            {
                GUILayout.Label(_artStatus, Theme.Hint);
                return;
            }
            GUILayout.Label("More of the game's materials (the Doinkler dev grid, marble, carpet, concrete walls…) and its furniture props are only inside its levels. Copy them once to this PC: the editor loads each level hidden for a few seconds, a minute or two in all.", Theme.Hint);
            if (GUILayout.Button("Copy the game's art (one time)", Theme.AccentButton)) StartGameArtCopy();
            if (_artStatus.Length > 0) GUILayout.Label(_artStatus, Theme.Hint);
        }

        private void ApplyTexture(List<LevelObject> targets, string key, bool group)
        {
            if (group) PushUndo();
            foreach (var o in targets)
            {
                // A texture is usually wanted as it looks: going from plain colour to a texture starts it untinted.
                // Each game material has a natural size (one wood ramp tile is about 4 m) and its own colour
                // (white for most): picking one starts it there, so it looks as it does in the game.
                var surface = SurfaceTextures.Get(key);
                if (surface != null && key != o.Data.texture)
                {
                    o.Data.textureSize = surface.Size;
                    o.Data.color = surface.Tint;
                }
                o.Data.texture = key;
                o.Refresh();
            }
        }
    }
}
