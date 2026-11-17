using System;
using System.Collections.Generic;
using UnityEngine;

namespace RealityForge.Gameplay.TinyWorld
{
    /// <summary>Tiny World level rules (S7-T02). Data, so a level can change them.</summary>
    [Serializable]
    public sealed class TinyWorldRules
    {
        public int PickupCount = 3;

        /// <summary>Finishing within this many seconds earns the time star.</summary>
        public float ParSeconds = 90f;

        /// <summary>The robot collects a pickup when its centre comes this close.</summary>
        public float PickupRadius = 0.06f;

        /// <summary>How far to the side of the start-to-flag line pickups are put.</summary>
        public float PickupSideOffset = 0.15f;
    }

    public enum TinyWorldPhase
    {
        /// <summary>Waiting for the player to put down the robot and the flag.</summary>
        Setup,

        /// <summary>The robot is collecting energy and heading for the flag.</summary>
        Playing,

        /// <summary>The robot reached the flag.</summary>
        Finished,
    }

    /// <summary>
    /// The level as plain C# (S7-T02): energy pickups between the robot and the flag, a timer and stars. One star for
    /// reaching the flag, one for every pickup, one for beating par. No scene objects, so tests drive it directly.
    /// </summary>
    public sealed class TinyWorldLevel
    {
        readonly TinyWorldRules _rules;
        readonly List<Vector3> _pickups = new List<Vector3>(8);
        readonly List<bool> _collected = new List<bool>(8);

        public TinyWorldLevel(TinyWorldRules rules = null)
        {
            _rules = rules ?? new TinyWorldRules();
        }

        public TinyWorldRules Rules => _rules;
        public TinyWorldPhase Phase { get; private set; } = TinyWorldPhase.Setup;
        public float Elapsed { get; private set; }
        public int PickupTotal => _pickups.Count;
        public int Collected { get; private set; }
        public int Stars { get; private set; }
        public bool AllCollected => Collected >= _pickups.Count;

        public IReadOnlyList<Vector3> Pickups => _pickups;
        public bool IsCollected(int index) => _collected[index];

        /// <summary>Raised with the pickup index when the robot collects it.</summary>
        public event Action<int> PickupCollected;

        public event Action Finished;

        /// <summary>
        /// Starts the level: pickups go along the line from the robot to the flag, alternating sides. A pickup the
        /// predicate rejects (on an object, off the desk) moves to the other side, then onto the line, then is dropped.
        /// </summary>
        public void Begin(Vector3 robot, Vector3 flag, Func<Vector3, bool> isFree)
        {
            _pickups.Clear();
            _collected.Clear();
            Collected = 0;
            Elapsed = 0f;
            Stars = 0;

            var along = flag - robot;
            along.y = 0f;
            var side = along.sqrMagnitude > 1e-6f ? Vector3.Cross(Vector3.up, along.normalized) : Vector3.right;
            var n = Mathf.Max(0, _rules.PickupCount);
            for (var i = 0; i < n; i++)
            {
                var t = (i + 1f) / (n + 1f);
                var onLine = Vector3.Lerp(robot, flag, t);
                var sign = i % 2 == 0 ? 1f : -1f;
                var a = onLine + side * (_rules.PickupSideOffset * sign);
                var b = onLine - side * (_rules.PickupSideOffset * sign);
                if (isFree == null || isFree(a)) Add(a);
                else if (isFree(b)) Add(b);
                else if (isFree(onLine)) Add(onLine);
            }

            Phase = TinyWorldPhase.Playing;
        }

        void Add(Vector3 p)
        {
            _pickups.Add(p);
            _collected.Add(false);
        }

        /// <summary>Advances the clock and collects pickups near the robot. Returns the index collected this tick, or -1.</summary>
        public int Tick(float dt, Vector3 robot)
        {
            if (Phase != TinyWorldPhase.Playing) return -1;
            Elapsed += Mathf.Max(0f, dt);
            var r2 = _rules.PickupRadius * _rules.PickupRadius;
            for (var i = 0; i < _pickups.Count; i++)
            {
                if (_collected[i]) continue;
                var d = _pickups[i] - robot;
                d.y = 0f;
                if (d.sqrMagnitude > r2) continue;
                _collected[i] = true;
                Collected++;
                PickupCollected?.Invoke(i);
                return i;
            }

            return -1;
        }

        /// <summary>Collects a pickup directly, for example when the robot arrived at it. False when already collected.</summary>
        public bool Collect(int index)
        {
            if (Phase != TinyWorldPhase.Playing || index < 0 || index >= _pickups.Count || _collected[index]) return false;
            _collected[index] = true;
            Collected++;
            PickupCollected?.Invoke(index);
            return true;
        }

        /// <summary>Index of the pickup nearest the point within the distance, collected or not, or -1.</summary>
        public int PickupNear(Vector3 point, float distance)
        {
            var best = -1;
            var bestD = distance * distance;
            for (var i = 0; i < _pickups.Count; i++)
            {
                var d = _pickups[i] - point;
                d.y = 0f;
                if (d.sqrMagnitude > bestD) continue;
                bestD = d.sqrMagnitude;
                best = i;
            }

            return best;
        }

        /// <summary>Index of the nearest pickup not collected yet, or -1 when all are collected.</summary>
        public int NextPickup(Vector3 from)
        {
            var best = -1;
            var bestD = float.MaxValue;
            for (var i = 0; i < _pickups.Count; i++)
            {
                if (_collected[i]) continue;
                var d = (_pickups[i] - from).sqrMagnitude;
                if (d >= bestD) continue;
                bestD = d;
                best = i;
            }

            return best;
        }

        /// <summary>The robot reached the flag. Ends the level and scores it.</summary>
        public void ReachFlag()
        {
            if (Phase != TinyWorldPhase.Playing) return;
            Phase = TinyWorldPhase.Finished;
            Stars = StarsFor(Elapsed, Collected, _pickups.Count, _rules.ParSeconds);
            Finished?.Invoke();
        }

        public static int StarsFor(float seconds, int collected, int total, float par)
        {
            var stars = 1;
            if (collected >= total) stars++;
            if (seconds <= par) stars++;
            return stars;
        }

        public static string FormatTime(float seconds)
        {
            var s = Mathf.Max(0, Mathf.FloorToInt(seconds));
            return (s / 60) + ":" + (s % 60).ToString("00");
        }
    }
}
