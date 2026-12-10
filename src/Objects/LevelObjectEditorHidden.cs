using System.Collections.Generic;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Hiding a piece while editing (the eye in the Pieces tab). Its renderers are switched off with
    /// forceRenderingOff, which leaves its colliders, bounds and play-mode behaviour alone; play mode shows it again.
    /// </summary>
    public partial class LevelObject
    {
        /// <summary>The renderers this switched off (not ones that were already off, such as shapes a game model replaces).</summary>
        private readonly List<Renderer> _editorHiddenRenderers = new List<Renderer>();
        private bool _editorHideOn;
        /// <summary>The last value given to <see cref="SetEditorVisible"/>: true while the editor is open.</summary>
        private bool _inEditor;

        /// <summary>Whether the piece should be hidden right now: hidden in its data, the editor open, and not a ghost.</summary>
        private bool WantEditorHidden => _inEditor && !_isGhost && Data != null && Data.editorHidden;

        /// <summary>
        /// Hides or shows the piece to match its data. Safe to call often: hiding again also catches
        /// renderers made since (a game model put on, a sign's text rebuilt).
        /// </summary>
        public void ApplyEditorHidden()
        {
            if (WantEditorHidden)
            {
                foreach (var r in GetComponentsInChildren<Renderer>(true))
                {
                    if (r.forceRenderingOff) continue;
                    r.forceRenderingOff = true;
                    _editorHiddenRenderers.Add(r);
                }
                _editorHideOn = true;
                return;
            }
            if (!_editorHideOn) return;
            foreach (var r in _editorHiddenRenderers)
            {
                // Shapes a game model stands in for stay off.
                if (r != null && !(_gameModel != null && _modelHidden.Contains(r))) r.forceRenderingOff = false;
            }
            _editorHiddenRenderers.Clear();
            _editorHideOn = false;
        }

        /// <summary>Called at the end of every Refresh: only does work for a piece that is (or was) hidden.</summary>
        private void RefreshEditorHidden()
        {
            if (_editorHideOn || WantEditorHidden) ApplyEditorHidden();
        }
    }
}
