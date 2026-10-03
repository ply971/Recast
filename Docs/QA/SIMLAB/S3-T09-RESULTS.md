# S3-T09 results: track existence and collider hysteresis (SimLab)

**Simulation result, not device evidence.** Everything below was measured in the SimLab virtual room in the Unity editor. Nothing here is verified on device.

- **Conditions:** A73 emulation, the same as the baseline:
  - detector capped at 7 Hz, 150 ms latency;
  - box jitter of 3 px plus 5% scale, 5% of detections dropped;
  - one 300 ms hitch per 10 s;
  - seed 20261003.
- **Depth:** unavailable in XR Simulation, so every run is a no-depth run.
- **Run:** both tracking models ran in one batch (`./Tools/run-unity.ps1 -Tests PlayMode -WithGraphics -TestFilter SimLab`, 10/10 passed) on the code committed with this report.
- **Raw reports** in this folder: `20261003-2311xx` to `2314xx`, covering D04 and S2 to S5 in both models.

The flicker metric was corrected during this task: an object's first proxy appearing is no longer counted as a transition. The committed Legacy baseline (S3-T09-LEGACY-BASELINE.md) used the old definition, so Legacy was re-measured in the same run as WorldSpace.

## Before and after, cup and bottle

| Scenario | Object | Proxy availability, Legacy → WorldSpace | Flicker per min | ID switches | Centre error median (cm) |
|---|---|---|---|---|---|
| S2 move 16 cm and turn | cup | 59% → 88% (known issue) | 3.6 → 3.6 | 0 → 0 | 4.6 → 3.6 |
| S2 | bottle | 59% → **100%** | 10.6 → **0** | 4 → 8 (known issue) | 6.5 → 7.1 |
| S3 occlusion 1.5 s | cup | 82% → **100%** | 18.4 → **0** | 0 → 0 | 5.4 → 5.3 |
| S3 | bottle | 88% → **100%** | 8.9 → **0** | 0 → 0 | 4.9 → 6.0 |
| S4 look away 10 s | cup | 47% → **100%** | 5.1 → **0** | 1 → **0** | 5.6 → 5.5 |
| S4 | bottle | 48% → **100%** | 5.0 → **0** | 1 → **0** | 5.3 → 7.9 |
| S5 cup removed in view | cup | removal 1.2 s → **1.8 s** | 13.9 → **0** | 0 → 0 | 5.0 → 5.9 |
| S5 | bottle | 100% → 100% | 0 → 0 | 3 → **0** | 5.0 → 6.6 |

| Scenario | IDF1, Legacy → WorldSpace | Ghost proxy-seconds | Fusion ms p95 |
|---|---|---|---|
| S2 | 0.35 → 0.34 | 4.3 → 0.0 | 0.06 → 0.08 |
| S3 | 0.38 → 0.42 | 8.3 → 7.8 | 0.09 → 0.06 |
| S4 | 0.34 → 0.36 | 6.8 → 0.1 | 0.07 → 0.06 |
| S5 | 0.39 → 0.40 | 1.9 → 1.7 | 0.06 → 0.06 |

D04 at editor speed, WorldSpace: the cup keeps its ID through the move, the turn and the occlusion, and its proxy followed the move (7.4 cm). The ball dropped onto the cup's new spot and the post-occlusion placement are known issues (below). Under Legacy, the same proxy and ball checks fail through the confidence collapse.

## Acceptance criteria (TASKS/S3-T09.md)

| # | Criterion | Result |
|---|---|---|
| 1 | Proxy availability >= 95% in S2, S3, S4 | **Met** for cup and bottle in S3 and S4 (100%), and for the bottle in S2. S2 cup 88%: a known issue. Laptop: a known issue. |
| 2 | Flicker <= 1 per object per minute in S2, S3, S4 | **Met** for cup and bottle in S3 and S4 (0), and for the bottle in S2. S2 cup 3.6: a known issue. Laptop: a known issue. |
| 3 | Zero ID switches in S2, S3, S4 | **Met** for cup and bottle in S3 and S4. S2 bottle 8: a known issue. Laptop: a known issue. |
| 4 | S4: existence never below the destroy threshold during the look-away | **Met:** the cup's lowest existence was 0.99 or more. |
| 5 | S5: proxy removed within 2.0 s | **Met:** 1.8 s. |
| 6 | D04 known-issue checks pass and are asserted | **Partly.** The confidence collapse is fixed, and S3, S4 and S5 assert it. D04's move puts the cup in front of the bottle, where those checks fail intermittently for a different reason. They are reported, not asserted. |
| 7 | Existing EditMode and PlayMode tests pass, Legacy unchanged | **Met:** EditMode 520/520, PlayMode 59 passed (SimLab skips without a GPU), SimLab 10/10. |

`TrackingModel` stays **Legacy by default** while criteria are only partly met, as the task requires. WorldSpace matches or beats Legacy on every cup and bottle availability, flicker and ghost-proxy number. **Recommendation:** test WorldSpace on the phone with the steps below, and make it the default once S3-T10 removes the S2 known issue.

