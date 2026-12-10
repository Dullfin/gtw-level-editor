using System.Linq;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// When a level loads that uses game art this PC hasn't copied yet (props, game ramps, copied surfaces, the game's
    /// models), offers to copy it: in the panel while editing, and on screen while playing (with buttons in the Esc
    /// menu). Once the copy is done, the affected pieces are rebuilt so the boxes become the real thing.
    /// </summary>
    public partial class LevelEditorController
    {
        private bool _artPromptArt, _artPromptRamps, _artPromptWaiting;
        private bool ArtPromptShowing => (_artPromptArt || _artPromptRamps) && !_artPromptWaiting;

        /// <summary>Called after a level is loaded: what of the game's art it needs and this PC doesn't have.</summary>
        private void CheckLevelArt()
        {
            _artPromptArt = _artPromptRamps = _artPromptWaiting = false;
            bool hasArt = GameArt.HasCopy, hasRamps = GameArt.Ramps.Count > 0;
            foreach (var o in _objects)
            {
                var d = o.Data;
                if (!hasArt && d.Kind == ObjectKind.Prop && GameArt.FindProp(d.prop) == null) _artPromptArt = true;
                if (!hasArt && !string.IsNullOrEmpty(d.texture) && SurfaceTextures.Get(d.texture) == null) _artPromptArt = true;
                if (!hasRamps && d.Kind == ObjectKind.GameRamp && GameArt.FindRamp(d.prop) == null) _artPromptRamps = true;
                if (!hasRamps && d.gameModel && IsModelKind(d.Kind) && !o.HasGameModel) _artPromptRamps = true;
            }
        }

        private string ArtPromptText =>
            "This level uses the game's " + (_artPromptArt && _artPromptRamps ? "props, surfaces and ramps" : _artPromptArt ? "props and surfaces" : "ramps and models")
            + ", which this PC hasn't copied yet, so " + (_artPromptArt || ArtPromptHasGameRamps ? "some pieces show as plain boxes." : "some pieces show the editor's shapes.");

        private bool ArtPromptHasGameRamps => _objects.Any(o => o.Data.Kind == ObjectKind.GameRamp);

        private void StartArtPromptCopy()
        {
            _artPromptWaiting = true;
            if (_artPromptRamps) StartRampKitRead();
            if (_artPromptArt) StartGameArtCopy();
        }

        /// <summary>Called every frame: once the copies the prompt started are done, rebuilds the pieces that needed them.</summary>
        private void UpdateArtPrompt()
        {
            if (!_artPromptWaiting || _artBuilding || RampJobRunning || _rampJob != null) return;
            _artPromptWaiting = false;
            bool rebuilt = false;
            if (_artPromptArt) SurfaceTextures.Rescan();
            for (int i = 0; i < _objects.Count; i++)
            {
                var o = _objects[i];
                var d = o.Data;
                bool redo = (d.Kind == ObjectKind.Prop || d.Kind == ObjectKind.GameRamp || !string.IsNullOrEmpty(d.texture));
                if (redo)
                {
                    var fresh = LevelObject.Create(d, _root);
                    fresh.SetEditorVisible(IsEditing);
                    if (_selected == o) _selected = fresh;
                    int g = _group.IndexOf(o);
                    if (g >= 0) _group[g] = fresh;
                    _objects[i] = fresh;
                    Destroy(o.gameObject);
                    rebuilt = true;
                }
                else if (d.gameModel) o.ReapplyGameModel();
            }
            _artPromptArt = _artPromptRamps = false;
            Toast(rebuilt ? "The game's art is copied: the level now shows it" : "The game's art is copied", 4f);
        }

        /// <summary>In the editor panel, above the tab's own content.</summary>
        private void DrawArtPromptPanel()
        {
            if (!(_artPromptArt || _artPromptRamps)) return;
            BeginCard();
            if (_artPromptWaiting)
                GUILayout.Label(ArtPromptStatus, Theme.Hint);
            else
            {
                GUILayout.Label(ArtPromptText + " Copy it from your game now? It takes a minute or two.", Theme.Hint);
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Copy the game's art", Theme.AccentButton)) Later(StartArtPromptCopy);
                if (GUILayout.Button("Not now", Theme.GhostButton)) Later(() => _artPromptArt = _artPromptRamps = false);
                GUILayout.EndHorizontal();
            }
            EndCard();
        }

        private string ArtPromptStatus =>
            "Copying the game's art… " + (_artBuilding ? _artStatus : RampJobRunning ? _rampStatus : "");

        /// <summary>While playing: a note at the top of the screen, with buttons while the game's Esc menu is open.</summary>
        private void DrawArtPromptPlay()
        {
            if (!(_artPromptArt || _artPromptRamps)) return;
            bool paused = Time.timeScale <= 0f;
            float w = Mathf.Min(560f, VW - 40f);
            string text = _artPromptWaiting ? ArtPromptStatus
                : ArtPromptText + (paused ? "" : " Press Esc to copy it.");
            var style = Theme.Hint;
            float textH = style.CalcHeight(new GUIContent(text), w - 32f);
            float h = textH + 24f + (paused && !_artPromptWaiting ? 44f : 0f);
            var r = new Rect((VW - w) / 2f, 90f, w, h);
            GUI.Box(r, GUIContent.none, Theme.Pill);
            GUI.Label(new Rect(r.x + 16f, r.y + 12f, w - 32f, textH), text, style);
            if (paused && !_artPromptWaiting)
            {
                float by = r.y + 12f + textH + 6f;
                if (GUI.Button(new Rect(r.x + 16f, by, 200f, 32f), "Copy the game's art", Theme.AccentButton)) StartArtPromptCopy();
                if (GUI.Button(new Rect(r.x + 224f, by, 110f, 32f), "Not now", Theme.GhostButton)) _artPromptArt = _artPromptRamps = false;
            }
        }
    }
}
