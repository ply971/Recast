using System;
using System.IO;

namespace RealityForge.Core
{
    /// <summary>
    /// Writes text files so a crash never leaves a half-written file: the text goes to a temporary file first, which
    /// then replaces the real one. A temporary file left by an interrupted write is ignored by reads and overwritten
    /// by the next write.
    /// </summary>
    public static class AtomicFile
    {
        public const string TempSuffix = ".tmp";

        public static void Write(string path, string text)
        {
            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = path + TempSuffix;
            File.WriteAllText(temp, text);
            if (File.Exists(path)) File.Replace(temp, path, null);
            else File.Move(temp, path);
        }

        /// <summary>The file's text, or null when there is no file.</summary>
        public static string Read(string path) => File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>
    /// A fixed number of numbered save slots, one JSON file each, in one folder of the app's private storage. It knows
    /// nothing about what is saved; a mode owns its format. Slots are numbered from 1.
    /// </summary>
    public sealed class SlotStore
    {
        readonly string _directory;
        readonly string _prefix;

        public SlotStore(string directory, int slotCount, string prefix = "slot")
        {
            if (slotCount < 1) throw new ArgumentOutOfRangeException(nameof(slotCount));
            _directory = directory;
            _prefix = prefix;
            SlotCount = slotCount;
        }

        public int SlotCount { get; }
        public string Directory => _directory;

        public bool IsValid(int slot) => slot >= 1 && slot <= SlotCount;

        public string PathOf(int slot)
        {
            if (!IsValid(slot)) throw new ArgumentOutOfRangeException(nameof(slot), $"Slots are 1 to {SlotCount}.");
            return Path.Combine(_directory, $"{_prefix}-{slot}.json");
        }

        public bool Exists(int slot) => IsValid(slot) && File.Exists(PathOf(slot));

        /// <summary>The slot's text, or null when it is empty or the slot number is out of range.</summary>
        public string Read(int slot) => IsValid(slot) ? AtomicFile.Read(PathOf(slot)) : null;

        public void Write(int slot, string text) => AtomicFile.Write(PathOf(slot), text);

        /// <summary>Empties the slot. Returns false when it was already empty.</summary>
        public bool Delete(int slot)
        {
            if (!Exists(slot)) return false;
            File.Delete(PathOf(slot));
            var temp = PathOf(slot) + AtomicFile.TempSuffix;
            if (File.Exists(temp)) File.Delete(temp);
            return true;
        }
    }
}