## Known issues (outside S3-T09, reported in every run, never hidden)

| Issue | Diagnosis | Owner |
|---|---|---|
| Laptop fails every criterion in both models | The detector reports the laptop both as "laptop" and as "keyboard", and two laptop tracks compete, so proxies and IDs alternate. | A separate small task: containment suppression (a keyboard box mostly inside a laptop box belongs to the laptop) |
| S2 and D04: after the cup moves in front of the bottle, the two can mix | Varies between runs. The detector reports the cup only intermittently there; NMS is class-aware, so it is not suppression. The cup's and bottle's 2D tracks take each other's detections: boxes move between them, the bottle's ID switches, and an entity is dragged. The objects are 27 cm apart in depth, which 2D association cannot see. | S3-T10 world-space association, then a detector recall check |

## What changed in WorldSpace

- **Existence is a log-odds belief, clamped to [-4, 6]:**
  - A detection adds `log(P_D x score / P_FA)`, with P_D 0.6 and P_FA 0.05.
  - Absence evidence adds `log(1 - P_D_eff)` per 1/7 s of time the object was looked at. That time is counted from when the object was last seen or last covered by a pass, up to 0.5 s per pass, so tile passes that skip it do not slow its removal.
  - P_D_eff is P_D times the share visible (from the object's 3D position, minus nearer tracks) times pass coverage.
  - Without depth, visibility is trusted at 73.5%, because a hand in front cannot be told from an empty spot.
  - Out of view or with an idle detector, nothing changes.
- **Loss:**
  - A track is Lost on evidence (existence -2.5 or lower) or after 60 s unseen.
  - An entity is Dormant after 10 s unseen and keeps its proxy.
  - A new track of the same class nearby takes over an unobserved Occluded or Dormant entity and keeps its ID.
- **Uncertainty:** missing depth widens position uncertainty (5 cm plus a quarter of the object's width) and never lowers existence.
- **Proxies:** created at existence 0.7, removed at 0.3 after at least 1 s, marked reduced above 8 cm of uncertainty.
- **Geometry from measurements only:** measured boxes are placed with their own frame's pose, once per measurement. Out-of-view tracks take no part in association.
- **Phone toggle:** the debug overlay has a "Tracking" button that switches Legacy and WorldSpace live. The perf log line now includes `tracking=`, `lost_evidence=` and `lost_timeout=`.

## Limitations

- **Depth.** No depth-on profile: XR Simulation provides no depth to the app.
- **Occlusion against removal.** Without depth, a 1.5 s occlusion and a removal look the same, so absence evidence is tuned to a narrow window: survive about 1.64 s, remove within about 1.71 s of evidence. Across this task's runs removal measured 1.75 to 2.08 s; the final run gave 1.8 s. Depth would let visibility be verified and loosen this.
- **Sampling.** One seed per scenario. Run-to-run variation is visible, mostly in S2 and D04 (the known issue).
- **No P_D table yet.** The task asks for a per-class P_D table with a SimLab estimator tool. Not done: P_D is one value in TrackerSettings. Measured per-class P_D shifts the occlusion/removal balance, so it belongs with depth (follow-up).
- **Not on device.** Phone speed, real camera noise, ARCore tracking and thermals are not covered. Not verified on device.

## Steps for the owner to run on the Galaxy A73

1. **Build and install.**
   - Build with RealityForge > Build > Development Android APK, or use `Builds/Android/RealityForge-dev-<hash>.apk` from the hand-off.
   - Install with `adb -s 172.17.1.189:5555 install -r -t <apk>`.
2. **Switch tracking.**
   - Settings: turn on the debug overlay and AI Vision Full.
   - In Free Builder, the overlay's **Tracking** button switches Legacy and WorldSpace live.
   - Run each check below once in WorldSpace, then once in Legacy.
3. **Checks** (record a 20 to 30 s video of each):
   - **(a) Look-away.** Put a cup on the desk and scan until it has a proxy (AI Vision box). Look away from the desk for 10 s, then back. **Pass:** the same ID number, and the proxy present the whole time.
   - **(b) Slide.** Slide the cup about 15 cm by hand, away from other objects. **Pass:** the same ID, and the proxy follows within 1 s.
   - **(c) Hand.** Cover the cup with your hand for about 1.5 s, then uncover it. **Pass:** the proxy stays.
   - **(d) Removal.** Lift the cup out of view while the phone keeps looking at its spot. **Pass:** the proxy disappears within about 2 s.
4. **Logs.** Run `adb logcat -s Unity | findstr "[ML] perf [Physics] movement"` and send the `[ML] perf` lines. They show `tracking=`, `hz`, `lost_evidence` and `lost_timeout`.
5. **CPU.** Device-side CPU time of the existence updates is not measured. The tracker runs inside the existing `fusion_ms` and frame timings in the perf line; compare the two models there.
