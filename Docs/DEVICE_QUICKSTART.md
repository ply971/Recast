# Device quickstart: Samsung Galaxy A73 5G

How to put a development build on the reference phone and run the device tests in [DEVICE_TESTS.md](../DEVICE_TESTS.md).

## One-time phone setup

1. **Developer options.** Settings, About phone, Software information, tap *Build number* 7 times. Enter your PIN.
2. **USB debugging.** Settings, Developer options, turn on *USB debugging*.
3. **Google Play Services for AR.** Open the Play Store and check that *Google Play Services for AR* is installed. If not, the app will offer to install it on first launch.
4. Connect the phone by USB. Accept the "Allow USB debugging?" prompt and tick *Always allow from this computer*.

## Check the computer sees the phone

`adb` was installed with the Android platform-tools. Open a **new** terminal so it is on the path, then run:

```
adb devices
```

You should see one device marked `device`. `unauthorized` means you have not accepted the prompt on the phone yet.

If `adb` is not found in a new terminal, use the full path:

```
"%LOCALAPPDATA%\Microsoft\WinGet\Packages\Google.PlatformTools_Microsoft.Winget.Source_8wekyb3d8bbwe\platform-tools\adb.exe" devices
```

## Detection models

Sprint 2 builds need the detection models inside the APK. They are not stored in git. Once per checkout, run:

```
./Tools/install-models.ps1
```

then build. The script downloads YOLOX-Nano and YOLOX-Tiny with hash checks and copies them into a gitignored folder that the build bundles. Without them the app still runs, and AI Vision reports "No detection model is installed".

## Get a build

Development APKs are built by `RealityForge > Build > Development Android APK` in the Unity editor, or from the command line (see the README "Build and test" section). The file lands in:

```
Builds/Android/RealityForge-dev-<shortHash>.apk
```

The `<shortHash>` in the file name is the git commit the build came from. The same hash is shown in the bottom-right corner of the main menu. Write it in every test report.

## Install and run

```
adb install -r Builds/Android/RealityForge-dev-<shortHash>.apk
adb shell monkey -p com.realityforge.ar -c android.intent.category.LAUNCHER 1
```

`-r` replaces an existing install and keeps its data. To test a first-run experience, uninstall first:

```
adb uninstall com.realityforge.ar
```

## Collect evidence

| What | How |
|------|-----|
| Screen video (max 3 minutes per file) | `adb shell screenrecord --time-limit 60 /sdcard/test.mp4` then `adb pull /sdcard/test.mp4` |
| Screenshot | `adb exec-out screencap -p > shot.png` |
| Live log | `adb logcat -s Unity` |
| Saved log file | Diagnostics export arrives with S1-T05 (debug overlay, "Export log") |

## What to test after each task

See [Docs/QA/PENDING_DEVICE_TESTS.md](QA/PENDING_DEVICE_TESTS.md). It lists every device test that still needs a human, in the order to run them, with the build hash to test.

## If something looks wrong

Copy this into a message to the agent:

```
Expected behavior:
Actual behavior:
Device / Android version / build hash:
Reproduction steps:
Logs attached (adb logcat output or exported log):
Video observations:
```
