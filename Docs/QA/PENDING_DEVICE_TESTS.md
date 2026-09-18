# Pending device tests

The automated gates (EditMode, PlayMode, format) pass for everything merged. These tests **cannot** be run by an agent because they need the reference phone (Samsung Galaxy A73 5G). Until a test is marked PASS with evidence, the behaviour it covers is **not verified on a device**.

Test definitions: [DEVICE_TESTS.md](../../DEVICE_TESTS.md). Setup and commands: [DEVICE_QUICKSTART.md](../DEVICE_QUICKSTART.md).

Record each result with the evidence template in DEVICE_TESTS.md and change the status here.

| Test | Task | What it proves | Status | Build hash | Evidence |
|------|------|----------------|--------|------------|----------|
| D09 Permission flow | S1-T04 | Deny, permanent deny, re-enable and revoke are handled without a crash | PENDING | | |
| D01 Scan and place | S1-T04 | Camera opens, a desk plane is found, markers stay anchored while you walk around | PENDING | | |
| Sprint 1 checklist: settings persist | S1-T03 | Settings survive closing and reopening the app | PENDING | | |
| Sprint 1 checklist: back button | S1-T03 | Back closes a dialog, then pauses, then asks before leaving | PENDING | | |
| Sprint 1 checklist: 20 enter/exit cycles | S1-T03 | No duplicated cameras, managers or event spam on the real device | PENDING | | |
| Sprint 1 checklist: APK installs from clean build | S1-T02 | Build pipeline output installs and launches | PENDING | | |
| Debug overlay | S1-T05 | Settings, Debug overlay shows FPS, AR state, planes, memory and the build hash. Off by default on a fresh install | PENDING | | |
| Log export | S1-T05 | Settings, Export log opens the share sheet and saves a file. The header names the build hash and device. Also readable with `adb pull /sdcard/Android/data/com.realityforge.ar/files/logs/` | PENDING | | |

## Sprint 1 exit gate

Passes when every row above is PASS. See ACCEPTANCE_TESTS.md, "Sprint 1".
