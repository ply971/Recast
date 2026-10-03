using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.Perception;
using UnityEngine;

namespace RealityForge.Tests.EditMode
{
    /// <summary>
    /// Many objects at once (owner report 2026-09-30: detection gets confused when there are many objects). Twenty objects
    /// on a desk, including a row of five touching cups, a panning phone, a noisy detector that misses one detection in
    /// five and reports mixed confidences. Deterministic.
    /// </summary>
    public class CrowdedSceneTests
    {
        const double Frame = 1.0 / 60.0;
        const double DetectorPeriod = 0.25;
        const double Seconds = 12.0;

        struct Truth
        {
            public int ClassId;
            public string Label;
            public Vector3 Position;
            public Vector3 Size;
        }

        static List<Truth> Desk()
        {
            var objects = new List<Truth>();
            // A row of five touching cups: the hard case for association.
            for (var i = 0; i < 5; i++) objects.Add(new Truth { ClassId = 41, Label = "cup", Position = new Vector3(-0.25f + i * 0.1f, 0f, 1.4f), Size = new Vector3(0.09f, 0.1f, 0.09f) });
            var labels = new[] { "book", "bottle", "cell phone", "remote", "mouse", "laptop", "bowl", "clock" };
            var classes = new[] { 73, 39, 67, 65, 64, 63, 45, 74 };
            for (var i = 0; i < 15; i++)
            {
                var row = i / 5;
                var col = i % 5;
                objects.Add(new Truth
                {
                    ClassId = classes[i % classes.Length],
                    Label = labels[i % labels.Length],
                    Position = new Vector3(-0.5f + col * 0.25f, 0f, 1.7f + row * 0.3f),
                    Size = new Vector3(0.14f, 0.12f, 0.14f),
                });
            }

            return objects;
        }

        [Test]
        public void TwentyObjectsIncludingTouchingCupsKeepStableIds()
        {
            var truth = Desk();
            var poses = new PoseHistory(900);
            var projector = new PinholeProjector(poses, 60f, 16f / 9f);
            var store = new ObservationStore();
            var tracker = new ObjectTracker();
            var predictor = new ReprojectionPredictor(store, projector);
            tracker.Predictor = predictor;
            var rng = new System.Random(7);
            var detections = new List<ObjectObservation2D>(32);
            var boxes = new Rect[truth.Count];
            var visible = new bool[truth.Count];
            var lastId = new int[truth.Count];
            for (var i = 0; i < lastId.Length; i++) lastId[i] = -1;
            var swaps = 0;
            var reentries = 0;
            var nextDetection = 0.0;

            for (var t = 0.0; t < Seconds; t += Frame)
            {
                // A phone held above the desk, tilted down, panning slowly: farther objects appear higher in the picture.
                poses.Record(t, new Vector3(0f, 0.45f, 0f), Quaternion.Euler(20f, 12f * Mathf.Sin((float)(t * 0.9)), 0f));
                for (var i = 0; i < truth.Count; i++)
                {
                    var o = new ObjectObservation3D { Position = truth[i].Position, Orientation = Quaternion.identity, Extents = truth[i].Size };
                    visible[i] = predictor.TryProjectBox(o, t, out boxes[i]) && boxes[i].xMin > 0f && boxes[i].xMax < 1f && boxes[i].yMin > 0f && boxes[i].yMax < 1f;
                }

                if (t >= nextDetection)
                {
                    nextDetection += DetectorPeriod;
                    detections.Clear();
                    for (var i = 0; i < truth.Count; i++)
                    {
                        if (!visible[i] || rng.NextDouble() < 0.2) continue;
                        var jitter = new Vector2((float)(rng.NextDouble() - 0.5) * 0.006f, (float)(rng.NextDouble() - 0.5) * 0.006f);
                        var box = boxes[i];
                        box.position += jitter;
                        detections.Add(new ObjectObservation2D
                        {
                            Timestamp = t,
                            ClassId = truth[i].ClassId,
                            Label = truth[i].Label,
                            Confidence = 0.3f + (float)rng.NextDouble() * 0.6f,
                            Box = box,
                        });
                    }

                    tracker.Update(detections, t);
                    foreach (var nt in tracker.Tracks)
                    {
                        if (nt.FirstSeen != t || t < 1.0) continue;
                        var near = -1;
                        var nearDist = 9f;
                        var nearState = "";
                        foreach (var ot in tracker.Tracks)
                        {
                            if (ot == nt || ot.State == TrackState.Lost) continue;
                            var d = Vector2.Distance(ot.Box.center, nt.Box.center);
                            if (d >= nearDist) continue;
                            nearDist = d;
                            near = ot.TrackId;
                            nearState = ot.State + "/" + ot.Label + " iou=" + IouOf(ot.Box, nt.Box).ToString("F2");
                        }

                        _log.AppendLine($"t={t:F2} new #{nt.TrackId} {nt.Label} conf={nt.Confidence:F2} center={nt.Box.center.x:F3},{nt.Box.center.y:F3} nearest #{near} d={nearDist:F3} {nearState}");
                    }
                    // What fusion does: place each confirmed track along the ray through its own box centre, at the
                    // depth of whatever is there. The track's own box decides where it goes, not the ground truth.
                    foreach (var track in tracker.Tracks)
                    {
                        if (track.State != TrackState.Tracked) continue;
                        var best = Nearest(track.Box, boxes, visible);
                        if (best < 0) continue;
                        var uv = new Vector2(track.Box.center.x, 1f - track.Box.center.y);
                        if (!projector.TryImageUvToRay(uv, t, out var ray, out _)) continue;
                        var depth = Vector3.Distance(ray.origin, truth[best].Position);
                        store.Set(new ObjectObservation3D
                        {
                            TrackId = track.TrackId,
                            Timestamp = t,
                            Position = ray.GetPoint(depth),
                            Orientation = Quaternion.identity,
                            Extents = truth[best].Size,
                        });
                    }
                }

                tracker.Advance(t);

                // Which confirmed track sits on each object? Count every time that changes (an ID switch).
                if (t < 3.0) continue;
                for (var i = 0; i < truth.Count; i++)
                {
                    if (!visible[i]) continue;
                    var id = TrackOn(tracker, boxes[i]);
                    if (id < 0) continue;
                    if (lastId[i] >= 0 && id != lastId[i])
                    {
                        // A swap: the object's previous track still exists but a different track now sits on it.
                        // Otherwise the old track ended while the object was out of view, and this is a re-entry.
                        if (Alive(tracker, lastId[i])) swaps++;
                        else reentries++;
                    }

                    lastId[i] = id;
                }
            }

            var covered = 0;
            for (var i = 0; i < truth.Count; i++)
                if (lastId[i] >= 0) covered++;

            TestContext.WriteLine(_log.ToString());
            TestContext.WriteLine($"objects={truth.Count} covered={covered} confirmed_now={tracker.ConfirmedCount} created={tracker.TracksCreated} swaps={swaps} reentries={reentries} cross_class={tracker.CrossClassMatches}");
            Assert.GreaterOrEqual(covered, truth.Count - 1, "Almost every object gets a confirmed track.");
            Assert.LessOrEqual(swaps, 2, "Tracks never jump between objects, even among five touching cups.");
            Assert.LessOrEqual(tracker.TracksCreated - reentries, truth.Count + 4, "No flood of new tracks beyond objects coming back into view.");
            Assert.AreEqual(0, tracker.CrossClassMatches, "Different neighbouring objects never merge.");
        }

