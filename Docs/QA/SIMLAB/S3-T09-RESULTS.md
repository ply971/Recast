# S3-T09 results: track existence and collider hysteresis (SimLab)

**Simulation result, not device evidence.** Everything below was measured in the SimLab virtual room in the Unity editor. Nothing here is verified on device.

- **Conditions:** A73 emulation, the same as the baseline:
  - detector capped at 7 Hz, 150 ms latency;
  - box jitter of 3 px plus 5% scale, 5% of detections dropped;
  - one 300 ms hitch per 10 s;
  - seed 20261003.
- **Depth:** unavailable in XR Simulation, so every run is a no-depth run.
- **Run:** both tracking models ran in the same batch (`./Tools/run-unity.ps1 -Tests PlayMode -WithGraphics -TestFilter SimLab`), at the code of commit 1092628 plus the uncommitted test changes, which are committed with this report.
- **Raw reports** in this folder:
  - `20261003-2255xx` to `2258xx` (S2 to S5, both models)
  - `20261003-230033-D04-Legacy`
  - `20261003-230058-D04-WorldSpace`

The flicker metric was corrected during this task: an object's first proxy appearing is no longer counted as a transition. The committed Legacy baseline (S3-T09-LEGACY-BASELINE.md) used the old definition, so the Legacy numbers below were re-measured in the same run as WorldSpace.

## Before and after, cup and bottle

| Scenario | Object | Proxy availability, Legacy → WorldSpace | Flicker per min | ID switches | Centre error median (cm) |
|---|---|---|---|---|---|
| S2 move 16 cm and turn | cup | 54% → **100%** | 10.8 → **0** | 0 → 0 | 4.9 → 4.5 |
| S2 | bottle | 60% → **100%** | 3.5 → **0** | 1 → **0** | 6.9 → 5.9 |
| S3 occlusion 1.5 s | cup | 88% → **100%** | 9.1 → **0** | 0 → 0 | 8.0 → 8.9 |
| S3 | bottle | 90% → **100%** | 8.9 → **0** | 0 → 0 | 9.6 → 10.9 |
| S4 look away 10 s | cup | 49% → **100%** | 5.1 → **0** | 1 → **0** | 5.2 → 11.3 |
| S4 | bottle | 49% → **100%** | 5.0 → **0** | 1 → **0** | 5.5 → 12.3 |
| S5 cup removed in view | cup | removal 1.1 s → **1.9 s** | 0 → 0 | 0 → 0 | 5.4 → 5.0 |

| Scenario | IDF1, Legacy → WorldSpace | Ghost proxy-seconds | Fusion ms p95 |
|---|---|---|---|
| S2 | 0.34 → 0.40 | 5.4 → 0.0 | 0.06 → 0.06 |
| S3 | 0.45 → 0.39 | 0.7 → 0.0 | 0.06 → 0.06 |
| S4 | 0.31 → 0.30 | 8.7 → 12.5 | 0.06 → 0.06 |
| S5 | 0.43 → 0.40 | 6.5 → 1.9 | 0.06 → 0.06 |

## Acceptance criteria (TASKS/S3-T09.md)

| # | Criterion | Result |
|---|---|---|
| 1 | Proxy availability >= 95% in S2, S3, S4 | **Met** for cup and bottle (100% each). **Not met** for the laptop, a known issue (below). |
| 2 | Flicker <= 1 per object per minute in S2, S3, S4 | **Met** for cup and bottle (0). **Not met** for the laptop, the same known issue. |
| 3 | Zero ID switches in S2, S3, S4 | **Met** for cup and bottle in this run. The laptop switches (known issue). The bottle showed one switch in an earlier run, caused by a duplicate bottle track (known issue). |
| 4 | S4: existence never below the destroy threshold during the look-away | **Met:** the cup's lowest existence was 0.99 or more. |
| 5 | S5: proxy removed within 2.0 s | **Met:** 1.9 s. Earlier tuning runs measured 1.75 to 2.08 s, so the margin is thin (see Limitations). |
| 6 | D04 known-issue checks pass and are asserted | **Partly.** The confidence collapse is fixed: S3, S4 and S5 assert it. D04's move puts the cup in front of the bottle, and those checks fail intermittently for a different reason (below). They are reported, not asserted. |
| 7 | Existing EditMode and PlayMode tests pass, Legacy unchanged | **Met:** EditMode 519/519, PlayMode 59 passed with the 10 SimLab tests skipped without a GPU, SimLab 10/10. |

