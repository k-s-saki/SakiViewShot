# SakiViewShot Quick Start

[日本語](QUICKSTART.ja.md)

For people who use Rhino but are new to FormShot.
See the [user guide](USER-GUIDE.md) for all settings and limitations.

## What is it?

It adds a **SakiViewShot** display mode to Rhino viewports. A viewport in this mode shows a photorealistic rendering of your model.

The image is rendered by [FormShot](https://github.com/nodemode-dev/formshot), a separate rendering application.
The plug-in sends your Rhino geometry, materials and view to FormShot automatically.
You normally don't need to open the FormShot window; you work entirely in Rhino.

SakiViewShot is an unofficial plug-in, not affiliated with the developers of FormShot or with McNeel.

The plug-in's messages are in Japanese. This guide gives their English meaning.

## Setup (once)

You need Windows and Rhino 8.38 or later.

1. **Get FormShot.** Download the Windows portable build of [FormShot](https://github.com/nodemode-dev/formshot) (verified with 0.37.0) and extract it anywhere.
2. **Get the plug-in.** Download `SakiViewShot-<version>.zip` from [Releases](https://github.com/k-s-saki/SakiViewShot/releases). Check "Unblock" in the file's properties, then extract it to a folder you won't move.
3. **Install it.** Drag `SakiViewShot.rhp` onto the Rhino window, then restart Rhino.
4. **Tell it where FormShot is.** Run `SVSOption` in Rhino, choose `BackendPath`, select `formshot-engine-backend.exe` in the extracted FormShot folder, and press Enter.

## Your first rendering

1. Create an object, such as a sphere.
2. Choose **SakiViewShot** from the Perspective viewport's title menu.
3. Wait a moment. FormShot starts automatically in the background.
4. The rendering is finished when the numbers in the bar below the view reach `128/128`. (The bar still reads レンダリング中, "rendering".)

While you move the view you see Rhino's normal display; when you stop, the rendering comes back.
Changes to geometry and materials are re-rendered automatically.

## Materials

Rhino's physically based materials work: color, metallic, roughness, clearcoat and so on.
You can also use FormShot's presets (metals, paints, glass, fabrics and more; 325 in 0.37.0).

1. Run `SVSMaterials` in Rhino (once).
   It creates material files (`.rmtl`) by category in `Documents\SakiViewShot Materials\`.
2. Open that folder in Explorer and drag a file onto an object.
   Example: `Paint\Metallic paint, red.rmtl`

Good to know:

- Rhino's material panel lists only the materials your model uses.
- Effects such as paint flakes appear only in the SakiViewShot image. Rhino's shaded display is an approximation.
- Changing a preset's color in Rhino does not affect the rendering. To adjust colors, create a new physically based material.

## Matching Rhino's background and lighting

You start with FormShot's default studio (bright, soft studio lighting).
Set up background and lighting in Rhino and send them with the `SVSEnvironment` command to get a look close to Rhino's Rendered view.

1. Set things up in Rhino as usual. Use only what you need.

   | What | In Rhino |
   |---|---|
   | Background (solid color, gradient, 360° environment, wallpaper) | Rendering panel. Place a wallpaper image with the `Wallpaper` command |
   | Skylight | Rendering panel |
   | Sun | `Sun` command |
   | Lights | `PointLight`, `Spotlight`, `RectangularLight`, `DirectionalLight` |

2. Click the view you want (its wallpaper is the one sent), run `SVSEnvironment` and press Enter.
   The command line lists what was sent (in Japanese).
3. Set that view to **SakiViewShot** (if it already is, it re-renders by itself).

Good to know:

- **Changes in Rhino are not picked up automatically.** Run `SVSEnvironment` again.
- To return to the default studio, choose the `Studio` option of `SVSEnvironment`.
- What you send lasts until you close Rhino. Run it again next time.
- Ground plane settings and its material (`GroundPlane` command) are applied automatically, without `SVSEnvironment`.
- With only a background such as a solid color, the lighting stays the default studio. To make your lights or sun stand out, turn Skylight off.
- Shadow depth and the colors reflected on objects differ somewhat from Rhino.

## Saving an image

Run `ViewCaptureToFile`. It waits for the rendering to finish before saving, which can take tens of seconds on a CPU.

## Continuing in FormShot

Run `SVSSave` to save the model as a FormShot `.fshot` file, then open it in the FormShot app (changes made there do not come back to Rhino).

## What doesn't work yet

- Some texture slots, such as anisotropy and displacement, are not rendered.
- Background and lighting do not exactly match Rhino's Rendered view, and are not updated automatically (send them with `SVSEnvironment`).
- **Only one viewport** can render at a time.
- Curves, points and dimensions are not shown.
- Each object has one material (per-face materials are ignored).

## Troubleshooting

| Symptom | What to do |
|---|---|
| Looks like shaded display, with no bar below the view | The plug-in is not loaded. Check SakiViewShot in `PlugInManager` |
| 「FormShot が起動していません」 (FormShot is not running) | Set `BackendPath` in `SVSOption` |
| The image is out of date | Run `SVSResync` |
| Background or light changes don't show | Run `SVSEnvironment` again |
| Opening FormShot.exe shows "another copy of its engine holds its data folder" | Open the FormShot window with Rhino's `SVSOpenApp` command |

If you have other work open in FormShot, save it first. The plug-in adds your model to the open FormShot document and changes its camera and floor height.
