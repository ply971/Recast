using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using RealityForge.SimLab;
using UnityEngine;
using UnityEngine.TestTools;

namespace RealityForge.Tests.SimLab
{
    /// <summary>
    /// S3-T09 scenarios S2 to S5 under the A73 emulation profile. Every run writes a report with proxy availability,
    /// flicker, ID switches, IDF1, centre error, time to first proxy, removal latency and ghost proxies. The S3-T09
    /// acceptance thresholds are asserted only for the WorldSpace tracking model; this baseline records Legacy.
    /// Simulation results are not device evidence.
    /// </summary>
    public class SimLabTrackingScenarioTests : SimLabFixture
    {
        protected override PhoneEmulationProfile Emulation => PhoneEmulationProfile.A73();

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator S2_HandMovesTheCupAndTurnsIt()
        {
            return Run("S2", cup => Sequence(
                SimLabActions.MoveObject(cup, cup.transform.position + new Vector3(0.14f, 0f, -0.09f), 1f),
                Wait(3f),
                SimLabActions.RotateObject(cup, 90f, 1f),
                Wait(3f)));
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator S3_ASheetHidesTheCupForOneAndAHalfSeconds()
        {
            return Run("S3", cup => Sequence(SimLabActions.Occlude(Room, cup, 1.5f), Wait(3f)));
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator S4_ThePlayerLooksAwayForTenSeconds()
        {
            return Run("S4", cup => Sequence(SimLabActions.LookAway(10f), Wait(3f)));
        }

        [UnityTest]
        [Timeout(240000)]
        public IEnumerator S5_TheCupIsRemovedWhileInView()
        {
            return Run("S5", cup => Sequence(Do(() => SimLabActions.Remove(cup)), Wait(4f)));
        }

        /// <summary>Scan, settle, run the scenario, report. Asserts only that the scenario was meaningful.</summary>
        IEnumerator Run(string name, System.Func<SimLabObject, IEnumerator> scenario)
        {
            var scorer = StartScoring(out var sampling);
            var cup = Room.Find("cup");

            yield return SimLabActions.ScanDesk(SimLabRoom.PhoneStart);
            yield return new WaitForSeconds(3f);
            LogWorld();
            var seenBefore = scorer.Get("cup").FirstMatched >= 0;

            yield return scenario(cup);
            LogWorld();
            sampling.On = false;

            var checks = new List<string> { Check("the app saw the cup before the scenario", seenBefore, seenBefore ? 1f : 0f) };
            var report = SimLabReport.Write(name + "-" + Emulation.Name, scorer, checks, Conditions);
            Debug.Log("[SimLab] " + name + " report " + report);
            Assert.That(checks, Has.None.StartsWith("FAIL"), "See " + report);
        }

        static IEnumerator Sequence(params IEnumerator[] steps)
        {
            foreach (var step in steps) yield return step;
        }

        static IEnumerator Wait(float seconds)
        {
            yield return new WaitForSeconds(seconds);
        }

        static IEnumerator Do(System.Action action)
        {
            action();
            yield break;
        }
    }
}
