using System.IO;

namespace RealityForge.Core
{
    /// <summary>Where settings text lives. Swappable so tests need no file system.</summary>
    public interface ISettingsStorage
    {
        /// <summary>Returns the stored text, or null when nothing has been saved yet.</summary>
        string Read();

        void Write(string text);
    }

    /// <summary>File-backed storage with an atomic write (temp file, then replace).</summary>
    public sealed class FileSettingsStorage : ISettingsStorage
    {
        readonly string _path;

        public FileSettingsStorage(string path)
        {
            _path = path;
        }

        public string Read() => File.Exists(_path) ? File.ReadAllText(_path) : null;

        public void Write(string text)
        {
            var dir = Path.GetDirectoryName(_path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, text);
            if (File.Exists(_path)) File.Replace(temp, _path, null);
            else File.Move(temp, _path);
        }
    }
}
