using UnityEngine;

namespace RealityForge.Gameplay.Defense
{
    /// <summary>
    /// Turns a wave's timetable into spawns. Deterministic: the same wave, portal count and time steps always give the
    /// same spawns in the same order. Spawns that are due while the field is full stay due and come out as soon as
    /// there is room, in timetable order. Pure C#; a tick allocates nothing.
    /// </summary>
    public sealed class WaveScheduler
    {
        /// <summary>Most groups one wave may have.</summary>
        public const int MaxGroups = 8;

        readonly int[] _spawned = new int[MaxGroups];
        WaveDefinition _wave;
        int _groupCount;
        int _portalCount = 1;
        int _alternate;

        /// <summary>Seconds since the wave began.</summary>
        public float Elapsed { get; private set; }

        /// <summary>Enemies the wave sends in total.</summary>
        public int Total { get; private set; }

        /// <summary>Enemies sent so far.</summary>
        public int Spawned { get; private set; }

        public bool IsRunning => _wave != null;

        /// <summary>Every enemy of the wave has been sent.</summary>
        public bool IsComplete => _wave != null && Spawned >= Total;

        public WaveDefinition Wave => _wave;

        /// <summary>Starts a wave at time zero. Groups beyond <see cref="MaxGroups"/> are ignored.</summary>
        public void Begin(WaveDefinition wave, int portalCount)
        {
            Reset();
            _wave = wave;
            _portalCount = Mathf.Max(1, portalCount);
            if (wave == null) return;

            _groupCount = Mathf.Min(wave.Groups.Count, MaxGroups);
            for (var g = 0; g < _groupCount; g++)
            {
                var group = wave.Groups[g];
                if (group != null && group.Enemy != null) Total += Mathf.Max(0, group.Count);
            }
        }

        public void Reset()
        {
            _wave = null;
            _groupCount = 0;
            _alternate = 0;
            Elapsed = 0f;
            Total = 0;
            Spawned = 0;
            for (var i = 0; i < MaxGroups; i++) _spawned[i] = 0;
        }

        /// <summary>
        /// Advances the clock and writes the spawns that are due into the buffer, at most
        /// <paramref name="capacity"/> and the buffer's length. Returns how many it wrote.
        /// </summary>
        public int Tick(float dt, SpawnRequest[] buffer, int capacity)
        {
            if (_wave == null) return 0;
            if (dt > 0f) Elapsed += dt;
            var limit = Mathf.Min(capacity, buffer.Length);
            var written = 0;
            while (written < limit)
            {
                var group = NextDueGroup();
                if (group < 0) break;

                var g = _wave.Groups[group];
                buffer[written++] = new SpawnRequest { Enemy = g.Enemy, Portal = PortalFor(g.Portal), Group = group, Index = _spawned[group] };
                _spawned[group]++;
                Spawned++;
            }

            return written;
        }

        /// <summary>The group whose next spawn is due earliest, or -1 when nothing is due yet.</summary>
        int NextDueGroup()
        {
            var best = -1;
            var bestTime = float.MaxValue;
            for (var g = 0; g < _groupCount; g++)
            {
                var group = _wave.Groups[g];
                if (group == null || group.Enemy == null || _spawned[g] >= group.Count) continue;
                var time = group.SpawnTime(_spawned[g]);
                if (time > Elapsed + 1e-5f || time >= bestTime) continue;
                best = g;
                bestTime = time;
            }

            return best;
        }

        int PortalFor(SpawnGroup.PortalPick pick)
        {
            switch (pick)
            {
                case SpawnGroup.PortalPick.First:
                    return 0;
                case SpawnGroup.PortalPick.Second:
                    return Mathf.Min(1, _portalCount - 1);
                default:
                    return _alternate++ % _portalCount;
            }
        }
    }
}
