# RealityForge AR

An augmented reality game for Android phones. Your desk, or a patch of floor or lawn, becomes the level. Real
objects become part of the game: a book is a wall the robot walks around, a mug is a rock the enemies must go round,
and moving the real object changes the level while you play.

Three modes:

| Mode | What you do |
|------|-------------|
| **Free Builder** | Place props (ramps, balls, crates, towers, lights) on the real surface. Balls roll off ramps and bounce off real objects. Save a build and load it later. |
| **Tiny World** | Put down a robot and a flag. The robot collects energy cells on its way to the flag and walks around real objects. Move the objects to open a shorter path and earn up to 3 stars. |
| **Reality Defense** | Put down the Core and an enemy portal. Build Blaster, Sniper and Mortar towers, start the waves and tap enemies to zap them. Real objects block the enemies' route. Five waves. |

Real objects reach the game in two ways:

- **Marker cards.** Print the cards and put one on top of a book, box or cup. The phone tracks the card, and the game
  treats everything under it as a solid block, down to the table or ground.
- **Mark object.** In any mode, tap *Mark object*, tap where a real object stands, set its size and confirm.

There is also an optional on-device AI object detector (AI Vision). It is off by default and is not needed to play.

## Install on a phone

You need an Android phone that supports ARCore (Google's "ARCore supported devices" list) and *Google Play Services
for AR*. The reference phone is a Samsung Galaxy A73 5G.

1. Copy the APK (`RealityForge-<version>-<hash>.apk`) to the phone, or install it from a computer:
   ```
   adb install -r RealityForge-<version>-<hash>.apk
   ```
2. On the phone, allow installs from the source you used (Files app or browser) if Android asks.
3. Open **RealityForge AR** and allow the camera.

The app does not use the internet. Settings shows the version and build hash; quote them in any bug report.

## Print the marker cards

| Where you play | File | Print |
|----------------|------|-------|
| Desk or table | [Docs/Markers/marker-cards-A4.pdf](Docs/Markers/marker-cards-A4.pdf) | Cards A to D on one A4 page, 10 cm wide |
| Floor or lawn | [Docs/Markers/ground-cards-A4.pdf](Docs/Markers/ground-cards-A4.pdf) | Ground cards A to D, one per A4 page, 18 cm wide |

- Print at **100% / actual size**, not "fit to page". The game uses the printed size to measure distance.
- Matte paper works better than glossy. Glare stops the phone seeing the card.
- Keep the card flat. Tape it to a piece of cardboard if it curls.
- Put a card on top of an object, face up. The block reaches from the card down to the surface, so any height works.
- Each card letter can only be used once at a time.

## Play

1. Pick a mode. A short intro explains it. You can turn the intros back on in Settings.
2. Point the phone at the desk (or the ground) and move it slowly until the surface lights up.
3. Lay cards on objects, or use *Mark object*.
4. Follow the mode's hint line at the bottom of the screen.

**Desk or ground.** Settings, *Play area*:

- **Desk** (default): the level is about the size of a desk.
- **Ground**: everything is four times bigger, for 3 to 4 metres of floor or lawn. Use the ground cards. Outdoors,
  play in shade or on a cloudy day; strong sunlight and plain grass give the phone little to track.

**Settings** also has the difficulty preset, volume, text size, reduced motion, high-contrast outlines and haptics.
*Developer options* shows extra tools (AI Vision, hand tracking beta, log export) and a debug overlay.

## Build from source

**Editor:** Unity `6000.3.24f1` (revision `4e7b9b5b6244`), pinned in `ProjectSettings/ProjectVersion.txt`. Do not
upgrade without a task that says so. Install it through Unity Hub with **Android Build Support** (Android SDK & NDK
Tools, OpenJDK).

**Pinned packages** (`Packages/manifest.json` and `packages-lock.json`): AR Foundation 6.6.2, Google ARCore XR Plugin
6.6.2, Input System 1.20.0, Universal RP 17.3.0, Test Framework 1.6.0, uGUI 2.0.0.

**First time on a fresh clone**

```
git lfs install
git lfs pull
```

Open the folder in Unity Hub with the pinned editor. The first import takes a few minutes. The repo never contains
`Library/`. Scenes are generated from code: `RealityForge > Setup > Generate Scenes`.

**Builds** (editor menu `RealityForge > Build`, or batch mode):

| Build | Menu | Batch method | Output |
|-------|------|--------------|--------|
| Release | Release Android APK | `RealityForge.Editor.BuildScript.BuildReleaseApkBatch` | `Builds/Android/RealityForge-<version>-<hash>.apk` |
| Development | Development Android APK | `RealityForge.Editor.BuildScript.BuildDevelopmentApkBatch` | `Builds/Android/RealityForge-dev-<hash>.apk` |

The release build is not debuggable and has no INTERNET permission; the build checks the merged Android manifest and
fails if either is wrong. The development build adds the profiler connection and strict mode for device testing.

```
$UNITY = "D:\Unity\Editors\6000.3.24f1\Editor\Unity.exe"

# Release APK
& $UNITY -batchmode -nographics -quit -projectPath . -buildTarget Android -executeMethod RealityForge.Editor.BuildScript.BuildReleaseApkBatch -logFile build.log

# EditMode tests
& $UNITY -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults Docs/TestResults/editmode.xml -logFile tests.log

# PlayMode tests
& $UNITY -batchmode -nographics -projectPath . -runTests -testPlatform PlayMode -testResults Docs/TestResults/playmode.xml -logFile tests.log
```

`Unity.exe` is a GUI program, so PowerShell returns immediately. Start it with `Start-Process -PassThru` and wait for
the process, or watch the log and results file. `Tools/run-unity.ps1` wraps this.

**Release signing.** Without a keystore set in Player Settings, Unity signs with the debug key. That is fine for
installing by hand. A Play Store upload needs your own keystore.

**AI Vision models (optional).** The detector models are not in git. `./Tools/install-models.ps1` downloads them with
hash checks into a gitignored folder that the build bundles. Without them the game plays normally and AI Vision says
no model is installed.

**Marker images.** `python Tools/make_marker_cards.py` regenerates the card images and PDFs. The card images in the
project and the printed sheets must come from the same run.

## Test without a phone

- **Simulated Desk** (`RealityForge > Play With Simulated Desk`): plays the game in the editor on a virtual desk with cards.
- **PlayMode playthroughs** (`Tests/PlayMode/SimulatedDeskPlaythroughTests.cs`) finish every mode end to end.
- **Quality tour** (`Tools/run-quality-tour.ps1`, see [Docs/QUALITY_TOUR.md](Docs/QUALITY_TOUR.md)) plays each feature,
  takes phone- and tablet-sized screenshots and reports layout, touch-target and balance problems.

None of this is evidence for the phone. Camera alignment, tracking, lighting and performance are only known after
the device tests in [DEVICE_TESTS.md](DEVICE_TESTS.md).

## Code layout

One assembly per folder under `Assets/RealityForge/`, enforced by `Tests/EditMode/LayeringTests.cs`:

- `Core` holds the provider interfaces and data contracts, so game code never references `AR` or `Perception`.
- Only `AR` references AR Foundation. `WorldModel` (the `ObjectRegistry` of real objects) depends on `Core` only.
  Gameplay assemblies never reference `AR`, `Perception` or `Bootstrap`.
- `Bootstrap` is the composition root that wires implementations to interfaces.
- `Shell` holds the AR experience shared by all modes: camera permission, session start, coaching, placement.
- The `Physics/` folder builds `RealityForge.PhysicsProxies`; a namespace `RealityForge.Physics` would shadow
  `UnityEngine.Physics`.

Marker cards, marked objects and (when enabled) AI detections all feed the same `ObjectRegistry`. Proxies,
navigation and the three games read only from it.

## Project documents

| File | Purpose |
|------|---------|
| [Docs/SEMINAR_NOTES.md](Docs/SEMINAR_NOTES.md) | Architecture, what was measured, limitations |
| [Docs/SHIP_PLAN.md](Docs/SHIP_PLAN.md) | The final two-week scope. It overrides older plans where they differ |
| [PROJECT_SPEC.md](PROJECT_SPEC.md) | Original game design document |
| [ARCHITECTURE.md](ARCHITECTURE.md) | Layers, contracts, state machine, budgets |
| [CODING_STANDARDS.md](CODING_STANDARDS.md) | Rules for code, Unity, performance, tests |
| [AGENTS.md](AGENTS.md), [CLAUDE.md](CLAUDE.md) | Instructions for AI coding agents |
| [SPRINTS.md](SPRINTS.md), [TASKS/](TASKS/) | Sprint plan and one file per task |
| [ACCEPTANCE_TESTS.md](ACCEPTANCE_TESTS.md), [DEVICE_TESTS.md](DEVICE_TESTS.md) | Definition of done; tests on the phone |
| [Docs/DEVICE_QUICKSTART.md](Docs/DEVICE_QUICKSTART.md) | Putting a development build on the phone and collecting evidence |
| [Docs/STATUS.md](Docs/STATUS.md), [Docs/PROJECT_DECISIONS.md](Docs/PROJECT_DECISIONS.md) | Progress log and decision log |

## Licence and third-party assets

See [Docs/THIRD_PARTY_ASSETS.md](Docs/THIRD_PARTY_ASSETS.md) and [Docs/MODEL_CARD.md](Docs/MODEL_CARD.md).
