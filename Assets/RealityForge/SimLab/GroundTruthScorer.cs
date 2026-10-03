using System;
using System.Collections.Generic;
using RealityForge.PhysicsProxies;
using RealityForge.WorldModel;
using UnityEngine;

namespace RealityForge.SimLab
{
    /// <summary>
    /// Compares what the app believes with where the room's objects really are. Call Sample once per frame. An entity
    /// matches an object when it is active, has the object's class and is the nearest such entity within MatchRadius.
    /// </summary>
    public sealed class GroundTruthScorer
    {
        /// <summary>Farther than this from the true centre, an entity is a different object, not a poor estimate.</summary>
        public const float MatchRadius = 0.3f;

        readonly SimLabRoom _room;
        readonly IRealityWorld _world;
        readonly IProxyProvider _proxies;
        readonly Camera _camera;
        readonly List<RealWorldObjectEntity> _active = new List<RealWorldObjectEntity>(64);
        readonly HashSet<int> _claimed = new HashSet<int>();
        readonly List<ObjectScore> _scores = new List<ObjectScore>(16);
        readonly Dictionary<string, ObjectScore> _byId = new Dictionary<string, ObjectScore>();

        /// <param name="isSupported">Whether the app tracks a COCO label at all.</param>
        public GroundTruthScorer(SimLabRoom room, IRealityWorld world, IProxyProvider proxies, Camera appCamera, Func<string, bool> isSupported)
        {
            _room = room ?? throw new ArgumentNullException(nameof(room));
            _world = world ?? throw new ArgumentNullException(nameof(world));
            _proxies = proxies;
            _camera = appCamera;
            foreach (var o in room.Objects)
            {
                if (!o.IsDetectable) continue;
                var score = new ObjectScore(o.Id, o.CocoClass, isSupported == null || isSupported(o.CocoClass));
                _scores.Add(score);
                _byId[o.Id] = score;
            }
        }

        public IReadOnlyList<ObjectScore> Scores => _scores;

        public int Samples { get; private set; }

        /// <summary>Sum over samples of active entities that matched no object, for example a laptop's keyboard.</summary>
        public int UnmatchedEntitySamples { get; private set; }

        /// <summary>Labels of entities that matched no object, with how many samples each was seen in.</summary>
        public readonly Dictionary<string, int> UnmatchedLabels = new Dictionary<string, int>();

        public ObjectScore Get(string id) => _byId.TryGetValue(id, out var s) ? s : null;

        public void Sample(double time)
        {
            Samples++;
            _world.GetObjects(_active, ObjectQuery.Active);
            _claimed.Clear();

            for (var i = 0; i < _scores.Count; i++)
            {
                var score = _scores[i];
                var obj = _room.Find(score.Id);
                if (obj == null || !_room.TryRoomToApp(obj.Center, out var truth)) continue;
                if (InView(truth)) score.InView++;

                var best = Nearest(score.CocoClass, truth, out var distance);
                if (best == null)
                {
                    score.CurrentError = -1f;
                    var miss = NearestAnyDistance(score.CocoClass, truth);
                    if (miss >= 0f) score.MissDistances.Add(miss);
                    continue;
                }

                _claimed.Add(best.StableId);
                if (InView(truth)) score.Matched++;
                if (score.FirstMatched < 0) score.FirstMatched = time;
                score.Errors.Add(distance);
                score.CurrentError = distance;
                score.CurrentStableId = best.StableId;
                if (!score.StableIds.Contains(best.StableId)) score.StableIds.Add(best.StableId);
                if (_proxies != null && _proxies.TryGet(best.StableId, out var proxy))
                    score.ProxyErrors.Add(Vector3.Distance(proxy.Position, truth));
            }

            for (var i = 0; i < _active.Count; i++)
            {
                var e = _active[i];
                if (_claimed.Contains(e.StableId)) continue;
                UnmatchedEntitySamples++;
                var label = e.Label ?? "?";
                UnmatchedLabels[label] = UnmatchedLabels.TryGetValue(label, out var n) ? n + 1 : 1;
            }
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
