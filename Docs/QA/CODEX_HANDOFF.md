You are continuing work on RealityForge AR (Unity 6000.3.24f1, AR Foundation 6 + ARCore, Android-first, on-device ML with Unity Inference Engine). Read AGENTS.md, CLAUDE.md, CODING_STANDARDS.md, ARCHITECTURE.md and Docs/STATUS.md first; their rules apply to you.

## Where to work

- Active worktree: D:/Unity/work/recast-s3 on branch `sprint-3/S3-T01-world-model-registry`. Latest commit: 2d0b5b1. Nothing on this branch is merged to main or pushed. Do not push or merge unless the owner asks.
- The owner's other checkout (C:/Users/Ahmed Magdy/Documents/GitHub/Recast, branch fix/android-opengles3) has their uncommitted PROJECT_SPEC.md edits. Do not touch it.
- D:/Unity/work/recast-s2-t06 holds your own earlier S2-T07 work (uncommitted). Leave it unless asked.
- A Unity editor may be open on D:/Unity/work/recast-s3. Batch-mode Unity cannot open the same project while the editor has it open. Either use the open editor or ask the owner to close it, then use `Tools/run-unity.ps1` (EditMode needs `-WithGraphics` for the real-model tests).
- Unity.exe: D:/Unity/Editors/6000.3.24f1/Editor/Unity.exe. adb: %LOCALAPPDATA%/Microsoft/WinGet/Packages/Google.PlatformTools_Microsoft.Winget.Source_8wekyb3d8bbwe/platform-tools/adb.exe. Reference phone: Samsung Galaxy A73 (SM-A736B, Android 14), serial R5CTB1JX1VH, Wi-Fi adb at 172.17.1.189:5555 (USB drops often; prefer Wi-Fi adb).

## State (all automated tests green at 2d0b5b1: 424 EditMode, 56 PlayMode)

Sprint 3 is code-complete on the branch:
- S3-T01 world model (ObjectRegistry, stable IDs, movement states, MockWorldProvider), S3-T02 physics proxies (ProxyManager, desk collider), S3-T03 perception feeder + "Drop ball" tester, S3-T04 binding (BindingService), S3-T05 input (InteractionInput, touch gestures, hand = interface + mock only), S3-T06 navigation (NavGrid + GridPathfinder A*, NavigationField, PathProbe using the first two placed cubes).
- A code review found 10 defects; all fixed with regression tests (commit 04faa9b) plus a rotation-hold bug (04369c7).
- Editor test bench: menu "RealityForge > Play With AR Simulation" runs AR Foundation XR Simulation in the editor (opt-in; normal Play and tests keep no-AR behaviour).
- Decisions recorded in Docs/PROJECT_DECISIONS.md (navigation grid chosen with measured NavMesh comparison; hand tracking interface-only; MCP tool).

New perception method ("Surprise-Gated Object Fusion"), design in Docs/RESEARCH/PERCEPTION_METHOD.md:
- Done, step 3: ego-motion aware tracking. `ReprojectionPredictor` predicts track boxes from 3D position or camera rotation (commit 7d64fed). `IViewProjector.TryWorldToImageUv` was added.
- Done, step 4 first version: `SurpriseGate` decides when to run the detector (commit 2d0b5b1). The preset rate is now a ceiling, with a 2 s discovery floor. The perf log line now includes gate_runs, gate_skips and gate_cost_ms.
- Everything so far is verified in simulation only. Nothing is measured on a phone.

## Next tasks, in order

1. **Build and install.** An APK build may already be in `Builds/Android/` (newest file; it should be named after commit 2d0b5b1). Otherwise build with RealityForge > Build > Development Android APK. Install with `adb -s 172.17.1.189:5555 install -r -t <apk>`, then launch.
2. **Phone measurements (method step 1).** On the A73, capture `adb logcat -s Unity` while the owner uses Free Builder with AI Vision on for 2 to 3 minutes: still desk, slow pan, moving a cup. Record the `[ML] perf` lines: hz, infer_ms, latency_ms, created, gate_runs and gate_skips. Compare against the earlier fixed-rate numbers (~150 ms Nano, ~7 Hz, many created tracks). Write the results into Docs/RESEARCH/PERCEPTION_METHOD.md and Docs/MODEL_BENCHMARK.md. Also run device tests D04, D06 and D20 from Docs/QA/PENDING_DEVICE_TESTS.md with the owner.
3. **Tune the gate** from those logs (SurpriseSettings in PerceptionDriver). Do not claim improvements without the numbers.
4. **Method step 2: VIO-prompted metric depth.** Add an ARPointCloudManager-based feature-point provider behind a Core interface (only AR/ may reference AR Foundation). Add a small relative-depth model, candidate Depth Anything V2 Small; verify its licence and size first, following CODING_STANDARDS.md. Solve scale and shift per keyframe against the feature points with RANSAC plus least squares, and use the residual as uncertainty. Measure on the phone.
5. **Remaining method pieces:** photometric surprise term, crop inference, evaluation harness (docs section 6).
6. **Quality and look-and-feel pass** the owner asked for: a design system (font, colours, rounded cards, icons, transitions, safe areas), main menu and AR HUD redesign, placement reticle, plane visuals, haptics and sound. Verify every screen in the editor with Play With AR Simulation and screenshots.
7. **Sprint 4** (Free Builder, Tiny World) after the Sprint 3 device gate (D04, D06).

## Rules and quirks that bit us

- Commit in small steps with messages that say why. Report only real test output. Say "not verified on device" for anything that needs the phone.
- Unity scenes and prefabs are generated by editor scripts (SceneGenerator, ArAssetBuilder). Change the scripts, then regenerate. Never hand-edit the YAML.
- `ObjectRegistry.Tick` loses objects not seen for 4 s (StaleSeconds). Keep perception running (PerceptionDemand) while games need objects.
- Allocation tests must store `GC.GetAllocatedBytesForCurrentThread() - before` in a local before calling Assert, or the boxing is counted.
- PlayMode test teardowns must call `TestScenes.UnloadAll()`, or leftover mode scenes attach to the next test's world.
- Keep Project Settings > Editor > Enter Play Mode options at "reload domain and scene". Skipping the reload caused stale-state bugs.
- An out-of-editor compile check is possible: see the owner's scratch CompileCheck.csproj approach (dotnet build of Assets/RealityForge/**/*.cs against Editor/Data/Managed/UnityEngine/*.dll plus Library/ScriptAssemblies/Unity*.dll).
- Model files are not in git. Run Tools/install-models.ps1 on a fresh checkout.
- For 3D model generation the owner chose AI generation (Meshy or Tripo). They will enter the API key in Unity's MCP for Unity settings. Never ask for the key in chat.

Finish each task with the four-part handoff from AGENTS.md: files changed and why, tests run and results, known limitations, and exact device verification steps.
