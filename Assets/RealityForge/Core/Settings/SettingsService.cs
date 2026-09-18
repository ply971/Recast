using System;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// Loads, validates, changes and saves AppSettings. Never throws on bad data:
    /// a missing, corrupt or newer-version file falls back to defaults and reports a warning.
    /// </summary>
    public sealed class SettingsService
    {
        readonly ISettingsStorage _storage;
        readonly Action<string> _warn;

        public AppSettings Current { get; private set; } = new AppSettings();

        public event Action<AppSettings> Changed;

        public int SubscriberCount => Changed?.GetInvocationList().Length ?? 0;

        public SettingsService(ISettingsStorage storage, Action<string> warn = null)
        {
            _storage = storage ?? throw new ArgumentNullException(nameof(storage));
            _warn = warn;
        }

        public void Load()
        {
            string text;
            try
            {
                text = _storage.Read();
            }
            catch (Exception e)
            {
                Warn("Could not read settings, using defaults: " + e.Message);
                Current = new AppSettings();
                return;
            }

            if (string.IsNullOrWhiteSpace(text))
            {
                Current = new AppSettings();
                return;
            }

            AppSettings parsed;
            try
            {
                parsed = JsonUtility.FromJson<AppSettings>(text);
            }
            catch (ArgumentException e)
            {
                Warn("Settings file is corrupt, using defaults: " + e.Message);
                Current = new AppSettings();
                return;
            }

            if (parsed == null)
            {
                Warn("Settings file is empty or invalid, using defaults.");
                Current = new AppSettings();
                return;
            }

            if (parsed.schemaVersion > AppSettings.CurrentSchema)
            {
                Warn($"Settings were saved by a newer app version ({parsed.schemaVersion}), using defaults.");
                Current = new AppSettings();
                return;
            }

            // Older versions load with missing fields at their default values, then move to the current schema.
            parsed.Sanitize();
            Current = parsed;
        }

        /// <summary>Applies a change, validates it, persists it and notifies listeners.</summary>
        public void Update(Action<AppSettings> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            change(Current);
            Current.Sanitize();
            Save();
            Changed?.Invoke(Current);
        }

        public void ResetToDefaults()
        {
            Current = new AppSettings();
            Save();
            Changed?.Invoke(Current);
        }

        void Save()
        {
            try
            {
                _storage.Write(JsonUtility.ToJson(Current, true));
            }
            catch (Exception e)
            {
                Warn("Could not save settings: " + e.Message);
            }
        }

        void Warn(string message) => _warn?.Invoke(message);
    }
}
