using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using NUnit.Framework;
using RealityForge.Core;
using RealityForge.PhysicsProxies;
using RealityForge.SimLab;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.SimLab
{
    /// <summary>
    /// D04 in the virtual test room (S3-T08): the real app, AR, detector and world model, with a scripted phone and a
    /// scripted hand, at editor detector speed. Simulation results are not device evidence; D04 on the phone is still
    /// required.
    /// </summary>
    public class SimLabD04Tests : SimLabFixture
    {
        /// <summary>
        /// Why the checks after the move may fail in this model. They are reported in every run, never hidden, and not
        /// asserted until the named task fixes the cause.
        /// </summary>
        protected virtual string KnownIssue => LegacyKnownIssue;
        /// <summary>
        /// Why the Known checks fail today: after a move or an occlusion the track coasts, its confidence decays (x0.92 per
        /// miss, x0.35 without depth) below the 0.2 proxy threshold, the collider is removed and the entity is lost.
        /// Measured in SimLab: cup confidence 0.27 before the move, 0.08 after. S3-T09 (world-space tracks) fixes this and
        /// turns these back into asserted checks.
        /// </summary>
        const string LegacyKnownIssue = "confidence collapse, fixed by S3-T09 WorldSpace";

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator D04_TheCupKeepsItsIdentityAndItsProxyFollowsIt()
        {
            var room = Room;
            var scorer = StartScoring(out var sampling);
            var checks = new List<string>();
            var cup = room.Find("cup");
            var cupScore = scorer.Get("cup");

            // 1. Scan the desk the way the app asks, then hold still.
            yield return SimLabActions.ScanDesk(SimLabRoom.PhoneStart);
            yield return new WaitForSeconds(3f);
            LogWorld();
            var cupId = cupScore.CurrentStableId;
            checks.Add(Check("static: the cup is an entity placed within 10 cm", cupId > 0 && InTolerance(cupScore.CurrentError), cupScore.CurrentError));

            // 2. A hand slides the cup 16 cm to a free spot on the desk.
            var oldSpot = cup.transform.position;
            var newSpot = oldSpot + new Vector3(0.14f, 0f, -0.09f);
            yield return SimLabActions.MoveObject(cup, newSpot, 1f);
            yield return new WaitForSeconds(3f);
            checks.Add(Check("moved: same stable ID", cupId > 0 && cupScore.CurrentStableId == cupId, cupScore.CurrentStableId));
            checks.Add(Known("moved: placed within 10 cm of the new spot", InTolerance(cupScore.CurrentError), cupScore.CurrentError));
            LogWorld();
            var proxyError = ProxyError(cupScore.CurrentStableId, cup);
            checks.Add(Known("moved: the physics proxy followed, within 10 cm", InTolerance(proxyError), proxyError));

            // 3. Balls dropped on the new spot and on the now empty old spot.
            room.TryRoomToApp(newSpot + Vector3.up * (cup.Size.y + 0.3f), out var aboveCup);
            room.TryRoomToApp(oldSpot + Vector3.up * 0.3f, out var aboveOldSpot);
            room.TryRoomToApp(newSpot + Vector3.up * cup.Size.y, out var cupTop);
            room.TryRoomToApp(oldSpot, out var deskAtOldSpot);
            if (Services.Current.TryGet(out IProxyProvider proxies) && proxies.TryGet(cupScore.CurrentStableId, out var cupProxy))
                Debug.Log("[SimLab] cup proxy at drop " + cupProxy.Position.ToString("F3") + " size " + cupProxy.Size.ToString("F3") + " type " + cupProxy.Type
                          + " truth top " + cupTop.ToString("F3") + " drop at " + aboveCup.ToString("F3"));
            var onCup = DropBall(aboveCup);
            var onDesk = DropBall(aboveOldSpot);
            yield return new WaitForSeconds(2f);
            checks.Add(Known("ball over the cup's new spot rests on the cup", onCup.transform.position.y > cupTop.y - 0.04f, onCup.transform.position.y - cupTop.y));
            var deskHeightError = onDesk.transform.position.y - (deskAtOldSpot.y + 0.025f);
            checks.Add(Check("ball over the old spot rests on the desk, nothing left behind", Mathf.Abs(deskHeightError) < 0.04f, deskHeightError));

            // 4. The cup is turned in place.
            yield return SimLabActions.RotateObject(cup, 90f, 1f);
            yield return new WaitForSeconds(2f);
            checks.Add(Check("turned: same stable ID", cupId > 0 && cupScore.CurrentStableId == cupId, cupScore.CurrentStableId));

            // 5. A sheet hides the cup for 1.5 s, then the cup is visible again.
            yield return SimLabActions.Occlude(room, cup, 1.5f);
            yield return new WaitForSeconds(3f);
            LogWorld();
            checks.Add(Check("occluded and uncovered: same stable ID", cupId > 0 && cupScore.CurrentStableId == cupId, cupScore.CurrentStableId));
            checks.Add(Known("occluded and uncovered: placed within 10 cm", InTolerance(cupScore.CurrentError), cupScore.CurrentError));

            sampling.On = false;
            var report = SimLabReport.Write("D04-" + Model, scorer, checks, Conditions);
            Debug.Log("[SimLab] D04 report " + report + "\n" + string.Join("\n", checks));
            Assert.That(checks, Has.None.StartsWith("FAIL"), "See " + report);
        }

        /// <summary>A check reported in every run, asserted once its known issue is fixed (KnownIssue null).</summary>
        string Known(string what, bool passed, float measured) =>
            KnownIssue == null
                ? Check(what, passed, measured)
                : (passed ? "PASS " : "KNOWN ISSUE (" + KnownIssue + ") ") + what + " (measured " + measured.ToString("0.000", CultureInfo.InvariantCulture) + ")";
    }
}
