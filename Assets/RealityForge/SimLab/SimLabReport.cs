using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RealityForge.Core;
using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Writes a run's scores to Docs/QA/SIMLAB as Markdown for people and JSON for tools. Every report states that it is
    /// a simulation result, so it is never mistaken for device evidence.
    /// </summary>
    public static class SimLabReport
    {
        public const string Folder = "Docs/QA/SIMLAB";

        /// <summary>Writes the report and returns the Markdown path.</summary>
        public static string Write(string scenario, GroundTruthScorer scorer, IList<string> checks) => Write(scenario, scorer, checks, null);

        /// <summary>Writes the report and returns the Markdown path. Conditions name the emulation profile and tracking model.</summary>
        public static string Write(string scenario, GroundTruthScorer scorer, IList<string> checks, string conditions)
        {
            var root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            var folder = Path.Combine(root, Folder);
            Directory.CreateDirectory(folder);
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            var name = stamp + "-" + scenario;
            var build = CommitHash(root);

            File.WriteAllText(Path.Combine(folder, name + ".md"), Markdown(scenario, build, conditions, scorer, checks));
            File.WriteAllText(Path.Combine(folder, name + ".json"), Json(scenario, build, conditions, stamp, scorer, checks));
            return Path.Combine(Folder, name + ".md");
        }

        static string Markdown(string scenario, string build, string conditions, GroundTruthScorer s, IList<string> checks)
        {
            var sb = new StringBuilder();
            sb.Append("# SimLab ").Append(scenario).Append('\n').Append('\n');
            sb.Append("**Simulation result, not device evidence.** XR Simulation in the editor, virtual test room (S3-T08). ");
            sb.Append("It cannot show ARCore tracking on a real camera, real optics and noise, A73 speed and thermals, or Android lifecycle.\n\n");
            sb.Append("Build `").Append(build).Append("`, ").Append(s.Samples).Append(" samples over ").Append(s.Duration.ToString("0.0", CultureInfo.InvariantCulture)).Append(" s.\n\n");
            if (!string.IsNullOrEmpty(conditions)) sb.Append("Conditions: ").Append(conditions).Append("\n\n");

            sb.Append("## Checks\n\n");
            foreach (var c in checks) sb.Append("- ").Append(c).Append('\n');

            sb.Append("\n## Objects\n\n");
            sb.Append("| Object | Class | Tracked by app | First match (s) | Recall in view | Stable IDs | Median error (cm) | p95 error (cm) | Median proxy error (cm) | Median miss distance (cm) |\n");
            sb.Append("|---|---|---|---|---|---|---|---|---|---|\n");
            foreach (var o in s.Scores)
            {
                sb.Append("| ").Append(o.Id).Append(" | ").Append(o.CocoClass).Append(" | ").Append(o.Supported ? "yes" : "no (distractor)");
                sb.Append(" | ").Append(o.FirstMatched >= 0 ? o.FirstMatched.ToString("0.0", CultureInfo.InvariantCulture) : "never");
                sb.Append(" | ").Append(o.InView > 0 ? (o.Recall * 100f).ToString("0", CultureInfo.InvariantCulture) + "%" : "not in view");
                sb.Append(" | ").Append(o.StableIds.Count == 0 ? "-" : string.Join(", ", o.StableIds));
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Median(o.Errors)));
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Percentile(o.Errors, 0.95f)));
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Median(o.ProxyErrors)));
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Median(o.MissDistances))).Append(" |\n");
            }

            sb.Append("\nUnmatched entity samples: ").Append(s.UnmatchedEntitySamples);
            if (s.UnmatchedLabels.Count > 0)
            {
                sb.Append(" (");
                var first = true;
                foreach (var kv in s.UnmatchedLabels)
                {
                    if (!first) sb.Append(", ");
                    sb.Append(kv.Key).Append(": ").Append(kv.Value);
                    first = false;
                }

                sb.Append(')');
            }

            sb.Append(". An unmatched entity is a duplicate, a wrong class or a misplaced object.\n");

            sb.Append("\n## Tracking\n\n");
            sb.Append("IDF1 ").Append(s.Idf1().ToString("0.00", CultureInfo.InvariantCulture));
            sb.Append(", ghost proxy-seconds ").Append(s.GhostProxySeconds.ToString("0.0", CultureInfo.InvariantCulture));
            sb.Append(", fusion ms median ").Append(Ms(GroundTruthScorer.Median(s.FusionMs))).Append(" p95 ").Append(Ms(GroundTruthScorer.Percentile(s.FusionMs, 0.95f)));
            sb.Append(".\n\n");
            sb.Append("| Object | Proxy availability | Flicker per min | ID switches | Time to first proxy (s) | Removal latency (s) | Centre error median (cm) | p90 (cm) |\n");
            sb.Append("|---|---|---|---|---|---|---|---|\n");
            foreach (var o in s.Scores)
            {
                if (!o.Supported || (o.FirstMatched < 0 && o.RemovedAt < 0)) continue;
                sb.Append("| ").Append(o.Id);
                sb.Append(" | ").Append(o.ProxyAvailability >= 0 ? (o.ProxyAvailability * 100f).ToString("0", CultureInfo.InvariantCulture) + "%" : "-");
                sb.Append(" | ").Append(o.FlickerPerMinute.ToString("0.0", CultureInfo.InvariantCulture));
                sb.Append(" | ").Append(o.IdSwitches);
                sb.Append(" | ").Append(o.TimeToFirstProxy >= 0 ? o.TimeToFirstProxy.ToString("0.0", CultureInfo.InvariantCulture) : "never");
                sb.Append(" | ").Append(o.RemovedAt < 0 ? "-" : o.RemovalLatency >= 0 ? o.RemovalLatency.ToString("0.0", CultureInfo.InvariantCulture) : "not removed");
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Median(o.Errors)));
                sb.Append(" | ").Append(Cm(GroundTruthScorer.Percentile(o.Errors, 0.9f))).Append(" |\n");
            }

            sb.Append("\n## Events\n\n");
            foreach (var o in s.Scores)
            {
                if (o.Events.Count == 0) continue;
                sb.Append("- **").Append(o.Id).Append("**: ").Append(string.Join("; ", o.Events)).Append('\n');
            }

            return sb.ToString();
        }

        static string Json(string scenario, string build, string conditions, string stamp, GroundTruthScorer s, IList<string> checks)
        {
            var sb = new StringBuilder();
            sb.Append("{\n  \"scenario\": \"").Append(scenario).Append("\",\n  \"build\": \"").Append(build);
            sb.Append("\",\n  \"conditions\": \"").Append((conditions ?? "").Replace("\"", "'"));
            sb.Append("\",\n  \"time\": \"").Append(stamp).Append("\",\n  \"simulation\": true,\n  \"samples\": ").Append(s.Samples);
            sb.Append(",\n  \"duration_s\": ").Append(F(s.Duration)).Append(",\n  \"idf1\": ").Append(F(s.Idf1()));
            sb.Append(",\n  \"ghost_proxy_seconds\": ").Append(F(s.GhostProxySeconds));
            sb.Append(",\n  \"fusion_ms_median\": ").Append(F(GroundTruthScorer.Median(s.FusionMs)));
            sb.Append(",\n  \"fusion_ms_p95\": ").Append(F(GroundTruthScorer.Percentile(s.FusionMs, 0.95f)));
            sb.Append(",\n  \"unmatched_entity_samples\": ").Append(s.UnmatchedEntitySamples).Append(",\n  \"checks\": [");
            for (var i = 0; i < checks.Count; i++) sb.Append(i == 0 ? "\n    \"" : ",\n    \"").Append(checks[i].Replace("\"", "'")).Append('"');
            sb.Append("\n  ],\n  \"objects\": [");
            for (var i = 0; i < s.Scores.Count; i++)
            {
                var o = s.Scores[i];
                sb.Append(i == 0 ? "\n    {" : ",\n    {");
                sb.Append("\"id\": \"").Append(o.Id).Append("\", \"class\": \"").Append(o.CocoClass).Append("\", \"supported\": ").Append(o.Supported ? "true" : "false");
                sb.Append(", \"first_match_s\": ").Append(F(o.FirstMatched)).Append(", \"in_view\": ").Append(o.InView).Append(", \"matched\": ").Append(o.Matched);
                sb.Append(", \"stable_ids\": [").Append(string.Join(", ", o.StableIds)).Append("]");
                sb.Append(", \"median_error_m\": ").Append(F(GroundTruthScorer.Median(o.Errors)));
                sb.Append(", \"p95_error_m\": ").Append(F(GroundTruthScorer.Percentile(o.Errors, 0.95f)));
                sb.Append(", \"median_proxy_error_m\": ").Append(F(GroundTruthScorer.Median(o.ProxyErrors)));
                sb.Append(", \"median_miss_distance_m\": ").Append(F(GroundTruthScorer.Median(o.MissDistances)));
                sb.Append(", \"p90_error_m\": ").Append(F(GroundTruthScorer.Percentile(o.Errors, 0.9f)));
                sb.Append(", \"proxy_availability\": ").Append(F(o.ProxyAvailability)).Append(", \"flicker_per_min\": ").Append(F(o.FlickerPerMinute));
                sb.Append(", \"id_switches\": ").Append(o.IdSwitches).Append(", \"time_to_first_proxy_s\": ").Append(F(o.TimeToFirstProxy));
                sb.Append(", \"removed_at_s\": ").Append(F(o.RemovedAt)).Append(", \"removal_latency_s\": ").Append(F(o.RemovalLatency)).Append('}');
            }

            sb.Append("\n  ]\n}\n");
            return sb.ToString();
        }

        /// <summary>The commit the editor is running, with "+dirty" for uncommitted changes. Falls back to the build data.</summary>
        static string CommitHash(string root)
        {
            try
            {
                var hash = Git(root, "rev-parse --short HEAD");
                if (string.IsNullOrEmpty(hash)) return BuildMetadata.Current.ShortHash;
                return Git(root, "status --porcelain --untracked-files=no").Length > 0 ? hash + "+dirty" : hash;
            }
            catch (Exception)
            {
                return BuildMetadata.Current.ShortHash;
            }
        }

        static string Git(string root, string args)
        {
            var info = new System.Diagnostics.ProcessStartInfo("git", args)
            {
                WorkingDirectory = root,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            using (var p = System.Diagnostics.Process.Start(info))
            {
                var output = p.StandardOutput.ReadToEnd().Trim();
                p.WaitForExit(5000);
                return output;
            }
        }

        static string Ms(float ms) => ms < 0f ? "-" : ms.ToString("0.00", CultureInfo.InvariantCulture);

        static string Cm(float meters) => meters < 0f ? "-" : (meters * 100f).ToString("0.0", CultureInfo.InvariantCulture);

        static string F(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);
    }
}
