# S3-T09 Legacy baseline (SimLab)

**Later correction:** the flicker metric here still counted each object's first proxy appearance as a transition. That was fixed during S3-T09, and the Legacy numbers were re-measured with the corrected metric in [S3-T09-RESULTS.md](S3-T09-RESULTS.md). Use those for comparison; availability, ID switches and removal latency are unaffected.

**Simulation result, not device evidence.** This is the current tracking behaviour ("Legacy") measured before any S3-T09 behaviour change, as the owner required. The WorldSpace tracking model will be compared against these numbers.

- **Build:** `5882895` plus the uncommitted baseline tooling, which is committed together with this file. It contains the editor-only detector emulation seam, the emulator, the extended scorer and report, and the scenario tests. None of it changes app behaviour.
- **Conditions:** XR Simulation room, A73 emulation:
  - detector capped at 7 Hz, 150 ms latency;
  - box jitter of 3 px plus 5% scale, 5% of detections dropped;
  - one 300 ms whole-frame stall per 10 s;
  - seed 20261003.
- **Depth** is unavailable in XR Simulation, so every run is a no-depth run. The depth-on profile from the task cannot run in SimLab today; see Limitations.
- **Commands:** `./Tools/run-unity.ps1 -Tests PlayMode -WithGraphics -TestFilter SimLab`. Result: 5/5 tests passed. The scenario tests assert only that the app saw the cup before the scenario. The S3-T09 thresholds apply to WorldSpace.
- **Raw reports** are in this folder:
  - `20261003-103206-S2-A73`
  - `20261003-103223-S3-A73`
  - `20261003-103249-S4-A73`
  - `20261003-103305-S5-A73`
  - `20261003-103147-D04` (no emulation)

## Scenarios

| ID | What happens after the scan and a 3 s settle |
|---|---|
| S2 | A hand slides the cup 16 cm in 1 s, then 3 s later turns it 90 degrees |
| S3 | A cardboard sheet stands in front of the cup for 1.5 s |
| S4 | The player turns away from the desk for 10 s and back |
| S5 | The cup is taken out of the room while in view |

## Results, Legacy

Proxy availability is the share of time, after the app first saw the object, that a proxy of its class sat within 30 cm of it. Flicker counts proxy appear/disappear transitions per minute.

| Scenario | Object | Proxy availability | Flicker per min | ID switches | Time to first proxy (s) | Removal latency (s) | Centre error median / p90 (cm) |
|---|---|---|---|---|---|---|---|
| S2 | cup | 57% | 14.4 | 0 | 2.5 | - | 4.7 / 11.4 |
| S2 | bottle | 62% | 7.1 | 5 | 2.1 | - | 6.4 / 9.3 |
| S2 | laptop | 78% | 54.7 | 2 | 2.6 | - | 25.0 / 28.5 |
| S3 | cup | 82% | 32.0 | 0 | 2.5 | - | 5.5 / 6.7 |
| S3 | bottle | 87% | 13.3 | 0 | 2.1 | - | 6.5 / 8.1 |
| S3 | laptop | 63% | 107.2 | 1 | 2.7 | - | 26.3 / 29.6 |
| S4 | cup | 44% | 12.7 | 1 | 2.5 | - | 5.3 / 15.9 |
| S4 | bottle | 49% | 7.5 | 2 | 2.1 | - | 5.0 / 7.3 |
| S4 | laptop | 28% | 28.9 | 5 | 5.0 | - | 25.3 / 28.6 |
| S5 | cup | 98% | 6.9 | 0 | 2.5 | 1.1 | 5.2 / 13.5 |
| S5 | bottle | 100% | 4.6 | 2 | 2.1 | - | 5.6 / 13.0 |
| S5 | laptop | 61% | 15.1 | 0 | 6.1 | - | 26.6 / 28.8 |

| Scenario | IDF1 | Ghost proxy-seconds | Fusion ms median / p95 |
|---|---|---|---|
| S2 | 0.36 | 7.2 | 0.05 / 0.08 |
| S3 | 0.40 | 4.2 | 0.05 / 0.06 |
| S4 | 0.27 | 14.8 | 0.05 / 0.07 |
| S5 | 0.42 | 2.1 | 0.05 / 0.06 |

## Against the S3-T09 acceptance criteria

| Criterion | Legacy |
|---|---|
| Proxy availability >= 95% in S2, S3, S4 | Fails: 28% to 87% |
| Flicker <= 1 per object per minute in S2, S3, S4 | Fails: 7 to 107 per minute |
| Zero ID switches in S2, S3, S4 | Fails: up to 5 (bottle, laptop) |
| S4: no loss during the 10 s look-away | Fails: cup availability 44% |
| S5: proxy removed within 2.0 s | Passes: 1.1 s. WorldSpace must keep this. |

## Reading the numbers

- Availability and flicker match the diagnosis in TASKS/S3-T09.md. Confidence (x0.35 without depth, x0.92 per missed update) swings around the 0.2 proxy threshold, so proxies come and go even while the object stays put. A look-away removes them.
- IDF1 is low partly because of extra entities: a laptop is also detected as a keyboard. That is not S3-T09's job; containment suppression is a separate cheap fix.
- Laptop centre error of about 25 cm is the front-edge placement. That is S3-T11's target, not S3-T09's.
- Ghost proxy-seconds include proxies that stay where an object was placed badly, mostly the laptop and keyboard.

## Limitations

- **No depth-on profile.** XR Simulation gives the app no environment depth here ("depth unavailable"), so the task's second profile cannot run in SimLab. Depth behaviour is not verified.
- **One seed.** Each scenario ran once with one seed. Variance between seeds is not measured yet.
- **Approximate emulation.** The A73 model is approximate: the rate and latency come from the earlier device logs, while jitter, drops and stalls are a model still to be calibrated against real captures.
- **Not a hand.** The S3 occluder is a cardboard sheet, not a hand.
