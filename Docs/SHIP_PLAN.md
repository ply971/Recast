# Ship plan: Sprint 7 (2026-11-17 to 2026-12-01)

The owner decided on 2026-11-17 to finish the project in two weeks with a smaller scope. This plan replaces the
remaining parts of Sprints 4 to 6. Where it conflicts with PROJECT_SPEC.md, SPRINTS.md or the older task files,
this plan wins.

## What changes

| Before | Now |
|--------|-----|
| Real objects come from an ML detector (YOLOX) with tracking and depth fusion | Real objects come from **printed marker cards** (AR image tracking) and **tap-to-mark** boxes. No ML needed to play |
| ML drives the game | ML stays in the code, **off by default**. AI Vision is an optional seminar demo. Its detections reach the game only when the setting "AI objects in game" is on |
| Four modes | **Free Builder, Tiny World, Reality Defense.** Reality Puzzle is cut |
| Sprint 6 evaluation of the detector | Cut. The seminar shows the marker-driven game, with AI Vision as an optional extra |
| Hand-ball stretch (spec 2.7a), S3-T11 | Cut |
| iOS | Still deferred. Code stays platform-neutral; ARKit supports image tracking too |

The concept stays the same: the phone camera turns the desk into the level. Real objects become obstacles,
platforms and tower bases. Moving a real object changes the game.

## How real objects work now

- **Marker cards.** Four printed cards (A to D, about 10 cm wide). Put a card on top of a book, box or cup. AR
  Foundation image tracking (ARCore Augmented Images, ARKit image tracking) follows the card. The world model gets
  a block that reaches from the card down to the desk, so any object height works. Moving the object moves the
  block, and paths and enemy routes update.
- **Tap-to-mark.** "Mark object" in a mode's setup: tap where a real object stands, adjust the block's size, and
  confirm. Marked blocks stay where they are until you drag or delete them.
- Both feed the same `ObjectRegistry`, so proxies, binding, navigation and the games need no changes.

## Tasks

| Task | What | Days | Depends on |
|------|------|------|-----------|
| S7-T01 | Marker cards and tap-to-mark feed the world model; ML off in gameplay by default; printable card sheet | 1 to 3 | main |
| S7-T02 | Tiny World playable: rescue the WIP controller, one level with objective and collectibles | 3 to 6 | S7-T01 |
| S7-T03 | Reality Defense playable: rescue the WIP core loop, 3 towers, 3 enemies, 5 waves | 6 to 9 | S7-T01 |
| S7-T04 | Product shell: menu without Puzzle, onboarding prompts, pause and restart, sounds, settings cleanup | 9 to 10 | S7-T02, S7-T03 |
| S7-T05 | Device pass on the Galaxy A73 (owner) and the fixes it finds | 11 to 12 | S7-T04 |
| S7-T06 | Release APK, demo video (owner records), README and seminar notes | 13 to 14 | S7-T05 |

## What only the owner can do

1. Keep the Unity licence active (Unity Hub, signed in). Batch mode refuses to run without it.
2. Print the marker sheet (`Docs/Markers/`, generated in S7-T01) at 100% scale.
3. Run the device checks on the A73 on days 4, 9 and 11 to 12, and report what you see.
4. Record the fallback demo video at the end.

## Rules that still apply

- Nothing about the camera, tracking or feel on the phone is verified until the owner runs it on the phone.
- Small branches per task, merged to `main` locally, nothing pushed unless the owner asks.
