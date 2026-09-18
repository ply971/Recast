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

## Art, audio, fonts

None yet. Placeholders are Unity primitives or editor-generated.
