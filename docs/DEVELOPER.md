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
| `SceneExtractor` | Extracts meshes and materials on the UI thread |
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
The test prints `PASS` / `FAIL` for six checks and saves images to the output folder. It does not use Rhino.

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

## 7. Releasing

1. Update `Version` in `src/Rhino/SakiViewShot.csproj` and the version in the user guides.
2. On push, GitHub Actions (`.github/workflows/build.yml`) builds on Windows and uploads the
   Release output as the `SakiViewShot` artifact.
3. Push a tag like `v0.1.0`. GitHub Actions creates a release with a zip containing the plug-in, the quick start and user guides, and the license.

   ```
   git tag v0.1.0
   git push origin v0.1.0
   ```

4. Install the zip on a Rhino that is not set up for development and check it.
   (Drag-and-drop installation has not been verified yet.)

The license is MIT (`LICENSE`, `CONTRIBUTING.md`). No permission has been obtained to use the "FormShot" name, so it is not used in the product name.
