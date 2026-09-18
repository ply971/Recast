using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace RealityForge.Core
{
    /// <summary>Writes the log ring to a text file with a header that names the build, device and time.</summary>
    public static class LogExporter
    {
        public const int KeepFiles = 10;

        public static string DeviceInfo() =>
            $"{SystemInfo.deviceModel} | {SystemInfo.operatingSystem} | {SystemInfo.graphicsDeviceName} | RAM {SystemInfo.systemMemorySize} MB | Unity {Application.unityVersion}";

        /// <summary>Builds the full export text. Pure, so it can be tested without files.</summary>
        public static string BuildText(LogRing ring, BuildMetadata build, string deviceInfo, DateTime utcNow)
        {
            var sb = new StringBuilder(8192);
            sb.Append("RealityForge AR log export\n");
            sb.Append("build: ").Append(build.ShortHash).Append("  version ").Append(build.version).Append("  built ").Append(build.buildDate).Append('\n');
            sb.Append("commit: ").Append(build.gitCommit).Append(build.dirty ? " (dirty working tree)" : string.Empty).Append('\n');
            sb.Append("device: ").Append(deviceInfo).Append('\n');
            sb.Append("exported: ").Append(utcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture)).Append('\n');
            sb.Append("entries: ").Append(ring.Count).Append(" kept, ").Append(ring.TotalAdded).Append(" total\n");
            sb.Append("----\n");
            sb.Append(ring.ToText());
            return sb.ToString();
        }

        /// <summary>Writes an export file into the directory and prunes old ones. Returns the file path.</summary>
        public static string Export(LogRing ring, string directory, BuildMetadata build, string deviceInfo)
        {
            Directory.CreateDirectory(directory);
            var now = DateTime.UtcNow;
            var name = $"rf-log-{Sanitize(build.ShortHash)}-{now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture)}.txt";
            var path = Path.Combine(directory, name);
            File.WriteAllText(path, BuildText(ring, build, deviceInfo, now), Encoding.UTF8);
            Prune(directory);
            return path;
        }

        static void Prune(string directory)
        {
            var files = new List<string>(Directory.GetFiles(directory, "rf-log-*.txt"));
            if (files.Count <= KeepFiles) return;
            foreach (var old in files.OrderBy(File.GetLastWriteTimeUtc).Take(files.Count - KeepFiles))
            {
                try
                {
                    File.Delete(old);
                }
                catch (IOException)
                {
                    // A locked old file is not worth failing the export for.
                }
            }
        }

        static string Sanitize(string s)
        {
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) sb.Append(char.IsLetterOrDigit(c) || c == '-' || c == '+' ? c : '_');
            return sb.ToString();
        }
    }
}
