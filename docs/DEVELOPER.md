# SakiViewShot Developer Guide

[日本語](DEVELOPER.ja.md) | [User guide](USER-GUIDE.md)

Source comments and the plug-in's user-facing messages are in Japanese.

## 1. Prerequisites

- Windows and Rhino 8.38 or later
- .NET SDK 8 or later
- VSCode with the C# Dev Kit extension (optional; recommended when you open the folder)
- FormShot for running (verified with the 0.37.0 Windows portable build)

RhinoCommon comes from NuGet. To support an older Rhino, lower the version in `src/Rhino/SakiViewShot.csproj` (untested).

## 2. Layout

| Location | Contents |
|---|---|
| `src/Core` | Rhino-independent code: protocol client, differential sync, camera conversion, render control, engine launch |
| `src/Rhino` | Display mode, scene extraction and commands (RhinoCommon, `net7.0-windows`). Compiles the `src/Core` sources directly |
| `tests/E2E` | Test against a running FormShot (`net8.0`) |

Main classes:

| Class | Responsibility |
|---|---|
| `SakiViewShotDisplayMode` | `RealtimeDisplayMode` implementation; writes images into the view |
| `SceneExtractor` | Extracts meshes, materials and the ground plane on the UI thread |
| `TextureExtractor` | Turns material textures into images and UVs |
| `EnvironmentExtractor` | Extracts background, environment image, sun and lights (`SVSEnvironment`) |
| `DocumentWatcher` | Detects document changes |
| `RenderSession` | Communicates on a worker thread; never blocks the caller |
| `SyncPlanner` | Builds `link.sync` requests from the difference to the previous state |
| `FormShotClient` | Client for the scripting channel (local TCP, newline-delimited JSON) |
| `PresetLibrary` | Reads FormShot's presets and writes Rhino `.rmtl` files. `formshot:<ID>` in the notes selects the `preset` of `link.sync` |
| `FormShotBackend` | Starts the windowless engine and switches to the app |

## 3. Building

```
git clone https://github.com/k-s-saki/SakiViewShot
cd SakiViewShot
dotnet build src/Rhino -c Release
```

Output goes to `src/Rhino/bin/Release/net7.0-windows/`. In VSCode, `Ctrl+Shift+B` makes a Debug build.
Close Rhino first: the `.rhp` cannot be overwritten while the plug-in is loaded.

## 4. Debugging

In VSCode's Run and Debug view, choose **Rhino 8 (plug-in debug)** and press `F5`.
After a Debug build, Rhino starts with the `RHINO_PACKAGE_DIRS` environment variable set.
Use **Attach to Rhino** to debug an instance that is already running.

- A plug-in registered through `RHINO_PACKAGE_DIRS` is **not loaded by a Rhino started without that variable**.
  The SakiViewShot display mode stays in the menu, so the view just looks shaded.
- If an `.rhp` in another location is registered, it may be loaded instead. Check the path in `PlugInManager`.
- If Rhino is installed elsewhere, change `program` in `.vscode/launch.json`.

## 5. Testing

With FormShot (app or engine) running:

```
dotnet run --project tests/E2E -- out
```

**The document open in FormShot is replaced by a new one.** Save it first.
The test prints `PASS` / `FAIL` for nine checks and saves images to the output folder. It does not use Rhino.

There are no automated tests for `src/Rhino`. Check in Rhino by hand, or drive it with a startup script:

```powershell
$env:RHINO_PACKAGE_DIRS = "<repository>\src\Rhino\bin\Debug\"
& "C:\Program Files\Rhino 8\System\Rhino.exe" /netcore /nosplash "/runscript=-_RunPythonScript C:\path\test.py"
```

- A script with non-ASCII text needs `# -*- coding: utf-8 -*-` at the top.
- Rendering only progresses while the UI thread is free. Do not `sleep`; step through actions from `RhinoApp.Idle`.
- Create physically based materials with `RenderContentType.NewContentFromTypeId`.
  `RenderMaterial.CreateBasicMaterial` loses the physically based settings.

## 6. Things to know about FormShot

For the protocol, see `docs/LIVE-LINK.md` and `docs/SCRIPTING.md` in FormShot.
The `catalogue` op of a running FormShot lists argument formats.

- Connection details are in `%USERPROFILE%\.formshot\scripting.json` (change with `FORMSHOT_HOME`).
- FormShot is Y-up and uses metres: `(x, y, z) → (x, z, -y)`.
- FormShot keeps the first material assigned to a part, so the sync key includes the material ID.
- "New" in FormShot resets the camera, so a resend also sends the camera and render size.
- Commands such as `ground.set` wrap the fields to change in `{"values": {...}}`.
- Pixels are written to Rhino as linear values (sRGB values get gamma applied twice).
- The FormShot app can change the render size, so the plug-in checks `render.status` and the PNG size and requests it again.
- For image capture (`forCapture`), `IsFrameBufferAvailable` stays `false` until rendering has finished.
- Without the `FORMSHOT_PARENT_PID` environment variable, the engine opens `FormShot.exe` and exits (also with `--help`).
  This is an undocumented internal setting; check it when moving to a new FormShot version.
- Only one engine can use the data folder. A named mutex prevents duplicate starts.

Do not modify FormShot itself.

