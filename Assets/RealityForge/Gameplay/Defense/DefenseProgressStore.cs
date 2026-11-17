using System;
using System.IO;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Keeps the best wave and the best score of Reality Defense in one small JSON file in the app's private storage.
    /// Writes are atomic (temporary file, then replace), so a crash never leaves half a file. A damaged file never
    /// stops the game: records start from zero and the damaged file is kept beside the new one for inspection.
    /// A file from a newer app version is never overwritten.
    /// </summary>
    public sealed class DefenseProgressStore
    {
        public const string CorruptSuffix = ".corrupt";

        /// <summary>The most waves a record may claim. Anything above is damage, not progress.</summary>
        const int MaxWave = 99;

        readonly string _path;
        DefenseProgress _current = new DefenseProgress();

        public DefenseProgressStore(string path)
        {
            _path = path ?? throw new ArgumentNullException(nameof(path));
        }

        public static string DefaultPath => Path.Combine(Application.persistentDataPath, "defense", "progress.json");

        public string FilePath => _path;

        /// <summary>The records as they are now. A copy is handed out so callers cannot change them by accident.</summary>
        public DefenseProgress Current => _current.Clone();

        public ProgressLoadStatus Status { get; private set; } = ProgressLoadStatus.NotLoaded;

        /// <summary>Reads the file. Never throws; the status says what happened.</summary>
        public ProgressLoadStatus Load()
        {
            string text;
            try
            {
                text = AtomicFile.Read(_path);
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.Game, $"defense progress could not be read: {e.Message}");
                _current = new DefenseProgress();
                return Status = ProgressLoadStatus.ReadFailed;
            }

            var status = Parse(text, out var progress);
            _current = progress;
            if (status == ProgressLoadStatus.Corrupt) KeepDamagedFile();
            if (status != ProgressLoadStatus.Ok && status != ProgressLoadStatus.Empty)
                Log.Warning(LogCategory.Game, $"defense progress file {status}; records start from zero");
            return Status = status;
        }

        /// <summary>
        /// Adds a finished session to the records and saves them. The outcome says which records it beat and whether
        /// the file was written.
        /// </summary>
        public DefenseRecordOutcome Record(in DefenseResult result)
        {
            if (Status == ProgressLoadStatus.NotLoaded) Load();

            var outcome = new DefenseRecordOutcome();
            var wave = Mathf.Clamp(result.WaveReached, 0, MaxWave);
            var score = Mathf.Max(0, result.Score);
            _current.gamesPlayed++;
            if (result.Won) _current.wins++;
            if (wave > _current.bestWave || (wave == _current.bestWave && result.Won && !_current.bestWaveWon))
            {
                outcome.NewBestWave = true;
                _current.bestWave = wave;
                _current.bestWaveWon = result.Won;
            }

            if (score > _current.bestScore)
            {
                outcome.NewBestScore = true;
                _current.bestScore = score;
            }

            outcome.Saved = Save();
            return outcome;
        }

        /// <summary>Writes the records. Refuses to overwrite a newer app's file. Returns true when the file was written.</summary>
        public bool Save()
        {
            if (Status == ProgressLoadStatus.NewerVersion) return false;
            _current.schemaVersion = DefenseProgress.CurrentSchema;
            try
            {
                AtomicFile.Write(_path, ToJson(_current));
                if (Status != ProgressLoadStatus.Ok) Status = ProgressLoadStatus.Ok;
                return true;
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.Game, $"defense progress could not be saved: {e.Message}");
                return false;
            }
        }

        public static string ToJson(DefenseProgress progress) => JsonUtility.ToJson(progress, true);

        /// <summary>Turns file text into records. Never throws: bad input gives fresh records and a status.</summary>
        public static ProgressLoadStatus Parse(string text, out DefenseProgress progress)
        {
            progress = new DefenseProgress();
            if (string.IsNullOrWhiteSpace(text)) return ProgressLoadStatus.Empty;

            DefenseProgress parsed;
            try
            {
                parsed = JsonUtility.FromJson<DefenseProgress>(text);
            }
            catch (Exception)
            {
                // JsonUtility reports bad JSON with ArgumentException; anything else from the parser is treated the same.
                parsed = null;
            }

            if (parsed == null) return ProgressLoadStatus.Corrupt;
            if (parsed.schemaVersion > DefenseProgress.CurrentSchema) return ProgressLoadStatus.NewerVersion;

            // Version 0 had the same fields; migrating is just stamping the version. Then repair impossible values.
            parsed.schemaVersion = DefenseProgress.CurrentSchema;
            parsed.bestWave = Mathf.Clamp(parsed.bestWave, 0, MaxWave);
            parsed.bestScore = Mathf.Max(0, parsed.bestScore);
            parsed.gamesPlayed = Mathf.Max(0, parsed.gamesPlayed);
            parsed.wins = Mathf.Clamp(parsed.wins, 0, parsed.gamesPlayed);
            if (parsed.bestWave == 0) parsed.bestWaveWon = false;
            progress = parsed;
            return ProgressLoadStatus.Ok;
        }

        void KeepDamagedFile()
        {
            try
            {
                File.Copy(_path, _path + CorruptSuffix, true);
            }
            catch (Exception e)
            {
                Log.Warning(LogCategory.Game, $"defense progress: the damaged file could not be kept: {e.Message}");
            }
        }
    }
}
