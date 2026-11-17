# Free Builder saves

How saving and loading a Free Builder scene works, and when a re-scan is needed.

## For players

Tap **Saves** under the prop palette. There are four slots. Each slot has four buttons:

- **Save** stores the scene in that slot. If the slot already holds a scene, tap **Save** twice to save over it.
- **Load** replaces the current scene with the saved one.
- **Rename** changes the slot's name.
- **Delete** empties the slot. Tap it twice to confirm.

**Saved props are not pinned to the room.** A save remembers where each prop stood relative to the spot where AR started. When you reopen the app:

1. Start from about the same spot as before, facing the same way.
2. Scan the same desk (or the same ground) until it is found.
3. Scan the real objects your props rode on (a book, a cup and so on) until the app tracks them.
4. Load.

After loading:

- **Props on real objects ride again.** A prop that was bound to a real object is attached to a tracked object with the same name, for example any tracked book.
- **A missing real object leaves its prop unbound.** If no object with that name is tracked, the prop loads at its last known place. The hint and the edit panel say which object was missing, for example "Tower: book not found". Put the prop on such an object and tap **Bind**.
- **A different desk triggers "Re-scan may be required".** This shows when the desk is at a different height or place than in the save, or when no desk has been found yet. Props are put back at the current desk's height, but they may be in the wrong place across the desk. Re-scan, or move the props by hand.

## For developers

- **Files.** Saves live in `Application.persistentDataPath/builder/builder-<slot>.json`. The phone path is `/sdcard/Android/data/com.realityforge.ar/files/builder/`. Files are written atomically, to a temporary file that then replaces the real one (`Core/Settings/SlotStore.cs`).
- **Format.** The format is defined in `Gameplay/Builder/BuilderSave.cs`; the current version is `schemaVersion` 1.
  - Files without a version are migrated: a missing scale becomes 1.
  - Newer, damaged and empty files are refused with a message, and the current scene is left unchanged.
  - Props with unusable data are dropped and counted. At most 40 props are loaded.
- **What a save holds:**
  - prop transforms in AR session coordinates;
  - each binding as the real object's label and roles, its last known pose and the prop's offset from it;
  - the Builder's proxies and axes toggles;
  - the desk's centre and size, which are compared on load to decide whether to show "re-scan may be required".

  There are no live references and no AR anchor handles.
- **Not done.** AR anchors persisted across sessions (ARCore Cloud Anchors or local anchor persistence), which would line the room up automatically. Cloud sync is out of scope (S4-T02).
