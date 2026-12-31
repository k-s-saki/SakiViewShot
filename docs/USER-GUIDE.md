# SakiViewShot User Guide

Unofficial FormShot rendering plug-in for Rhinoceros

[日本語](USER-GUIDE.ja.md) | [Developer guide](DEVELOPER.md)

An unofficial plug-in that adds a **SakiViewShot** display mode to Rhino 8 viewports (version 0.1.4).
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
| `SVSEnvironment` | Sends Rhino's background, environment, sun and lights to FormShot ([usage](#background-and-lighting)) |
| `SVSSave` | Saves the FormShot document as `.fshot` ([usage](#continuing-in-formshot)) |
| `SVSResync` | Reconnects and sends the whole scene again |
| `SVSOpenApp` | Stops the windowless engine and opens the FormShot app |
| `SVSMaterials` | Creates Rhino material files from FormShot's presets ([usage](#formshot-materials)) |

| Setting | Default | Description |
|---|---|---|
| `Samples` | 128 | Sample count (1–4096). More samples give less noise and take longer |
| `Denoise` | On | Denoises the finished image |
| `Output` | Linear | Color output. Switch it if the image looks washed out or too dark |
| `AutoStart` | On | Starts FormShot when it is not running |
| `BackendPath` | (empty) | Location of `formshot-engine-backend.exe` |
| `Log` | Off | Records a log for investigating problems ([how to](#logging)) |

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

- The "Emission" material type glows with its color and intensity. Textures on this type are not sent.

### Textures

Textures on a material are sent to FormShot.

| Rhino slot | In FormShot |
|---|---|
| Base color (color in a basic material) | Base color |
| Metallic, roughness, specular | Same |
| Opacity, alpha | Opacity |
| Emission | Emission (multiplied by the emission multiplier) |
| Clearcoat, clearcoat roughness | Same |
| Sheen | Fuzz weight |
| Subsurface, subsurface color | Same |
| Bump | Normal if it is a normal map, otherwise a height map |

- Repeat, offset, rotation, object mappings such as box mapping, texture amount and procedural textures (sent as images) are supported.
- One material has one placement (repeat and so on). If its textures differ, the first texture's placement is used.
- Textures with WCS or environment projection are applied with UVs.
- A bump texture is treated as a normal map if Rhino says so, or if the image is blue-violet overall.
- Bump strength does not exactly match Rhino.
- Not sent: specular tint, sheen tint, anisotropy, subsurface radius, IOR, opacity roughness, ambient occlusion, displacement, clearcoat bump, and transparency of a basic material. A warning appears on the command line.
- FormShot preset materials (`SVSMaterials`) do not use textures from Rhino.

### FormShot materials

The presets bundled with FormShot (metals, paints, glass, fabrics and more) can be assigned to Rhino objects.

1. Set `BackendPath` in `SVSOption`.
2. Run `SVSMaterials`. It creates `Documents\SakiViewShot Materials\<category>\<name>.rmtl` (325 files with 0.37.0).
3. Drag an `.rmtl` file from Explorer onto an object in Rhino.
   You can also add that folder to Rhino's Libraries panel and drag from there.

- Rendering uses the preset inside FormShot. Patterns such as paint flakes appear only in the FormShot image.
- Rhino's shaded display and previews are only an approximation based on color, roughness and so on.
- Changing the color or other values of these materials in Rhino does not affect the FormShot image. To tune a material yourself, create a new physically based material in Rhino.
- A preset is recognised by `formshot:<ID>` in the material's notes. Removing the note turns it into an ordinary material.
- Running `SVSMaterials` again overwrites files with the same name.
- If FormShot does not have a preset (a different version, for example), a warning is shown and the approximate values are rendered.

### Camera

Perspective, parallel and two-point perspective are supported.

### Not supported

Per-face materials; clipping planes; object display colors; depth of field.

### Continuing in FormShot

1. Set the viewport display mode to SakiViewShot.
2. Run `SVSSave` and choose where to save. Wait for the "saved" message (「保存しました」).
3. Open the `.fshot` file in the FormShot app.

- The model, materials, textures and camera are saved. The camera framing follows the Rhino viewport, so a FormShot view of a different shape shows a different area.
- Changes made in FormShot do not come back to Rhino.
- You can also adjust in the FormShot app opened with `SVSOpenApp`, but working in Rhino may overwrite the camera and other settings.

### Environment image direction

Rotation made with the horizontal offset of the environment texture is applied (run `SVSEnvironment` again). Texture rotation (X, Y, Z) is not. Depending on the view direction, the image can differ from Rhino by a few tens of degrees.

### Ground plane

Rhino's ground plane settings are applied automatically (no `SVSEnvironment` needed).

| Rhino ground plane | In FormShot |
|---|---|
| Off | No floor |
| Shadows only (default in a new document) | Transparent floor that catches shadows |
| Showing a material | A large plane with that material (texture size, offset and rotation included) |

- The height is the lowest point of the model when automatic, otherwise the value you set.
- A near-mirror material shows reflections of the objects, so it looks more reflective than Rhino's Rendered view.
- Views from below the ground do not match Rhino.

### Background and lighting

By default you get FormShot's studio. Run `SVSEnvironment` and press Enter to send Rhino's current settings.
**Run it again after changing them in Rhino.** The `Studio` option restores the default studio.

| Rhino setting | In FormShot |
|---|---|
| Background: solid color, gradient | Background of the same colors |
| Background: wallpaper | The active view's wallpaper becomes the backplate |
| Background: 360° environment, skylight environment | The image is used for background and lighting (direction and offset applied) |
| Environment without an image | Default studio |
| Sun; point, spot, rectangular and directional lights | FormShot lights. With Skylight off, the studio is dimmed |

The result approximates Rhino's Rendered view; it is not identical.

- Environment intensity is not applied. `.exr` images will not line up. Only equirectangular projection is supported.
- The vertical orientation of an environment image and the colors reflected on objects may differ from Rhino.
- Sending overwrites background and lighting set in the FormShot app. What you send lasts until you close Rhino.

### Not verified

The appearance of glass. In `SVSEnvironment`: transparent background, and photographic or HDR environment images.

## 7. Troubleshooting

| Symptom | What to do |
|---|---|
| Looks the same as Shaded | If there is no status bar, the plug-in is not loaded. Check the state and path of SakiViewShot in `PlugInManager` |
| 「FormShot が起動していません」 (FormShot is not running) | Set `BackendPath`, or start FormShot |
| 「FormShot を起動できません」 (cannot start FormShot) | Check the logs in `%USERPROFILE%\FormShot\Logs` and make sure no other engine is running. It retries after 30 seconds |
| Image washed out or too dark | Switch `Output` in `SVSOption` |
| Image is stale or does not update | Run `SVSResync` |
| Background or light changes in Rhino don't show | Run `SVSEnvironment` again |
| 「環境を適用できません」 (cannot apply the environment) | See the command line message and check that the background or environment image files exist |

### Logging

For problems such as a black viewport or Rhino freezing, a log helps to find the cause.

1. Set `Log` to On in `SVSOption`. The command line shows where the log is. The setting stays after Rhino closes.
2. Do what causes the problem. If Rhino freezes, wait about 30 seconds before ending it.
3. Look at the newest `.log` file in `%LOCALAPPDATA%\SakiViewShot\logs`. Note the time the problem happened as well.
4. Set `Log` back to Off when done.

The log contains file and folder paths (including your user name). It contains no model geometry or images.
A file is created each time Rhino starts, and the newest 20 are kept. The messages are in Japanese.

Automatic start relies on an undocumented internal setting of FormShot and may stop working with another version.
In that case, set `AutoStart` to Off and start the FormShot app yourself before using the plug-in.

All communication stays on the local machine (127.0.0.1).

---

Rhinoceros is a registered trademark of Robert McNeel & Associates.
SakiViewShot is unofficial and is not affiliated with or endorsed by the developers of FormShot or by McNeel.
