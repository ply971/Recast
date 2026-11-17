using System;
using System.Collections.Generic;
using System.Globalization;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Gameplay.Builder
{
    // ---- Save schema (S4-T02). Plain serializable data: no live references and no AR anchor handles. ----

    /// <summary>
    /// One saved Builder scene. Positions are in the AR session's coordinates (relative to where AR started), so
    /// they only line up with the room again when the session starts from about the same place. Version history:
    /// 0 = files without a version (development builds), 1 = first release format.
    /// </summary>
    [Serializable]
    public sealed class BuilderSaveFile
    {
        public const int CurrentSchema = 1;

        /// <summary>Starts at 0 so a file without the field reads as the oldest format, not the newest.</summary>
        public int schemaVersion;

        public string name = string.Empty;
        public string savedAtUtc = string.Empty;
        public string appVersion = string.Empty;
        public SavedEnvironment environment = new SavedEnvironment();
        public SavedModeSettings settings = new SavedModeSettings();
        public List<SavedProp> props = new List<SavedProp>();
    }

    /// <summary>What the desk looked like when the scene was saved, to tell whether the room still matches.</summary>
    [Serializable]
    public sealed class SavedEnvironment
    {
        public bool hasDesk;
        public Vector3 deskCenter;
        public Vector2 deskSize;
    }

    /// <summary>The Builder's own view switches. App-wide settings (AI Vision, status) live in the settings file.</summary>
    [Serializable]
    public sealed class SavedModeSettings
    {
        public bool proxiesVisible;
        public bool axesVisible;
    }

    [Serializable]
    public sealed class SavedProp
    {
        /// <summary>Palette entry id, for example "tower".</summary>
        public string id = string.Empty;

        public Vector3 position;
        public float yaw;
        public float scale = 1f;
        public SavedBinding binding = new SavedBinding();
    }

    /// <summary>
    /// A binding as a description, never a live reference: which kind of real object the prop rode on, where that
    /// object was, and where the prop sat relative to it.
    /// </summary>
    [Serializable]
    public sealed class SavedBinding
    {
        public bool bound;
        public string label = string.Empty;

        /// <summary>The object's game roles (entity tags), comma separated. Informational.</summary>
        public string role = string.Empty;

        public Vector3 objectPosition;
        public float objectYaw;
        public Vector3 localPosition;
        public float localYaw;
    }

    // ---- Reading and writing ----

    public enum SaveLoadStatus
    {
        Ok,
        Empty,
        Corrupt,
        NewerVersion,
        ReadFailed,
    }

    public struct SaveLoadResult
    {
        public SaveLoadStatus Status;
        public BuilderSaveFile File;

        /// <summary>The file was in an older format and was brought up to date in memory.</summary>
        public bool Migrated;

        /// <summary>Props dropped because their data was unusable (unknown fields, NaN, over the limit).</summary>
        public int Dropped;

        /// <summary>A sentence for the player when the status is not Ok.</summary>
        public string Message;

        public bool Ok => Status == SaveLoadStatus.Ok;
    }

    /// <summary>Turns save files into JSON and back. Never throws on bad input; it reports what was wrong.</summary>
    public static class BuilderSaveCodec
    {
        public const int MaxNameLength = 24;

        public static string ToJson(BuilderSaveFile file) => JsonUtility.ToJson(file, true);

        public static SaveLoadResult FromJson(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return Fail(SaveLoadStatus.Empty, "This slot is empty.");

            BuilderSaveFile file;
            try
            {
                file = JsonUtility.FromJson<BuilderSaveFile>(text);
            }
            catch (Exception)
            {
                // JsonUtility reports bad JSON with ArgumentException; anything else from the parser is treated the same.
                file = null;
            }

            if (file == null) return Fail(SaveLoadStatus.Corrupt, "This save is damaged and cannot be loaded. You can delete it or save over it.");
            if (file.schemaVersion > BuilderSaveFile.CurrentSchema)
                return Fail(SaveLoadStatus.NewerVersion, "This save was made by a newer version of the app. Update the app to load it.");

            var migrated = Migrate(file);
            var dropped = Sanitize(file);
            return new SaveLoadResult { Status = SaveLoadStatus.Ok, File = file, Migrated = migrated, Dropped = dropped };
        }

        /// <summary>Brings an older file up to the current schema. Returns true when anything changed.</summary>
        static bool Migrate(BuilderSaveFile file)
        {
            if (file.schemaVersion == BuilderSaveFile.CurrentSchema) return false;

            // Version 0 (development builds) had no per-prop scale; a missing scale reads as 0.
            if (file.props != null)
                foreach (var p in file.props)
                    if (p != null && p.scale <= 0f) p.scale = 1f;
            file.schemaVersion = BuilderSaveFile.CurrentSchema;
            return true;
        }

        /// <summary>Fills missing parts and drops props that cannot be placed. Returns how many were dropped.</summary>
        static int Sanitize(BuilderSaveFile file)
        {
            file.name = CleanName(file.name);
            file.savedAtUtc ??= string.Empty;
            file.appVersion ??= string.Empty;
            file.environment ??= new SavedEnvironment();
            file.settings ??= new SavedModeSettings();
            file.props ??= new List<SavedProp>();

            var dropped = 0;
            for (var i = file.props.Count - 1; i >= 0; i--)
            {
                var p = file.props[i];
                if (p == null || string.IsNullOrEmpty(p.id) || !Finite(p.position) || !Finite(p.yaw) || !Finite(p.scale) || p.scale <= 0f)
                {
                    file.props.RemoveAt(i);
                    dropped++;
                    continue;
                }

                p.binding ??= new SavedBinding();
                p.binding.label ??= string.Empty;
                p.binding.role ??= string.Empty;
                if (p.binding.bound && (string.IsNullOrEmpty(p.binding.label) || !Finite(p.binding.localPosition) || !Finite(p.binding.objectPosition)))
                    p.binding.bound = false;
            }

            if (file.props.Count > BuilderController.MaxProps)
            {
                dropped += file.props.Count - BuilderController.MaxProps;
                file.props.RemoveRange(BuilderController.MaxProps, file.props.Count - BuilderController.MaxProps);
            }

            return dropped;
        }

        public static string CleanName(string name)
        {
            name = (name ?? string.Empty).Trim().Replace('\n', ' ').Replace('\r', ' ');
            return name.Length > MaxNameLength ? name.Substring(0, MaxNameLength) : name;
        }

        static SaveLoadResult Fail(SaveLoadStatus status, string message) => new SaveLoadResult { Status = status, Message = message };

        static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
        static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);
    }

    /// <summary>What a load did, for the hint line and for tests.</summary>
    public struct BuilderRestoreReport
    {
        public int Placed;
        public int Reattached;

        /// <summary>Props that rode on a real object that is not tracked now. They loaded unbound.</summary>
        public int Unbound;

        /// <summary>Props that could not be loaded: unknown palette entries, unusable data or a full scene.</summary>
        public int Skipped;

        /// <summary>The desk does not match the save (or no desk is known), so positions may be off.</summary>
        public bool RescanAdvised;

        public string Describe()
        {
            var text = Placed == 1 ? "Loaded 1 prop." : $"Loaded {Placed} props.";
            if (Reattached > 0) text += Reattached == 1 ? " 1 rides on its real object again." : $" {Reattached} ride on their real objects again.";
            if (Unbound > 0) text += Unbound == 1 ? " 1 could not find its real object and is unbound." : $" {Unbound} could not find their real objects and are unbound.";
            if (Skipped > 0) text += Skipped == 1 ? " 1 could not be loaded." : $" {Skipped} could not be loaded.";
            if (RescanAdvised) text += $" Re-scan may be required: the {PlaySpace.Surface} does not match this save, so props may be out of place.";
            return text;
        }
    }

    /// <summary>What the slot list shows for one slot.</summary>
    public struct SaveSlotSummary
    {
        public int Slot;
        public bool IsEmpty;
        public bool CanLoad;
        public string Name;
        public string SavedAt;
        public int PropCount;

        /// <summary>Why the slot cannot be loaded, or null.</summary>
        public string Problem;

        public string Title => string.IsNullOrEmpty(Name) ? "Slot " + Slot : Name;
    }

    /// <summary>The Builder's save slots, on top of the shared slot store in Core.</summary>
    public sealed class BuilderSaveSlots
    {
        public const int SlotCount = 4;

        readonly SlotStore _store;

        public BuilderSaveSlots(string directory)
        {
            _store = new SlotStore(directory, SlotCount, "builder");
        }

        public static string DefaultDirectory => System.IO.Path.Combine(Application.persistentDataPath, "builder");

        public SlotStore Store => _store;

        public SaveLoadResult Load(int slot)
        {
            if (!_store.IsValid(slot)) return new SaveLoadResult { Status = SaveLoadStatus.ReadFailed, Message = $"There is no slot {slot}." };
            string text;
            try
            {
                text = _store.Read(slot);
            }
            catch (Exception e)
            {
                return new SaveLoadResult { Status = SaveLoadStatus.ReadFailed, Message = "The save could not be read: " + e.Message };
            }

            return BuilderSaveCodec.FromJson(text);
        }

        /// <summary>Writes the file to the slot. Returns null on success, else a sentence for the player.</summary>
        public string Save(int slot, BuilderSaveFile file)
        {
            if (!_store.IsValid(slot)) return $"There is no slot {slot}.";
            file.schemaVersion = BuilderSaveFile.CurrentSchema;
            file.name = BuilderSaveCodec.CleanName(file.name);
            file.savedAtUtc = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture);
            file.appVersion = Application.version;
            try
            {
                _store.Write(slot, BuilderSaveCodec.ToJson(file));
                return null;
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.Game, $"builder save to slot {slot} failed: {e.Message}");
                return "Saving failed: " + e.Message;
            }
        }

        /// <summary>Renames a saved scene. Returns null on success, else a sentence for the player.</summary>
        public string Rename(int slot, string name)
        {
            var result = Load(slot);
            if (!result.Ok) return result.Message ?? "This slot cannot be renamed.";
            result.File.name = BuilderSaveCodec.CleanName(name);
            try
            {
                _store.Write(slot, BuilderSaveCodec.ToJson(result.File));
                return null;
            }
            catch (Exception e)
            {
                return "Renaming failed: " + e.Message;
            }
        }

        public bool Delete(int slot)
        {
            try
            {
                return _store.Delete(slot);
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.Game, $"builder delete of slot {slot} failed: {e.Message}");
                return false;
            }
        }

        public SaveSlotSummary Describe(int slot)
        {
            var summary = new SaveSlotSummary { Slot = slot };
            var result = Load(slot);
            switch (result.Status)
            {
                case SaveLoadStatus.Empty:
                    summary.IsEmpty = true;
                    break;
                case SaveLoadStatus.Ok:
                    summary.CanLoad = true;
                    summary.Name = result.File.name;
                    summary.PropCount = result.File.props.Count;
                    summary.SavedAt = FormatTime(result.File.savedAtUtc);
                    break;
                default:
                    summary.Problem = result.Message;
                    break;
            }

            return summary;
        }

        static string FormatTime(string utc)
        {
            if (!DateTime.TryParse(utc, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var time)) return string.Empty;
            return time.ToLocalTime().ToString("d MMM HH:mm", CultureInfo.InvariantCulture);
        }
    }
}
