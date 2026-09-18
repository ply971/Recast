using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>
    /// The structured logger every subsystem uses (CODING_STANDARDS.md section 7). Entries go into a bounded
    /// ring buffer that can be exported, and Info and above are mirrored to the Unity console.
    /// Do not call this per frame at Info or above.
    /// </summary>
    public static class Log
    {
        public const int RingCapacity = 2000;

        public static LogRing Ring { get; private set; } = new LogRing(RingCapacity);

        /// <summary>Entries below this severity stay in the ring only and skip the console.</summary>
        public static LogSeverity ConsoleMinimum { get; set; } = LogSeverity.Info;

        public static void Trace(LogCategory category, string message) => Write(category, LogSeverity.Trace, message);

        public static void Info(LogCategory category, string message) => Write(category, LogSeverity.Info, message);

        public static void Warning(LogCategory category, string message) => Write(category, LogSeverity.Warning, message);

        public static void Error(LogCategory category, string message) => Write(category, LogSeverity.Error, message);

        static void Write(LogCategory category, LogSeverity severity, string message)
        {
            Ring.Add(category, severity, message);
            if (severity < ConsoleMinimum) return;

            var line = "[" + category + "] " + message;
            switch (severity)
            {
                case LogSeverity.Warning: Debug.LogWarning(line); break;
                case LogSeverity.Error: Debug.LogError(line); break;
                default: Debug.Log(line); break;
            }
        }

        public static void ResetForTests()
        {
            Ring = new LogRing(RingCapacity);
            ConsoleMinimum = LogSeverity.Info;
        }
    }
}
