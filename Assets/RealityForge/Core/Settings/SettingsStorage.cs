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

        public string Read() => AtomicFile.Read(_path);

        public void Write(string text) => AtomicFile.Write(_path, text);
    }
}
