# THIRD_PARTY_ASSETS

Every third-party asset, model and package that ships with the app is listed here with its licence. Replace anything unlicensed before release (S6-T05).

## Unity packages (pinned in Packages/manifest.json)

| Package | Version | Licence | Notes |
|---------|---------|---------|-------|
| com.unity.xr.arfoundation | 6.6.2 | Unity Companion License | AR Foundation |
| com.unity.xr.arcore | 6.6.2 | Unity Companion License | Android provider |
| com.unity.inputsystem | 1.20.0 | Unity Companion License | Input |
| com.unity.render-pipelines.universal | 17.3.0 | Unity Companion License | URP |
| com.unity.test-framework | 1.6.0 | Unity Companion License | Tests |
| com.unity.ugui | 2.0.0 | Unity Companion License | UI |
| com.unity.ai.inference | 2.6.1 | Unity Companion License | Inference Engine, runs the ONNX detector |

## Models

Not committed to git. Installed by `Tools/install-models.ps1`, hashes in `MLTools/models.lock.json`. Details in `Docs/MODEL_CARD.md`.

| Model | Source | Licence | Size | Status |
|-------|--------|---------|------|--------|
| YOLOX-Nano (ONNX) | Megvii-BaseDetection/YOLOX release 0.1.1rc0 | Apache-2.0 | 3.7 MB | Candidate, in the development APK |
| YOLOX-Tiny (ONNX) | same | Apache-2.0 | 20.2 MB | Candidate, in the development APK |

The About screen must credit YOLOX and include the Apache-2.0 notice before release (S6-T05).

## SimLab test-room models (editor only, never shipped)

Used only by the virtual test room (S3-T08). Downloaded from the original sites by `python Tools/sim_assets.py`, checked against SHA-256 hashes in `Tools/sim-assets.lock.json`, and stored in the gitignored `Assets/RealityForge/SimLab/ThirdParty/`. They are not in git and not in the APK: the SimLab assembly compiles only in the editor. ShareTextures forbids redistributing its files, which is why they are always fetched from ShareTextures itself.

| Asset | Source | Licence | Download | Detector class |
|-------|--------|---------|----------|----------------|
| WoodenTable_03 | [Poly Haven](https://polyhaven.com/a/WoodenTable_03) | CC0-1.0 | 1.9 MB | surface |
| multi_cleaner_bottle | [Poly Haven](https://polyhaven.com/a/multi_cleaner_bottle) | CC0-1.0 | 2.1 MB | bottle |
| book_encyclopedia_set_01 | [Poly Haven](https://polyhaven.com/a/book_encyclopedia_set_01) | CC0-1.0 | 3.9 MB | book |
| ceramic_vase_01 | [Poly Haven](https://polyhaven.com/a/ceramic_vase_01) | CC0-1.0 | 0.7 MB | vase |
| classic_laptop | [Poly Haven](https://polyhaven.com/a/classic_laptop) | CC0-1.0 | 3.2 MB | laptop |
| wooden_bowl_01 | [Poly Haven](https://polyhaven.com/a/wooden_bowl_01) | CC0-1.0 | 2.9 MB | bowl |
| food_apple_01 | [Poly Haven](https://polyhaven.com/a/food_apple_01) | CC0-1.0 | 1.3 MB | apple (not an app class: distractor) |
| bananas | [Poly Haven](https://polyhaven.com/a/bananas) | CC0-1.0 | 2.8 MB | banana (not an app class: distractor) |
| alarm_clock_01 | [Poly Haven](https://polyhaven.com/a/alarm_clock_01) | CC0-1.0 | 2.6 MB | clock |
| coffee_cup_1 | [ShareTextures](https://www.sharetextures.com/models/equipments/coffee-cup-1) | ShareTextures custom CC0 (no redistribution) | 4.8 MB | cup |

## Art, audio, fonts

None yet. Placeholders are Unity primitives or editor-generated.

## Free Builder props

None third-party. The ten props (robot, tower, ramp, portal, target, ball, crate, light, block, pillar) are built from Unity primitives by `Assets/RealityForge/Editor/BuilderAssetGenerator.cs`, with URP materials it creates (S4-T01).