## 7. Findings on materials, textures and environments

Checked with FormShot 0.37.0 and Rhino 8.38 (2026-12-31). Check again when moving to a new version.

### Sending textures

- Textures go in `material.textures` of `link.sync`, with `uvs` on the mesh. v points down in `uvs`, so send `1 - v`.
- Input names are those of `material.set_slot` (`specular_roughness`, `base_metalness`, `geometry_opacity` and so on). `roughness` and `metallic` are errors.
- `displacement` is accepted without an error, but the image does not change.
- Repeat, offset and rotation are baked into the UVs with `RenderTexture.LocalMappingTransform`. Box and other mappings are applied with `Mesh.SetTextureCoordinates` before the block transform.
- In `StandardChildSlots`, `PbrBaseColor` equals `Diffuse` and `PbrOpacity` equals `Transparency`. Texture amounts are percentages.

### Texture filtering

- FormShot's default `trilinear` averages a pattern away when seen from a distance. After sending, the plug-in switches to `bilinear` with `material.set_slot`. `link.sync` does not accept `filter`.
- **A material changed with `material.set_slot` or similar counts as edited by a person, and later `link.sync` calls no longer rewrite it** (even with `material_policy: client`). Restoring the original value just before sending makes it rewritable again. Always do this when changing a linked material through the scripting channel.

### Emission

- With both an emission color and a texture, Rhino (Cycles) replaces the color with the texture.
- The strength is `emission-multiplier` (`intensity` for the "Emission" material). `PhysicallyBased.Emission` does not include it. To apply it to a texture, send it as the constant and set `multiply: true`.
- A strength of 1 is `emission_luminance` 100 in FormShot.
- Cycles does not dim emission when opacity is lowered, but FormShot's `geometry_opacity` does. For opacity 0.5 and above, the strength is divided by the opacity (below 0.5 the material is sent as glass, without compensation).

### Ground plane

- FormShot's floor takes no material, so a large plane is sent as one part. "Shadows only" uses `shadow_catcher` of `ground.set`.
- A new document starts with the ground plane on, shadows only. Changes are detected with `Rhino.Render.GroundPlane.Changed`.

### Environment images

- PNG / JPEG are accepted without an error but not used for lighting, so they are converted to `.hdr`.
- For HDR textures, the file name returned by `SimulateEnvironment` may be a cache file that does not exist. Use `RenderTexture.Filename`.
- Files saved on another PC point to other image locations. Search with `Rhino.Render.Utilities.FindFile`.
- The absolute direction of an environment image can differ from Rhino's display by up to about 0.1 turn (cause unknown).

### Saving

- A `.fshot` written by `file.save` embeds the textures.

### How to investigate

- Compare side by side with Rhino's Rendered or Raytraced view. Compare pixel values for emission and color.
- **To check directions, use an image whose color changes continuously with azimuth.** Comparing the center of an image with one color per 90 degrees misses errors of up to 45 degrees.
- A flat gray texture shows whether a texture replaces a color or multiplies it.
- To isolate a cause, save with `SVSSave`, open the `.fshot` in a windowless engine, and change one condition at a time with `material.set_params` and the like.
- A capture taken right after switching the display mode shows the previous mode. Capture on the next timer tick.

### Open issues

- The image can be darker and less saturated than Cycles. Light scales were chosen by eye, and the display transform is FormShot's `neutral`. `srgb` brings dark areas closer (the plug-in does not change it).
- Textures on the "Emission" material are not sent.

## 8. Logging

With `Log` set to On in `SVSOption`, events are written to `%LOCALAPPDATA%\SakiViewShot\logs` (`src/Core/Log.cs`, `src/Rhino/Diagnostics.cs`).
It is Off by default. Each line is "time [thread number] message" (in Japanese); the UI thread is the number on the document lines (`ドキュメント`).

| In the log | What it means |
|---|---|
| `開始` (begin) without `終了` (end) | Stuck inside that operation. `*** 終わりません` also appears after 5, 20 and 80 seconds |
| `*** Rhino の画面が応答していません` | The UI thread is hung (detected outside the plug-in's code too) |
| `画像 … 明るさ=… *** 真っ黒` | The image received from FormShot is black (`明るさ` is brightness) |
| Bright images but a black viewport | A display problem on the Rhino side. Check changes of `IsFrameBufferAvailable` and the order of calls |
| No `画像` (image) lines | No image arrived. Check the last `状態` (status), `render.start` and errors |

Request contents (token, geometry, images) are not logged. Keep it that way when adding lines.

## 9. Releasing

1. Update `Version` in `src/Rhino/SakiViewShot.csproj` and the version in the user guides.
2. On push, GitHub Actions (`.github/workflows/build.yml`) builds on Windows and uploads the
   Release output as the `SakiViewShot` artifact.
3. Push a tag like `v0.1.0`. GitHub Actions creates a release with a zip containing the plug-in, the quick start and user guides, and the license.

   ```
   git tag v0.1.0
   git push origin v0.1.0
   ```

4. Install the zip on a Rhino that is not set up for development and check it.
   (Drag-and-drop installation was verified on 2026-12-31.)

The license is MIT (`LICENSE`, `CONTRIBUTING.md`). No permission has been obtained to use the "FormShot" name, so it is not used in the product name.
