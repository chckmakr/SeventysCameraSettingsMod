# Seventy's Camera Settings — 2.2.0

Spectator / free camera for Gorilla Tag, rebuilt for the current Unity 6 game
build (Unity 6000.2.9f1, December 2026 patch) and shipped as a single BepInEx
plugin DLL. No Utilla, no TMPLoader, no UniverseLib, no external UI bundle
install.

Original mod: [SeventysCameraSettingsMod](https://github.com/7Seventy0/SeventysCameraSettingsMod) by 7Seventy0.

## Install

1. Install **BepInEx 5.4.23.6 (x64)** into the Gorilla Tag folder
   (`BepInEx_win_x64_5.4.23.6.zip` → `winhttp.dll`, `doorstop_config.ini`, `BepInEx/`).
   Launch the game once so BepInEx builds its folders, then close it.
2. Drop `SeventysCameraSettingsMod.dll` into:
   `Gorilla Tag/BepInEx/plugins/`
3. Launch the game. The panel appears on the right side of the desktop view.

## What changed in 2.2.0

- **Fixed for the current Gorilla Tag patch.** The new LCK tablet prefab ships
  a `MonitorOutputController` that copies the active LCK camera's position,
  rotation and field of view onto the game's `Shoulder Camera` every frame,
  and toggles its `CinemachineBrain`/culling mask through camera-state events.
  The mod now installs a Harmony guard on that controller's entry points while
  it is enabled, so the LCK tablet can no longer hijack or fight the spectator
  camera. The guard is installed by type/method name and logs cleanly if a
  future patch renames the component.
- **Cinemachine fully parked.** The `CinemachineBrain` on the shoulder camera
  is disabled alongside the existing `CM vcam1` deactivation, and the shoulder
  camera is resolved through `GorillaTagger.Instance.thirdPersonCamera` with a
  scene scan fallback.
- **Lifecycle hardening.** Boot-loop coroutine restarts cleanly on plugin
  disable/enable, initialization errors are caught and retried, the spectator
  model loader is guarded against duplicate loads/reloads, and Harmony patches
  are removed when the plugin is disabled or destroyed.
- **Panel layout fixed.** The window is now 760 px tall so the whole CAMERA
  tab (all six sliders, all four toggles and both reset buttons) fits inside
  the panel instead of spilling under the footer.
- **CAST tab upgraded.** Shows up to 12 players (up from 9), with buttons and
  status positioned dynamically from the row count. Room-code input accepts
  longer codes (up to 32 characters).
- **UI cleanup.** When the game brings its own EventSystem online, the mod
  disables its temporary EventSystem instead of leaving two running and
  double-processing pointer input; the panel stops polling/refreshing while
  hidden; tab selection is bounds-checked; help tab lists the `0` first-person
  shortcut.
- **Settings polish.** Invalid/NaN values are sanitized on load, the config is
  flushed on disable and application quit, and `rotationSmoothing`/`timeScale`
  are applied consistently during initialization and UI rebinds.
- **Camera cleanup.** Removed dead locals in `FlyCamera.Update`, fixed the
  `ENTER`/free-cam exit paths to restore the shoulder-camera offset instead
  of leaving the camera wherever the head/rig left it, made arena auto-cam
  scan its own waypoint list instead of every `Point` in the scene each frame,
  and waypoints are cleaned up when the camera rig is destroyed.
- **Smoothing and FOV untouched.** The original math is preserved exactly:
  first-person `Lerp(..., smoothing * 1.6f)`, look-at `Slerp(..., smoothing)`,
  mouse-wheel ±5 FOV steps clamped to 5–165, the `0.08f` FOV smoothing lerp,
  and `Reset FOV` returning to the captured stock lens.

## What changed in 2.1.0

- **Casting fixed.** Key `1` used to land on the *second* player because the
  literal key number was passed straight into the rig array; indices are now
  zero-based and clamped against the real list length, so every slot is
  reachable. Rigs are filtered (local rig, offline rigs, inactive and
  headless rigs are skipped) and a scene-wide fallback scan keeps the list
  alive if the `GorillaParent` hierarchy changes.
- **Casting no longer fights first person.** A cast clears `firstPerson` and
  `freecam` before re-parenting, so the first-person branch can't steal the
  parent back on the next frame. `ENTER` and `0` release the cast.
- **Casting is validated every frame.** If the cast player leaves or their rig
  dies, the camera re-parents to the shoulder rig instead of hanging off a
  destroyed transform.
- **New CAST tab.** Live list of everyone in the room, click a player, then
  `CAST BODY`, `CAST HEAD` or `RELEASE`. Clicking a row also points Look At
  and Arena Auto-Cam at that player.
- **Smoothing back to og src.** Single `CAMERA SMOOTHING` slider feeding the
  original raw per-frame alpha straight into the lerps (`smoothing * 1.6f` for
  first-person position, `smoothing` for look-at). No split slider, no
  adaptive filter, no time-based rate — exactly how 1.0.7 did it.
- Cast travel time is 0.45 s instead of 3 s, so the camera arrives when you
  press the key.

## What changed in 2.0.1

- Roll Lock now applies in first person too (and in freecam); it is a plain
  world-roll cancel in `LateUpdate`, so pitch/yaw tracking is untouched.
- Audio fix: the mod no longer adds, grabs or toggles any `AudioListener`.
  The previous build could disable the game's listener on the shoulder camera
  rig, which muted the whole game.
- Smoothing restored to the original script's math
  (`Lerp(..., smoothing * 1.6f)` and `Slerp(..., smoothing)`).

## What changed in 2.0.0

- Utilla removed. Initialization is self-contained: the plugin waits for
  `GorillaTagger.Instance.offlineVRRig`, `Camera.main` and the game's
  `Shoulder Camera`, then attaches and rebinds automatically across scene loads.
- UI rebuilt in code (UGUI + the game's `Unity.InputSystem`) instead of the old
  Unity 2019 asset-bundle canvas. New tabs, theme, live camera readout, room
  join and keybind reference.
- Added **Roll Lock** — levels the horizon while spectating without touching
  movement, FOV, spectate or waypoint logic.
- Settings auto-save to `BepInEx/config/SeventysCameraSettingsMod.json`
  (0.75 s debounce after the last change) and load on startup.
- The old `Assets/scsm` bundle is still embedded, but only as an optional
  source for the `GorilaSpectator` body model. If the 2019-era bundle fails to
  load on Unity 6, the mod keeps running with no model.
- Room join uses the current `PhotonNetworkController.AttemptToJoinSpecificRoom(code, JoinType.Solo)`.

## Keybinds

| Key | Action |
| --- | --- |
| TAB | Show / hide the panel |
| F1 | Toggle free camera (private rooms only) |
| ENTER | Toggle first-person view |
| 0 | Jump straight into first-person view |
| Mouse wheel | Field of view (not over the panel) |
| W A S D | Move the camera |
| SPACE / CTRL | Move up / down |
| Shift | Speed boost while moving |
| Arrow keys | Rotate the camera |
| Z | Reset camera rotation |
| 1 – 9 | Cast to player, body view |
| Shift + 1 – 9 | Cast to player, head view |
| Ctrl + 1 – 9 | Point Arena / Look At at player |
| P | Place waypoint (free camera) |
| O | Run waypoint route |
| I (hold) | Delete waypoints |

## Config

`BepInEx/config/SeventysCameraSettingsMod.json`

Stores FOV, move/rotation speed, near clip, smoothing, rotation smoothing,
time scale, toggles (look-at, arena, model, roll lock), panel visibility and
window position, room code and track target. Delete the file to reset to defaults.

## Build

```powershell
dotnet build -c Release
```

Output: `bin/Release/SeventysCameraSettingsMod.dll`.

The csproj expects:

- `libs/BepInEx/core/` — `BepInEx.dll` + `0Harmony.dll` (copy from a BepInEx 5.4.23.6 install)
- `C:\Program Files (x86)\Steam\steamapps\common\Gorilla Tag\Gorilla Tag_Data\Managed`
  (override with `-p:GameManagedPath=...`)

Target framework is `netstandard2.1`; the game ships the matching
`netstandard.dll` facade.
