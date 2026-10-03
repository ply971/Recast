using System;
using System.Collections.Generic;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Compares what the app believes with where the room's objects really are. Call Sample once per frame. An entity
    /// matches an object when it is active, has the object's class and is the nearest such entity within MatchRadius.
    /// An object counts as having a proxy when a proxy of its class sits within MatchRadius of its true centre.
    /// Deactivating an object's GameObject removes it from the room; the scorer notices and measures removal latency.
    /// </summary>
    public sealed class GroundTruthScorer
    {
        /// <summary>Farther than this from the true centre, an entity is a different object, not a poor estimate.</summary>
        public const float MatchRadius = 0.3f;

        /// <summary>A proxy farther than this from every existing object's bounds is a ghost.</summary>
        public const float GhostDistance = 0.10f;

        /// <summary>A removed object is gone once no proxy of its class is this close to where it stood.</summary>
        public const float RemovalRadius = 0.15f;

        readonly SimLabRoom _room;
        readonly IRealityWorld _world;
        readonly IProxyProvider _proxies;
        readonly PerformanceCounters _counters;
        readonly Camera _camera;
        readonly List<RealWorldObjectEntity> _active = new List<RealWorldObjectEntity>(64);
        readonly List<ProxyInfo> _proxyList = new List<ProxyInfo>(32);
        readonly HashSet<int> _claimed = new HashSet<int>();
        readonly List<ObjectScore> _scores = new List<ObjectScore>(16);
        readonly List<SimLabObject> _objects = new List<SimLabObject>(16);
        readonly List<Vector3> _lastTruth = new List<Vector3>(16);
        readonly Dictionary<string, ObjectScore> _byId = new Dictionary<string, ObjectScore>();
        readonly Dictionary<long, int> _pairs = new Dictionary<long, int>();
        readonly int _fusionHandle = -1;
        int _fusionSeen;
        double _lastTime = -1;

        // IDF1 bookkeeping: object-in-view samples and active entity samples.
        int _truthSamples;
        int _entitySamples;

        /// <param name="isSupported">Whether the app tracks a COCO label at all.</param>
        public GroundTruthScorer(SimLabRoom room, IRealityWorld world, IProxyProvider proxies, PerformanceCounters counters, Camera appCamera,
            Func<string, bool> isSupported)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _proxies = proxies;
            _counters = counters;
            _camera = appCamera;
            if (_counters != null) _fusionHandle = _counters.Register("fusion_ms");
            foreach (var o in room.Objects)
            {
                if (!o.IsDetectable) continue;
                var score = new ObjectScore(o.Id, o.CocoClass, isSupported == null || isSupported(o.CocoClass));
                _scores.Add(score);
                _objects.Add(o);
                _lastTruth.Add(Vector3.zero);
                _byId[o.Id] = score;
            }
        }

        public IReadOnlyList<ObjectScore> Scores => _scores;

        public int Samples { get; private set; }

        /// <summary>Seconds the scorer ran.</summary>
        public double Duration { get; private set; }

        /// <summary>Sum over samples of active entities that matched no object, for example a laptop's keyboard.</summary>
        public int UnmatchedEntitySamples { get; private set; }

        /// <summary>Labels of entities that matched no object, with how many samples each was seen in.</summary>
        public readonly Dictionary<string, int> UnmatchedLabels = new Dictionary<string, int>();

        /// <summary>Proxy-seconds with no existing object within GhostDistance of the proxy.</summary>
        public double GhostProxySeconds { get; private set; }

        /// <summary>fusion_ms samples recorded by perception while the scorer ran.</summary>
        public readonly List<float> FusionMs = new List<float>(1024);

        public ObjectScore Get(string id) => _byId.TryGetValue(id, out var s) ? s : null;

        public void Sample(double time)
        {
            var dt = _lastTime >= 0 ? Math.Max(0, time - _lastTime) : 0;
            _lastTime = time;
            Duration = time;
            Samples++;
            _world.GetObjects(_active, ObjectQuery.Active);
            if (_proxies != null) _proxies.GetAll(_proxyList);
            else _proxyList.Clear();
            _claimed.Clear();
            _entitySamples += _active.Count;

            for (var i = 0; i < _scores.Count; i++)
            {
                var score = _scores[i];
                var obj = _objects[i];
                if (obj == null || !obj.gameObject.activeInHierarchy)
                {
                    TrackRemoval(score, _lastTruth[i], time);
                    continue;
                }

                if (!_room.TryRoomToApp(obj.Center, out var truth)) continue;
                _lastTruth[i] = truth;
                var inView = InView(truth);
                if (inView)
                {
                    score.InView++;
                    _truthSamples++;
                    if (score.FirstInView < 0) score.FirstInView = time;
                }

                var best = Nearest(score.CocoClass, truth, out var distance);
                if (best == null)
                {
                    score.CurrentError = -1f;
                    var miss = NearestAnyDistance(score.CocoClass, truth);
                    if (miss >= 0f) score.MissDistances.Add(miss);
                }
                else
                {
                    _claimed.Add(best.StableId);
                    if (inView)
                    {
                        score.Matched++;
                        var key = ((long)i << 32) | (uint)best.StableId;
                        _pairs[key] = _pairs.TryGetValue(key, out var n) ? n + 1 : 1;
                    }

                    if (score.FirstMatched < 0) score.FirstMatched = time;
                    if (score.CurrentStableId > 0 && score.CurrentStableId != best.StableId)
                    {
                        score.IdChanges++;
                        Note(score, time, "ID " + score.CurrentStableId + " -> " + best.StableId);
                    }
                    score.Errors.Add(distance);
                    score.MinExistence = Mathf.Min(score.MinExistence, best.Existence);
                    score.CurrentError = distance;
                    score.CurrentStableId = best.StableId;
                    if (!score.StableIds.Contains(best.StableId)) score.StableIds.Add(best.StableId);
                    if (_proxies != null && _proxies.TryGet(best.StableId, out var proxy))
                        score.ProxyErrors.Add(Vector3.Distance(proxy.Position, truth));
                }

                // Proxy availability counts from the first time the app saw the object.
                if (score.FirstMatched < 0) continue;
                var hasProxy = ProxyNear(score.CocoClass, truth, MatchRadius);
                score.EligibleSeconds += dt;
                if (hasProxy) score.ProxySeconds += dt;
                if (hasProxy && score.FirstProxy < 0) score.FirstProxy = time;
                // Flicker is churn after the proxy first appeared; the first appearance is not a transition.
                if (score.FirstProxy >= 0 && score.FirstProxy < time && hasProxy != score.HadProxy)
                {
                    score.ProxyTransitions++;
                    Note(score, time, (hasProxy ? "proxy on" : "proxy off") + Describe(best));
                }
                score.HadProxy = hasProxy;
            }

            for (var i = 0; i < _active.Count; i++)
            {
                var e = _active[i];
                if (_claimed.Contains(e.StableId)) continue;
                UnmatchedEntitySamples++;
                var label = e.Label ?? "?";
                UnmatchedLabels[label] = UnmatchedLabels.TryGetValue(label, out var n) ? n + 1 : 1;
            }

            for (var p = 0; p < _proxyList.Count; p++)
                if (!NearAnyObject(_proxyList[p].Position)) GhostProxySeconds += dt;

            if (_counters != null && _fusionHandle >= 0)
            {
                var count = _counters.SampleCount(_fusionHandle);
                if (count != _fusionSeen)
                {
                    _fusionSeen = count;
                    FusionMs.Add(_counters.Last(_fusionHandle));
                }
            }
        }

        /// <summary>
        /// IDF1 over the run: the share of object-in-view and entity samples explained by one fixed pairing of objects to
        /// stable IDs. 1 means every object kept one ID and no extra entities appeared.
        /// </summary>
        public float Idf1()
        {
            if (_truthSamples + _entitySamples == 0) return 0f;

            // Greedy one-to-one pairing by co-occurrence. A desk has few objects, and pairs rarely compete.
            var usedObjects = new HashSet<int>();
            var usedIds = new HashSet<int>();
            var pairs = new List<KeyValuePair<long, int>>(_pairs);
            pairs.Sort((a, b) => b.Value.CompareTo(a.Value));
            var idtp = 0;
            foreach (var kv in pairs)
            {
                var obj = (int)(kv.Key >> 32);
                var id = (int)(kv.Key & 0xffffffff);
                if (usedObjects.Contains(obj) || usedIds.Contains(id)) continue;
                usedObjects.Add(obj);
                usedIds.Add(id);
                idtp += kv.Value;
            }

            var idfn = _truthSamples - idtp;
            var idfp = _entitySamples - idtp;
            return 2f * idtp / Math.Max(1, 2 * idtp + idfp + idfn);
        }

        void TrackRemoval(ObjectScore score, Vector3 lastTruth, double time)
        {
            if (score.RemovedAt < 0)
            {
                score.RemovedAt = time;
                return;
            }

            if (score.RemovalLatency >= 0) return;
            if (!ProxyNear(score.CocoClass, lastTruth, RemovalRadius)) score.RemovalLatency = time - score.RemovedAt;
        }

        static void Note(ObjectScore score, double time, string what)
        {
            if (score.Events.Count < 60) score.Events.Add(time.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " s " + what);
        }

        static string Describe(RealWorldObjectEntity e) =>
            e == null
                ? " (no matching entity)"
                : " (#" + e.StableId + " " + e.State + ", existence " + e.Existence.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)
                  + ", sigma " + e.PositionSigma.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + ")";

        bool ProxyNear(string label, Vector3 point, float radius)
        {
            for (var p = 0; p < _proxyList.Count; p++)
            {
                var proxy = _proxyList[p];
                if (Vector3.Distance(proxy.Position, point) >= radius) continue;
                if (_world.TryGetObject(proxy.StableId, out var e) && e.Label == label) return true;
            }

            return false;
        }

        bool NearAnyObject(Vector3 appPoint)
        {
            for (var i = 0; i < _objects.Count; i++)
            {
                var obj = _objects[i];
                if (obj == null || !obj.gameObject.activeInHierarchy || !_room.TryRoomToApp(obj.Center, out var centre)) continue;
                var half = obj.Size * 0.5f;
                var d = appPoint - centre;
                var outside = new Vector3(Mathf.Max(0f, Mathf.Abs(d.x) - half.x), Mathf.Max(0f, Mathf.Abs(d.y) - half.y), Mathf.Max(0f, Mathf.Abs(d.z) - half.z));
                if (outside.magnitude <= GhostDistance) return true;
            }

            return false;
        }

        RealWorldObjectEntity Nearest(string label, Vector3 truth, out float distance)
        {
            RealWorldObjectEntity best = null;
            distance = MatchRadius;
            for (var i = 0; i < _active.Count; i++)
            {
                var e = _active[i];
                if (e.Label != label || _claimed.Contains(e.StableId)) continue;
                var d = Vector3.Distance(e.Position, truth);
                if (d >= distance) continue;
                distance = d;
                best = e;
            }

            return best;
        }

        float NearestAnyDistance(string label, Vector3 truth)
        {
            var best = -1f;
            for (var i = 0; i < _active.Count; i++)
            {
                if (_active[i].Label != label) continue;
                var d = Vector3.Distance(_active[i].Position, truth);
                if (best < 0f || d < best) best = d;
            }

            return best;
        }

        bool InView(Vector3 appPoint)
        {
            var cam = _camera != null ? _camera : Camera.main;
            if (cam == null) return true;
            var v = cam.WorldToViewportPoint(appPoint);
            return v.z > 0f && v.x >= 0f && v.x <= 1f && v.y >= 0f && v.y <= 1f;
        }

        /// <summary>Median of a list, or negative when empty. Sorts a copy.</summary>
        public static float Median(List<float> values) => Percentile(values, 0.5f);

        public static float Percentile(List<float> values, float p)
        {
            if (values.Count == 0) return -1f;
            var copy = new List<float>(values);
            copy.Sort();
            var index = Mathf.Clamp(Mathf.CeilToInt(p * copy.Count) - 1, 0, copy.Count - 1);
            return copy[index];
        }
    }
}