        [Test]
        public void MoreObjectsThanTheOldCapAreAllTracked()
        {
            var tracker = new ObjectTracker();
            var detections = new List<ObjectObservation2D>(64);
            for (var i = 0; i < 48; i++)
            {
                var x = (i % 8) * 0.12f + 0.01f;
                var y = (i / 8) * 0.15f + 0.01f;
                detections.Add(new ObjectObservation2D { ClassId = 41, Label = "cup", Confidence = 0.8f, Box = new Rect(x, y, 0.08f, 0.1f) });
            }

            for (var step = 0; step < 5; step++) tracker.Update(detections, step * 0.3);
            Assert.AreEqual(48, tracker.ConfirmedCount, "48 objects, above the old limit of 32.");
        }

        [Test]
        public void TheSolverFindsTheCheapestAssignment()
        {
            var solver = new HungarianSolver();
            solver.Reset(3, 1f);
            // Greedy would take row 0 -> col 0 (0.1) and force row 1 -> col 2 (0.9); optimal takes 0->1 and 1->0.
            solver.Set(0, 0, 0.1f);
            solver.Set(0, 1, 0.2f);
            solver.Set(1, 0, 0.15f);
            solver.Set(1, 1, 2f);
            solver.Set(1, 2, 0.9f);
            solver.Set(2, 2, 0.5f);
            solver.Solve();

            Assert.AreEqual(1, solver.ColumnOf(0));
            Assert.AreEqual(0, solver.ColumnOf(1));
            Assert.AreEqual(2, solver.ColumnOf(2));
        }

        static int Nearest(Rect box, Rect[] boxes, bool[] visible)
        {
            var best = -1;
            var bestDistance = 0.05f;
            for (var i = 0; i < boxes.Length; i++)
            {
                if (!visible[i]) continue;
                var d = Vector2.Distance(box.center, boxes[i].center);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = i;
            }

            return best;
        }

        readonly System.Text.StringBuilder _log = new System.Text.StringBuilder();

        static float IouOf(Rect a, Rect b)
        {
            var x = Mathf.Max(0f, Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin));
            var y = Mathf.Max(0f, Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin));
            var inter = x * y;
            return inter / (a.width * a.height + b.width * b.height - inter);
        }

        static bool Alive(ObjectTracker tracker, int trackId)
        {
            foreach (var t in tracker.Tracks)
                if (t.TrackId == trackId && t.State != TrackState.Lost) return true;
            return false;
        }

        static int TrackOn(ObjectTracker tracker, Rect box)
        {
            var best = -1;
            var bestDistance = 0.012f;
            foreach (var t in tracker.Tracks)
            {
                if (t.State != TrackState.Tracked && t.State != TrackState.Occluded) continue;
                var d = Vector2.Distance(t.Box.center, box.center);
                if (d >= bestDistance) continue;
                bestDistance = d;
                best = t.TrackId;
            }

            return best;
        }
    }
}