`TrackingModel` stays **Legacy by default**, as the task requires while criteria are only partly met. WorldSpace is better than Legacy on every cup and bottle metric except two:

- **S4 centre error.** 11–12 cm against 5 cm: the object's last measurement before the look-away is taken mid-turn, when its box is cut off at the picture edge.
- **S4 ghost proxy-seconds.** 12.5 against 8.7: a misplaced duplicate laptop proxy is now kept through the look-away instead of dropped.

I recommend testing WorldSpace on the phone (steps below) and switching the default after S3-T10.

## Known issues (outside S3-T09, reported in every run, never hidden)

| Issue | Diagnosis | Owner |
|---|---|---|
| Laptop fails every criterion in both models | The detector reports the laptop both as "laptop" and as "keyboard", and two laptop tracks compete, so proxies and IDs alternate. | A separate small task: containment suppression (a keyboard box mostly inside a laptop box belongs to the laptop) |
| D04 and S2: after the cup moves in front of the bottle it can fade out | Varies between runs. The detector reports the cup only intermittently there; NMS is class-aware, so it is not suppression. In some runs the bottle's 2D track takes the cup's detections (its box moves down onto the cup). The objects are 27 cm apart in depth, which 2D association cannot see. | S3-T10 world-space association, then a detector recall check |
| Duplicate bottle track (one run) | A second bottle track starts beside the first and both entities sit on the bottle. | S3-T10 association and duplicate suppression |
| Cut-off boxes place objects poorly | S4 centre error: a box cut off at the picture edge has the wrong bottom edge for no-depth placement. | S3-T11 multi-view estimator |

## What changed in WorldSpace

- **Existence is a log-odds belief, clamped to [-4, 6]:**
  - A detection adds `log(P_D x score / P_FA)`, with P_D 0.6 and P_FA 0.05.
  - Time looked at without a detection adds `log(1 - P_D_eff)` per 1/7 s. P_D_eff is P_D times the share visible (from the object's 3D position, minus nearer tracks) times whether the pass covered it.
  - Without depth, visibility is trusted at 73.5%, because a hand in front cannot be told from an empty spot.
  - Out of view, an uncovered tile or an idle detector changes nothing.
- **Loss:**
  - A track is Lost on evidence (existence -2.5 or lower) or after 60 s unseen.
  - An entity is Dormant after 10 s unseen and keeps its proxy.
  - A new track of the same class nearby takes over an unobserved Occluded or Dormant entity and keeps its ID.
- **Uncertainty:** missing depth widens position uncertainty (5 cm plus a quarter of the object's width) and never lowers existence.
- **Proxies:** created at existence 0.7, removed at 0.3 after at least 1 s, marked reduced above 8 cm of uncertainty.
- **Geometry from measurements only:** measured boxes are placed with their own frame's pose, once per measurement. Coasting predictions are never fused.
- **Association:** out-of-view tracks take no part.

## Limitations

- **Depth.** No depth-on profile: XR Simulation provides no depth to the app. With depth, visibility could be verified and removal made faster.
- **Occlusion against removal.** Without depth, a 1.5 s occlusion and a removal look the same, so absence evidence is tuned to a narrow window: survive about 1.64 s, remove within about 1.71 s of evidence. Removal therefore measures 1.75 to 2.08 s across runs and can exceed 2.0 s.
- **Sampling.** One seed per scenario. Run-to-run variation is visible (D04 and S2 differ between runs).
- **No P_D table yet.** The task asks for a per-class P_D table with a SimLab estimator tool. Not done: P_D is one value in TrackerSettings. Measured per-class P_D would also change the occlusion/removal balance, so it should come with depth (follow-up).
- **No phone toggle yet.** The debug toggle for `TrackingModel` in the app's settings UI is not added yet. It needs the generated settings scene to be rebuilt (follow-up commit in this task).
- **Not on device.** Phone speed, real camera noise and ARCore tracking are not covered. Not verified on device.
