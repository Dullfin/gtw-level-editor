using System;
using System.IO;
using UnityEngine;

namespace GTWLevelEditor
{
    /// <summary>
    /// Keeps work from being lost: tracks unsaved changes (shown as a • after the level's name), asks before
    /// loading another level over them, autosaves them every two minutes to Levels\.autosave\, and when a
    /// level with a newer autosave is opened, offers to restore it.
    /// </summary>
    public partial class LevelEditorController
    {
        private const float AutosaveSeconds = 120f;

        private int _changes, _savedChanges, _autosavedChanges;
        private float _lastAutosave;
        private string _restoreName;            // a newer autosave of the open level, offered at the top of the panel
        private DateTime _restoreTime;
        private Action _pendingDiscard;         // waits for "Save first" / "Discard" / "Cancel"
        private string _pendingDiscardWhat;

        /// <summary>The level has changes that aren't in its file.</summary>
        private bool Unsaved => _changes != _savedChanges;

        private string AutosaveDirectory => Path.Combine(LevelsDirectory, ".autosave");
        private string AutosavePath(string name) => Path.Combine(AutosaveDirectory, Path.GetFileName(PathFor(name)));

        /// <summary>Something in the level changed (every undo step calls this, and so do panel edits).</summary>
        private void MarkChanged() => _changes++;

        /// <summary>The level now matches its file: after saving or opening it.</summary>
        private void MarkSaved()
        {
            _savedChanges = _autosavedChanges = _changes;
            _lastAutosave = Time.unscaledTime;
        }

        /// <summary>Called from Update while in a level: writes the autosave once the changes are two minutes old.</summary>
        private void UpdateAutosave()
        {
            if (!_sessionReady || !Unsaved || _changes == _autosavedChanges) return;
            if (Time.unscaledTime - _lastAutosave < AutosaveSeconds) return;
            WriteAutosave();
        }

        private void WriteAutosave()
        {
            try
            {
                _level.objects = _objects.ConvertAll(o => o.Data);
                _level.environment = CustomSession.Environment;
                SafeFile.WriteAllText(AutosavePath(_level.name), LevelJson.LevelToJson(_level), keepBackup: false);
                _autosavedChanges = _changes;
                _lastAutosave = Time.unscaledTime;
                Plugin.Log.LogInfo("Autosaved " + AutosavePath(_level.name));
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Autosave failed: " + e.Message);
                _lastAutosave = Time.unscaledTime; // try again in two minutes, not every frame
            }
        }

        private void DeleteAutosave(string name)
        {
            try { var path = AutosavePath(name); if (File.Exists(path)) File.Delete(path); }
            catch (Exception e) { Plugin.Log.LogWarning("Couldn't remove the autosave: " + e.Message); }
        }

        /// <summary>After a level opens: offers its autosave when that is newer than the saved file.</summary>
        private void CheckForAutosave()
        {
            _restoreName = null;
            var name = _level?.name;
            if (string.IsNullOrEmpty(name)) return;
            var auto = AutosavePath(name);
            if (!File.Exists(auto)) return;
            var autoTime = File.GetLastWriteTime(auto);
            var file = PathFor(name);
            if (File.Exists(file) && File.GetLastWriteTime(file) >= autoTime) { DeleteAutosave(name); return; }
            _restoreName = name;
            _restoreTime = autoTime;
            Toast($"Unsaved changes to {name} from {autoTime:HH:mm} were kept. Restore them at the top of the panel ({CursorModeKey.Value}).", 6f);
        }

        private void RestoreAutosave()
        {
            string name = _restoreName;
            _restoreName = null;
            try
            {
                var data = LevelJson.LevelFromJson(File.ReadAllText(AutosavePath(name)));
                data.name = name;
                PushUndo(); // Ctrl+Z goes back to the saved version
                ApplyLevel(data);
                Toast($"Restored the unsaved changes to {name}. Save to keep them.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogError("Couldn't restore the autosave: " + e);
                Toast("Couldn't restore the autosave");
            }
        }

        /// <summary>Runs <paramref name="go"/> now, or after asking, when it would throw away unsaved changes.</summary>
        private void UnlessUnsaved(string what, Action go)
        {
            if (!Unsaved) { go(); return; }
            _pendingDiscard = go;
            _pendingDiscardWhat = what;
            _panelTab = PanelTab.Level;
        }

        /// <summary>The restore offer and the "unsaved changes" question, at the top of the panel.</summary>
        private void DrawSaveNotices()
        {
            if (_pendingDiscard != null)
            {
                BeginCard();
                GUILayout.Label($"<b>{_level.name}</b> has unsaved changes. {_pendingDiscardWhat} replaces them.", RichLabel());
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Save, then continue", Theme.AccentButton)) Later(() => { var go = _pendingDiscard; _pendingDiscard = null; SaveLevel(); go?.Invoke(); });
                if (GUILayout.Button("Discard changes", Theme.DangerButton)) Later(() => { var go = _pendingDiscard; _pendingDiscard = null; DeleteAutosave(_level.name); go?.Invoke(); });
                if (GUILayout.Button("Cancel")) Later(() => _pendingDiscard = null);
                GUILayout.EndHorizontal();
                EndCard();
            }
            if (_restoreName != null && string.Equals(_restoreName, _level?.name, StringComparison.OrdinalIgnoreCase))
            {
                BeginCard();
                GUILayout.Label($"Unsaved changes to <b>{_restoreName}</b> from {_restoreTime:ddd HH:mm} were kept (newer than the saved file).", RichLabel());
                GUILayout.BeginHorizontal();
                if (GUILayout.Button("Restore them", Theme.AccentButton)) Later(RestoreAutosave);
                if (GUILayout.Button("Discard", Theme.DangerButton)) Later(() => { DeleteAutosave(_restoreName); _restoreName = null; });
                GUILayout.EndHorizontal();
                EndCard();
            }
        }

        /// <summary>Leaving the level (quitting to the title screen): keep unsaved work in the autosave.</summary>
        private void KeepUnsavedOnLeave()
        {
            if (!Unsaved || _objects.Count == 0) return;
            WriteAutosave();
            SetTitleNote($"Your unsaved changes to {_level.name} were kept. Open it again to restore them.");
        }
    }
}
