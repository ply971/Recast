# CODING_STANDARDS

Applies to all agents and humans. Reviewers enforce these. A violation of a MUST rule is a BLOCKER or MAJOR finding.

## 1. Project and Unity hygiene

- MUST pin the Unity editor version and all package versions (manifest and lock file). MUST NOT upgrade Unity or any package unless the task says so.
- MUST NOT make manual-only Unity scene edits the sole source of truth. Use editor scripts, prefabs, ScriptableObjects and deterministic bootstrap scenes so an agent can rebuild the project.
- MUST NOT commit generated caches (`Library/`, `Temp/`, `Obj/`, `Logs/`, `UserSettings/`, build output).
- MUST NOT commit `.meta`-less assets. Keep `.meta` files committed and force text serialization.
- Model weights and large binaries go through Git LFS, after a license and size review. Record them in `Docs/THIRD_PARTY_ASSETS.md` or the model card.
- No cloud dependency for core gameplay. No network calls in the runtime.
- Every folder under `Assets/RealityForge/` has its own assembly definition. Namespaces follow `RealityForge.<Folder>`.

## 1a. Platform neutrality (Android and iOS)

- Game, world-model, navigation, UI and puzzle code MUST NOT contain `#if UNITY_ANDROID` or `#if UNITY_IOS`, or call `AndroidJavaObject`, Objective-C/Swift plugin APIs or platform-specific namespaces. Platform code lives only in adapters and build scripts (see ARCHITECTURE.md section 15).
- Use AR Foundation abstractions, not `ARCore*` or `ARKit*` types, outside `AR/`.
- No Android-only or iOS-only native plugins for core features. Any new native dependency needs a written note on how it works on the other platform.
- Do not assume a hardware back button, a quit button, Android storage paths or a filesystem layout. Use `Application.persistentDataPath`.
- Do not assume depth is available. Every depth consumer has the no-depth path.
- Add an EditMode test or CI check that fails if a banned platform symbol appears outside the allowed folders.

## 2. Architecture rules

- Gameplay code MUST depend on interfaces, never on concrete ML providers or AR Foundation types.
- Game folders MUST NOT contain detector, tracker or fusion logic.
- Dependencies point downward per [ARCHITECTURE.md](ARCHITECTURE.md) section 3.
- Public interfaces listed in ARCHITECTURE.md MUST NOT change outside the task that owns them.
- Prefer small, single-purpose classes. No god managers. No hidden global state beyond the service registry.
- Do not add third-party dependencies without a written justification in the PR.

## 3. C# style

- One public type per file. File name equals type name.
- `PascalCase` for types, methods, properties, events. `camelCase` for locals and parameters. `_camelCase` for private fields. `IPascalCase` for interfaces.
- `[SerializeField] private` over `public` fields.
- Nullable reference types on where the Unity version allows it. Otherwise guard explicitly.
- Do not use `Find*`, `GameObject.Find`, `SendMessage` or `Camera.main` in per-frame or gameplay code. Inject or cache references.
- Comments explain why, not what. XML doc comments on all public API.
- Format with the repo `.editorconfig`. CI runs the formatter and fails on drift.

## 4. Performance, hot paths

Camera-frame and per-frame code paths:

- MUST NOT allocate. No LINQ, no `new` collections, no string concatenation, no boxing, no closures, no `foreach` over non-struct enumerators. Justify and measure any exception.
- Reuse buffers, tensors, textures and lists. Pool overlays, proxies and debug renderers.
- Heavy work (inference, conversion) runs off the render-critical path where supported. Marshal results back to the main thread explicitly.
- Do not run the model every render frame. Throttle by settings.
- Cache component lookups. Avoid `GetComponent` per frame.
- Physics: rate-limit proxy updates, move through physics-safe APIs, avoid collider jitter with hysteresis.

## 5. Lifecycle and threading

- Every subscription has a matching unsubscription. Subscribe in `OnEnable`, unsubscribe in `OnDisable`, or scope to an explicit owner. Stale subscriptions are a BLOCKER.
- Mode enter/exit MUST be repeatable indefinitely without duplicated managers, cameras or listeners.
- Unity APIs are main-thread only. Any background thread hands data over through an explicit thread-safe queue.
- Use `IDisposable` for native buffers, tensors, render textures and Android resources. Dispose on teardown.
- Handle app pause/resume and permission changes.

## 6. Error handling and fallbacks

Every provider failure has a controlled fallback or a clear exit path. Never a silent failure and never a crash.

| Failure | Required behavior |
|---------|-------------------|
| Camera permission denied or revoked | Explain, offer re-request or settings, no crash |
| Device unsupported by ARCore | Unsupported-device screen |
| Depth unavailable or low quality | Plane-projected fallback, mark confidence reduced, surface it in debug |
| Model load failure | Diagnostic message, non-ML fallback screen |
| Tracking lost | User-facing recovery state, freeze not teleport |
| Stuck inference or stale observations | Watchdog metric, recover or degrade |

Null camera, null depth provider and null model must be handled explicitly.

## 7. Logging

- Use the structured logger only. `Debug.Log` in committed code is a MINOR finding, except inside the logger itself.
- Categories: App, AR, ML, World, Physics, Game, UI. Severities: Trace, Info, Warning, Error.
- No per-frame logging at Info or above.
- Logs must carry the build hash.

## 8. Debug overlays

All overlays sit behind a runtime setting and are OFF by default. Normal gameplay MUST NOT look like a CV demo. No critical action depends on debug UI. No debug view ships enabled.

## 9. Testing

- Every feature adds EditMode or PlayMode tests where feasible, and a device test case when hardware behavior is involved.
- Pure logic (world model lifecycle, relation rules, save schema, smoothing math, query filters, state machines) is EditMode and runs on every PR.
- Game logic tests use the mock world provider. No camera or ML dependency.
- Failure paths are tested with mocked providers (failure injection).
- Python ML tools have their own tests. Unity label map and Python label map are generated from one source.
- Do not weaken or delete a test to make CI pass. Fix the code or explain in the PR.
- Bug fixes ship with a regression test.

## 10. Git and PR rules

- No direct commits to `main`.
- Branch: `sprint-N/SN-TNN-short-slug`. One task per branch.
- Commits are small and describe the why. Never bypass hooks.
- PR description: files changed and why, tests run and results, known limitations, exact device verification steps.
- PRs stay small. No drive-by refactors, formatting churn or unrelated file changes.
- A PR that touches hardware behavior is not mergeable without device evidence: test log, screenshot or video, metric capture, or checklist.

## 11. Review severity

| Level | Meaning |
|-------|---------|
| BLOCKER | Crash, data loss, architecture violation, stale subscription, per-frame allocation in a hot path, missing fallback for a listed failure, failing acceptance criterion |
| MAJOR | Likely bug, missing test for new logic, thread-safety risk, unbounded growth |
| MINOR | Naming, small clarity issues. Never style rewrites of working code. |

Each finding gives `file:line`, failure mode, reproducible scenario, minimal fix.

## 12. Definition of a finished task

1. Acceptance criteria in the task file all hold.
2. Formatting, EditMode and (where reliable) PlayMode tests pass locally and in CI.
3. Unity batch-mode compile succeeds.
4. Docs updated where the task says so.
5. Handoff OUTPUT block filled in truthfully. Skipped or failing items are stated, not hidden.
6. Device test named in the task is listed for the human, with exact steps.
