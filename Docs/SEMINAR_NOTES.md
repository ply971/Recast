# Seminar notes: RealityForge AR

Speaker notes for the seminar. They cover what the game is, how it is built, what was measured on the phone and what
is still unknown. Numbers here come from logs on the Samsung Galaxy A73 5G or from automated tests; each one says
which.

## 1. The idea in one sentence

The phone camera turns a real desk (or a floor or lawn) into a game level, and **real objects are part of the
level**: move a book and the robot's path, the enemies' route or the ball's bounce changes.

Three modes share one engine:

- **Free Builder**: sandbox physics on the real surface; save and load builds.
- **Tiny World**: a robot fetches energy cells and walks to a flag around real objects. Up to 3 stars.
- **Reality Defense**: tower defense where real objects shape the enemy route. 3 towers, 3 enemies, 5 waves.

## 2. Where the project changed course

The original plan (September 2026, six sprints) made an on-device ML detector the source of real objects:
camera frames, YOLOX object detection, tracking with stable IDs, depth fusion into 3D boxes.

Sprints 1 to 3 built that pipeline and ran it on the A73. It worked, but not well enough to carry a game:

- Detector latency on the phone was about 160 to 175 ms median per frame (YOLOX-Nano, section 4).
- Tracks changed ID when objects moved or were covered, by the owner's report.
- Box placement and alignment with the picture were not reliable enough to stand a game object on.

On 2026-11-17, with two weeks left, the owner cut the scope ([SHIP_PLAN.md](SHIP_PLAN.md)):

| Before | Now |
|--------|-----|
| ML detector is the only source of real objects | **Printed marker cards** and **tap-to-mark** |
| ML drives the game | ML kept in the code, **off by default**, shown as the optional AI Vision demo |
| Four modes | Three. Reality Puzzle cut |
| Desk only | Desk, plus a **Ground** mode for floor and lawn |

The game concept did not change. Only the way real objects enter the game changed.

**Point for the talk:** the layered architecture made this cheap. The games never knew where objects came from, so
replacing the source took days, not a rewrite.

## 3. Architecture

```
 Camera + ARCore (AR Foundation)
   |-- planes ---------------> desk / ground surface
   |-- image tracking -------> MarkerWorldFeeder  --\
   |-- tap on screen --------> Mark object tool  ----+--> ObjectRegistry (world model)
   '-- frames (optional) ----> AI Vision detector --/        |
                                                             v
                                       proxies, physics, navigation field
                                                             |
                                      Free Builder / Tiny World / Reality Defense
```

- **One world model.** Marker cards, marked boxes and (if switched on) AI detections all become entries in the
  same `ObjectRegistry`, with a position, size and tags such as `obstacle` and `cover`.
- **Games read only the world model.** Proxies give real objects colliders, the navigation field routes the robot
  and the enemies around them, and the games never reference AR or ML code.
- **Enforced layering.** One assembly per layer; EditMode tests fail the build if gameplay references `AR`,
  `Perception` or `Bootstrap`.
- **Marker cards.** Four cards per size. AR Foundation image tracking (ARCore Augmented Images; ARKit has the same
  feature) reports each card's pose. The block reaches from the card down to the surface, so a card on a book makes
  a book-sized block whatever the book's height.
- **Ground mode.** The AR origin is scaled so 4 m of real ground is one game unit. Gameplay code and tuning stay the
  same; the world is simply four times bigger. Ground cards are printed 18 cm wide so the phone can see them from
  standing height.
- **Everything generated from code.** Scenes, prefabs, game data and marker images are produced by editor scripts
  and a Python tool, so the project rebuilds without manual editor work.

## 4. What was measured on the phone (Galaxy A73 5G)

All from the owner's runs and adb logcat, 2026-09-30 to 2026-10-04. Full evidence:
[MODEL_BENCHMARK.md](MODEL_BENCHMARK.md) and [QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md).

| Build, setting | Samples | Median inference | Median latency | Median frame time |
|----------------|---------|------------------|----------------|-------------------|
| `2d0b5b1`, Nano / Balanced | 7 | 170.1 ms | 175.3 ms | 34.6 ms |
| `42ed2f9`, Nano / Quality | 3 | 155.4 ms | 160.1 ms | 37.1 ms |
| `fab1a0b`, Nano / Quality | 10 | 169.5 ms | 175.4 ms | 38.3 ms |
| `20d8f53`, Nano / Quality | 14 | 164.2 ms | 169.45 ms | 38.5 ms |

What this shows:

- On-device YOLOX-Nano runs at roughly 160 to 175 ms per frame on the A73's GPU, so detections come a few times a
  second, not every frame.
- With the detector on, average frame time was 35 to 39 ms, slightly above the 33 ms (30 FPS) budget.
- The scenes were not controlled, so these runs do not compare presets or models. No model-selection decision was
  made, and YOLOX-Tiny was never measured on the phone.
- **Tracking A/B (build `a1cd821`, 2026-10-04).** The owner compared the old and new tracking models on the phone.
  The world-space model kept tracks through occlusion and look-away where the old one lost them, so it became the
  default. This is the owner's judgement; the log had totals only, not a measured ID score.

## 5. What was tested without the phone

These are automated and repeatable. They are **not** evidence of behaviour on the phone.

- **Unit and integration tests.** Around 620 EditMode and 120 PlayMode tests (latest totals in
  [STATUS.md](STATUS.md)).
- **Simulated desk playthroughs.** A virtual desk with marker cards plays every mode end to end: Tiny World reaches
  the flag with all cells, Defense survives all five waves, Builder props settle, Ground mode scales the world.
- **Quality tour.** A test plays each feature, takes screenshots at phone (2400x1080) and tablet (2048x1536) sizes,
  and checks:
  - clipped text and touch targets under about 40 dp;
  - the Defense difficulty curve: an idle player loses at wave 2, zaps alone lose at wave 5, towers win;
  - the Tiny World robot's clearance from obstacles and any time it is stuck.

  It found and drove fixes for settings that did not fit a 20:9 screen, buttons below touch size, a too-bright Builder
  lamp and an overlapping debug overlay.

## 6. Limitations

- **Not verified on the phone:** marker card tracking, tap-to-mark, the three modes as shipped and Ground mode.
  The device tests (D12 to D16, D24, D25 in [DEVICE_TESTS.md](../DEVICE_TESTS.md)) are pending at the time of
  writing.
- **Marker cards need light and a flat card.** Glare, curled paper, dim rooms and very bright sun reduce tracking.
  Each card letter can be used once at a time, so four tracked objects at most, plus any marked boxes.
- **Marked boxes do not follow the real object.** Moving the real object means moving the box by hand. Only cards
  follow automatically.
- **Ground mode outdoors.** Plain grass and strong sun give ARCore few features. Physics gravity is not scaled with
  the world, so falling props look slower in Ground mode.
- **AI Vision** is a demo. Latency and ID stability (section 4) are not good enough to drive gameplay.
- **iOS** is not built. The code is platform-neutral and ARKit has image tracking, but no iOS build exists.

## 7. Demo plan

1. Desk mode, Tiny World: cards on two books, place robot and flag, then slide a book to open a shorter path.
2. Reality Defense: a card on a mug blocks the route. Build towers, zap enemies, move the mug mid-wave.
3. Free Builder: a ramp against a real box, drop balls.
4. Optional: AI Vision on, showing live boxes and the latency counter.
5. If the live demo fails, play the recorded fallback video.
