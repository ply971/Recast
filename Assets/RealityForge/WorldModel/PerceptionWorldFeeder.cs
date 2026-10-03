using System.Collections.Generic;
using RealityForge.Core;

namespace RealityForge.WorldModel
{
    /// <summary>
    /// Turns tracker results into world entities (S3-T03). It listens to track events for occlusion and loss, and each
    /// Feed call applies every confirmed, currently seen track's newest 3D observation once. It knows the tracker and
    /// the observation store only through Core contracts, so tests can drive it with fakes and no camera.
    /// </summary>
    public sealed class PerceptionWorldFeeder
    {
        readonly ObjectRegistry _world;
        readonly Dictionary<int, double> _lastFed = new Dictionary<int, double>(32);
        IObjectTracker _tracker;
        ObservationStore _store;

        public PerceptionWorldFeeder(ObjectRegistry world)
        {
            _world = world;
        }

        public bool IsAttached => _tracker != null;

        public IObjectTracker Tracker => _tracker;

        public ObservationStore Store => _store;

        /// <summary>Observations applied so far, for diagnostics.</summary>
        public long Applied { get; private set; }

        public void Attach(IObjectTracker tracker, ObservationStore store)
        {
            if (ReferenceEquals(_tracker, tracker) && ReferenceEquals(_store, store)) return;
            Detach();
            _tracker = tracker;
            _store = store;
            if (_tracker != null) _tracker.Changed += OnTrackChanged;
        }

        public void Detach()
        {
            if (_tracker != null) _tracker.Changed -= OnTrackChanged;
            _tracker = null;
            _store = null;
            _lastFed.Clear();
        }

        /// <summary>Applies new observations. Call every frame after perception has updated.</summary>
        public void Feed()
        {
            if (_tracker == null || _store == null) return;
            var tracks = _tracker.Tracks;
            for (var i = 0; i < tracks.Count; i++)
            {
                var track = tracks[i];
                // Existence also changes on passes that missed the object, which bring no new observation.
                if (track.State == TrackState.Tracked || track.State == TrackState.Occluded) _world.SetExistence(track.TrackId, track.ExistenceLogOdds);
                if (track.State != TrackState.Tracked) continue;
                if (!_store.TryGet(track.TrackId, out var observation)) continue;
                if (_lastFed.TryGetValue(track.TrackId, out var last) && observation.Timestamp <= last) continue;

                _lastFed[track.TrackId] = observation.Timestamp;
                var entity = _world.Apply(observation, observation.Timestamp);
                entity.CaptureTimestamp = track.LastSeen;
                Applied++;
            }
        }

        void OnTrackChanged(TrackEvent e)
        {
            switch (e.Change)
            {
                case TrackChange.Occluded:
                    _world.MarkOccluded(e.Track.TrackId, e.Timestamp);
                    break;
                case TrackChange.Lost:
                    _world.MarkLost(e.Track.TrackId, e.Timestamp);
                    _lastFed.Remove(e.Track.TrackId);
                    break;
                case TrackChange.Reacquired:
                    // The next observation reaches the world through Feed and blends the pose back in.
                    _lastFed.Remove(e.Track.TrackId);
                    break;
            }
        }
    }
}
