# SakiViewShot User Guide

Unofficial FormShot rendering plug-in for Rhinoceros

[日本語](USER-GUIDE.ja.md) | [Developer guide](DEVELOPER.md)

An unofficial plug-in that adds a **SakiViewShot** display mode to Rhino 8 viewports (version 0.1.0).
Rendering is done by [FormShot](https://github.com/nodemode-dev/formshot) running on the same PC.

Messages and prompts shown by the plug-in are in **Japanese only**. This guide quotes them with translations.

## 1. Requirements

| Item | Requirement |
|---|---|
| OS | Windows |
| Rhino | Rhino 8.38 or later, running on .NET Core (the plug-in does not load if `SetDotNetRuntime` is set to .NET Framework) |
| FormShot | Verified with the 0.37.0 Windows portable build. The installers (setup / msi) are untested |

Testing was done with CPU rendering. GPU rendering has not been tested.

## 2. Installation

Follow the same steps on every PC.

1. Extract the FormShot portable zip anywhere you like.
2. Download `SakiViewShot-<version>.zip` from [Releases](https://github.com/k-s-saki/SakiViewShot/releases) and extract it to a folder you will not move. Keep `SakiViewShot.rhp` together with the files next to it.
   For a downloaded zip, first open its file properties and tick "Unblock" if the option is there.
3. Drag `SakiViewShot.rhp` onto the Rhino window, then restart Rhino.
4. Run `SVSOption` in Rhino and use `BackendPath` to select `formshot-engine-backend.exe`
   in the FormShot folder. You only need to do this once.

## 3. Usage

1. Choose **SakiViewShot** from the viewport title menu.
2. If FormShot is not running, it is started automatically without a window.
3. The image is complete when the counter in the bar below the view reaches its maximum (128/128 by default).
   The status text keeps saying 「レンダリング中」 (rendering) after completion.

While you move the camera, Rhino's normal display is shown; the FormShot image returns when you stop.
Changes to the model or materials are sent automatically once editing pauses.

### Status bar messages

| Message | Meaning |
|---|---|
| FormShot を起動中 | Starting the engine |
| シーンを送信中 | Sending the scene |
| レンダリング中 | Rendering, or rendering has finished |
| 別のビューで使用中 | Another view is using FormShot |
| Anything else | An error message, also printed on the command line |

### Saving images

`ViewCaptureToFile` saves after rendering has finished, and Rhino waits until then.
On the test PC (CPU, 128 samples) it took 25–60 seconds for sizes from 800×600 to 1312×621.

## 4. Commands

| Command | What it does |
|---|---|
| `SVSOption` | Settings (below). Pressing Enter applies them and reconnects |
| `SVSResync` | Reconnects and sends the whole scene again |
| `SVSOpenApp` | Stops the windowless engine and opens the FormShot app |

| Setting | Default | Description |
|---|---|---|
| `Samples` | 128 | Sample count (1–4096). More samples give less noise and take longer |
| `Denoise` | On | Denoises the finished image |
| `AutoFloor` | On | Places FormShot's floor at the lowest point of the model |
| `Output` | Linear | Color output. Switch it if the image looks washed out or too dark |
| `AutoStart` | On | Starts FormShot when it is not running |
| `BackendPath` | (empty) | Location of `formshot-engine-backend.exe` |

## 5. Operating notes

### The FormShot app and automatic start

Only one FormShot engine can run at a time.

- If you launch `FormShot.exe` directly while the engine started by the plug-in is running, it fails with
  "another copy of its engine holds its data folder". **Open it with `SVSOpenApp` instead.**
- If the FormShot app is already running, the plug-in uses it.
- The windowless engine exits when the Rhino that started it exits. The app does not.
- With the app open, it may compete for the render size. The plug-in sets the size again, but updates can be delayed.
- The app opens on its start screen. How to edit the scene received from Rhino in the app has not been verified.

### Your FormShot document is modified

The plug-in adds a Rhino group to the document open in FormShot, and changes the active camera and the floor height.
Objects deleted in Rhino become hidden in FormShot.
**If you are working on a project in the app, save it first.**

### Multiple views and multiple Rhino instances

- Only one view can render at a time.
- Two Rhino instances compete for the same FormShot scene. Use the SakiViewShot display mode in only one of them.

## 6. Supported features and limitations

### Geometry

- Render meshes of visible objects, including blocks, are sent. Hidden objects and layers are not.
- Curves, points and annotations do not appear.
- Extremely large meshes are skipped with a warning. Make the render mesh coarser.

### Materials

- Physically based: base color, metallic, roughness, opacity, emission, IOR, clearcoat and clearcoat roughness. Opacity below 0.5 is treated as glass.
- Other materials: diffuse color, gloss (converted to roughness) and transparency (above 0.5 is glass).
- Each object has one material.

### Camera

Perspective, parallel and two-point perspective are supported.

### Not supported

Textures; Rhino lights, environment and ground plane; per-face materials; clipping planes; object display colors; depth of field.
Lighting and background are FormShot's default studio.

### Not verified

Switching between two views, units other than millimetres, and the appearance of blocks and glass.

## 7. Troubleshooting

| Symptom | What to do |
|---|---|
| Looks the same as Shaded | If there is no status bar, the plug-in is not loaded. Check the state and path of SakiViewShot in `PlugInManager` |
| 「FormShot が起動していません」 (FormShot is not running) | Set `BackendPath`, or start FormShot |
| 「FormShot を起動できません」 (cannot start FormShot) | Check the logs in `%USERPROFILE%\FormShot\Logs` and make sure no other engine is running. It retries after 30 seconds |
| Image washed out or too dark | Switch `Output` in `SVSOption` |
| Image is stale or does not update | Run `SVSResync` |

Automatic start relies on an undocumented internal setting of FormShot and may stop working with another version.
In that case, set `AutoStart` to Off and start the FormShot app yourself before using the plug-in.

All communication stays on the local machine (127.0.0.1).

---

Rhinoceros is a registered trademark of Robert McNeel & Associates.
SakiViewShot is unofficial and is not affiliated with or endorsed by the developers of FormShot or by McNeel.
