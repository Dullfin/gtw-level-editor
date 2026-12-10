using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// The panel's Place tab: every object as a picture tile, grouped into Shapes, Gameplay and Markers, plus which
    /// of them are pinned to the top bar. The pictures are drawn like prefab pictures, from each kind's defaults.
    /// </summary>
    public partial class LevelEditorController
    {
        public ConfigEntry<string> TopBarKinds;

        private const string KindPathPrefix = "kind:";
        private Dictionary<ObjectKind, PrefabEntry> _kindEntries;
        private string _pinnedSource;
        private List<ObjectKind> _pinned = new List<ObjectKind>();

        /// <summary>The objects pinned to the top bar, in order (from the config).</summary>
        private List<ObjectKind> PinnedKinds
        {
            get
            {
                string source = TopBarKinds?.Value ?? "";
                if (source == _pinnedSource) return _pinned;
                _pinnedSource = source;
                _pinned = source.Split(',')
                    .Select(s => Enum.TryParse(s.Trim(), true, out ObjectKind k) ? (ObjectKind?)k : null)
                    .Where(k => k.HasValue && Array.IndexOf(Hotbar, k.Value) >= 0)
                    .Select(k => k.Value).Distinct().ToList();
                return _pinned;
            }
        }

        private void TogglePinned(ObjectKind k)
        {
            var list = new List<ObjectKind>(PinnedKinds);
            if (!list.Remove(k))
            {
                // Keep the bar in the Place tab's order.
                list.Add(k);
                list = list.OrderBy(x => Array.IndexOf(PlaceOrder, x)).ToList();
            }
            if (TopBarKinds != null) TopBarKinds.Value = string.Join(", ", list);
        }

        private static ObjectKind[] _placeOrder;
        private static ObjectKind[] PlaceOrder => _placeOrder ?? (_placeOrder = HotbarCategories.SelectMany(c => c.Kinds).ToArray());

        private PrefabEntry KindEntry(ObjectKind k)
        {
            if (_kindEntries == null) _kindEntries = new Dictionary<ObjectKind, PrefabEntry>();
            if (!_kindEntries.TryGetValue(k, out var e))
                _kindEntries[k] = e = new PrefabEntry { Name = KindName(k), Rel = KindName(k), Path = KindPathPrefix + k, Stamp = DateTime.MinValue };
            return e;
        }

        /// <summary>One piece of the kind with its default settings, for its picture.</summary>
        private static LevelData KindPictureData(PrefabEntry entry)
        {
            var kind = (ObjectKind)Enum.Parse(typeof(ObjectKind), entry.Path.Substring(KindPathPrefix.Length));
            var d = LevelObjectData.CreateDefault(kind);
            d.rotation = Vector3.zero; // face the camera the same way for every tile
            if (kind == ObjectKind.Launcher || kind == ObjectKind.WallLauncher) d.rotation = new Vector3(-30f, 0f, 0f);
            if (kind == ObjectKind.CogLauncher) d.rotation = new Vector3(0f, 0f, 90f);
            if (kind == ObjectKind.Ramp) d.points = DefaultRampPoints(); // a short curved run, so the tile shows a ramp
            return new LevelData { name = entry.Name, objects = new List<LevelObjectData> { d } };
        }

        /// <summary>Picks an object to place; from the panel, says how to go and place it.</summary>
        private void PickKind(ObjectKind k)
        {
            if (_cursorMode) StartMousePlacing(k);
            else SetKind(k);
        }

        private void DrawPlaceTab()
        {
            foreach (var (name, kinds) in HotbarCategories)
            {
                Theme.Section(name);
                var tiles = kinds.Select(k => new Tile
                {
                    Picture = PrefabThumb(KindEntry(k)),
                    Placeholder = KindName(k),
                    Label = KindName(k),
                    Badge = HotbarKeyName(k),
                    Tooltip = $"{KindName(k)}  ({HotbarKeyName(k)})",
                    Ring = IsCurrentKind(k),
                    Click = () => Later(() => PickKind(k)),
                }).ToList();
                TileGrid(tiles, 84f);
            }

            Theme.Section("Top bar");
            BeginCard();
            var pinned = PinnedKinds;
            FlowRow(PlaceOrder.Select(k => new FlowItem(KindName(k), pinned.Contains(k) ? Theme.AccentButton : Theme.GhostButton,
                () => Later(() => TogglePinned(k)))).ToList());
            GUILayout.Label("The lit ones show in the top bar. Click one to pin or unpin it. Every object is here and on its number key either way.", Theme.Hint);
            EndCard();

            Theme.Section("The game's art");
            BeginCard();
            GUILayout.Label("The game's own ramps and props are in the Prefabs tab.", Theme.Hint);
            if (GUILayout.Button("Open the Prefabs tab")) Later(() => SetPanelTab(PanelTab.Prefabs));
            EndCard();
        }
    }
}
