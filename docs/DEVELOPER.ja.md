# SakiViewShot 開発者ガイド

[English](DEVELOPER.md) | [ユーザーズガイド](USER-GUIDE.ja.md)

## 1. 必要なもの

- Windows、Rhino 8.38 以降
- .NET SDK 8 以降
- VSCode と C# Dev Kit 拡張(任意。フォルダーを開くと推奨として表示されます)
- 実行確認には FormShot(0.37.0 Windows portable 版で確認)

RhinoCommon は NuGet から取得します。より古い Rhino に対応させる場合は、`src/Rhino/SakiViewShot.csproj` の版を下げます(未確認)。

## 2. 構成

| 場所 | 内容 |
|---|---|
| `src/Core` | Rhino に依存しない部分。通信、差分同期、カメラ変換、レンダリング制御、エンジンの起動 |
| `src/Rhino` | 表示モード、シーン抽出、コマンド(RhinoCommon、`net7.0-windows`)。`src/Core` のソースを直接取り込みます |
| `tests/E2E` | 起動中の FormShot に対するテスト (`net8.0`) |

主なクラス:

| クラス | 役割 |
|---|---|
| `SakiViewShotDisplayMode` | `RealtimeDisplayMode` の実装。画像をビューに書き込みます |
| `SceneExtractor` | UI スレッドでメッシュ、マテリアル、地平面を取り出します |
| `TextureExtractor` | マテリアルのテクスチャを、画像と UV にします |
| `EnvironmentExtractor` | 背景、環境画像、太陽、ライトを取り出します(`SVSEnvironment`) |
| `DocumentWatcher` | ドキュメントの変更を検出します |
| `RenderSession` | ワーカースレッドで通信します。呼び出し側をブロックしません |
| `SyncPlanner` | 前回との差分から `link.sync` を組み立てます |
| `FormShotClient` | scripting channel(ローカル TCP + 改行区切り JSON)のクライアント |
| `PresetLibrary` | FormShot のプリセットを読み、Rhino の `.rmtl` を書き出します。メモ欄の `formshot:<ID>` で `link.sync` の `preset` を指定します |
| `FormShotBackend` | 画面なしのエンジンの起動と、アプリへの切り替え |

## 3. ビルド

```
git clone https://github.com/k-s-saki/SakiViewShot
cd SakiViewShot
dotnet build src/Rhino -c Release
```

出力は `src/Rhino/bin/Release/net7.0-windows/` です。VSCode では `Ctrl+Shift+B` で Debug ビルドします。
Rhino がプラグインを読み込んでいると `.rhp` を上書きできないため、先に Rhino を終了してください。

## 4. デバッグ

VSCode の「実行とデバッグ」で **Rhino 8 (plug-in debug)** を選び、`F5` を押します。
Debug ビルドの後、環境変数 `RHINO_PACKAGE_DIRS` を指定して Rhino が起動します。起動中の Rhino には **Attach to Rhino** で接続できます。

- `RHINO_PACKAGE_DIRS` で読み込んだ登録は、**この環境変数なしで起動した Rhino では読み込まれません**。
  表示モード SakiViewShot はメニューに残るため、シェーディングと同じに見えます。
- 別の場所の `.rhp` を登録していると、そちらが読み込まれることがあります。`PlugInManager` でパスを確認してください。
- Rhino の場所が違う場合は `.vscode/launch.json` の `program` を書き換えます。

## 5. テスト

FormShot(アプリまたはエンジン)を起動した状態で実行します。

```
dotnet run --project tests/E2E -- out
```

**開いている FormShot のドキュメントは新規に置き換わります。** 先に保存してください。
9 項目の `PASS` / `FAIL` を表示し、画像を出力フォルダーに保存します。Rhino は使いません。

`src/Rhino` の自動テストはありません。Rhino での確認は手動、または次のように起動時のスクリプトで操作します。

```powershell
$env:RHINO_PACKAGE_DIRS = "<リポジトリ>\src\Rhino\bin\Debug\"
& "C:\Program Files\Rhino 8\System\Rhino.exe" /netcore /nosplash "/runscript=-_RunPythonScript C:\path\test.py"
```

- スクリプトの先頭に `# -*- coding: utf-8 -*-` が必要です(日本語を含む場合)。
- 描画は UI スレッドが空いていないと進みません。`sleep` せず、`RhinoApp.Idle` で順に操作します。
- 物理ベースのマテリアルは `RenderContentType.NewContentFromTypeId` で作ります。
  `RenderMaterial.CreateBasicMaterial` では物理ベースの指定が失われます。

## 6. FormShot との連携で知っておくこと

プロトコルは FormShot の `docs/LIVE-LINK.md` と `docs/SCRIPTING.md` を参照してください。引数の形式は、起動中の FormShot の `catalogue` op で確認できます。

- 接続情報は `%USERPROFILE%\.formshot\scripting.json`(`FORMSHOT_HOME` で変更可)です。
- FormShot は Y アップ・メートルです。`(x, y, z) → (x, z, -y)`
- FormShot はパーツに最初に割り当てたマテリアルを保持するため、同期キーにマテリアル ID を含めています。
- New するとカメラが初期化されるため、再送信時はカメラと描画サイズも送り直します。
- `ground.set` などは、変える項目を `{"values": {...}}` で包みます。
- 画面の色は Linear で書き込みます(sRGB のままだとガンマが二重になります)。
- FormShot アプリは描画サイズを変えることがあるため、`render.status` と PNG のサイズを確認し、違えば指定し直します。
- 画像の保存 (`forCapture`) では、完成するまで `IsFrameBufferAvailable` を `false` にします。
- エンジンは、環境変数 `FORMSHOT_PARENT_PID` がないと `FormShot.exe` を起動して終了します(`--help` でも同じ)。
  これは公開されていない内部の指定です。FormShot の版を上げるときは確認してください。
- データフォルダーを使えるエンジンは 1 つだけです。起動の重複は名前付きミューテックスで防ぎます。

FormShot 本体は改造しません。

## 7. マテリアル・テクスチャ・環境で分かったこと

FormShot 0.37.0 と Rhino 8.38 で確認した内容です(2026-12-31)。版を上げるときは確認し直してください。

### テクスチャの送り方

- `link.sync` の `material.textures` と、メッシュの `uvs` で送ります。`uvs` の v は下向きなので `1 - v` にします。
- 入力名は `material.set_slot` と同じです(`specular_roughness`、`base_metalness`、`geometry_opacity` など)。`roughness` や `metallic` はエラーになります。
- `displacement` はエラーなしで受け付けますが、画像が変わりません。
- 繰り返し・オフセット・回転は、`RenderTexture.LocalMappingTransform` を UV に焼き込みます。ボックスなどのマッピングは、ブロックの変換を掛ける前に `Mesh.SetTextureCoordinates` で適用します。
- `StandardChildSlots` は `PbrBaseColor` と `Diffuse`、`PbrOpacity` と `Transparency` が同じ値です。適用量はパーセントで返ります。

### テクスチャのフィルタ

- FormShot の初期値 `trilinear` は、離れて見ると模様が平均化されて消えます。送信後に `material.set_slot` で `bilinear` にします。`link.sync` は `filter` を受け付けません。
- **`material.set_slot` などで変えたマテリアルは、人が手を加えた扱いになり、以後の `link.sync` で書き換わりません**(`material_policy: client` でも同じ)。送る直前に元の値へ戻すと、書き換わります。連携で送ったマテリアルを scripting channel から変える場合は、必ずこの手順にします。

### 発光

- 発光色とテクスチャの両方があると、Rhino (Cycles) ではテクスチャが色を置き換えます。
- 倍率は `emission-multiplier`(「発光」マテリアルは `intensity`)です。`PhysicallyBased.Emission` には含まれません。テクスチャに掛けるには、定数を倍率にして `multiply: true` にします。
- FormShot の倍率 1 は `emission_luminance` 100 です。
- Cycles は不透明度を下げても発光が弱くなりませんが、FormShot の `geometry_opacity` は弱めます。不透明度が 0.5 以上のときは、倍率を 1/不透明度 にします(0.5 未満はガラスとして送るので補正しません)。

### 地平面

- FormShot の床にはマテリアルを貼れないので、大きな板を 1 つのパーツとして送ります。影のみの場合は `ground.set` の `shadow_catcher` を使います。
- 新規ドキュメントの初期値は「オン、影のみ」です。変更は `Rhino.Render.GroundPlane.Changed` で検出します。

### 環境画像

- PNG / JPEG はエラーなしで受け付けますが照明に使われないので、`.hdr` に変換します。
- HDR テクスチャの `SimulateEnvironment` が返すファイル名は、存在しないキャッシュのことがあります。`RenderTexture.Filename` を使います。
- 別の PC で保存したファイルは画像の場所が違います。`Rhino.Render.Utilities.FindFile` で探します。
- 環境画像の絶対的な向きは、Rhino の表示と最大 0.1 周ほどずれます(原因は未解明)。

### 保存

- `file.save` の `.fshot` には、テクスチャが埋め込まれます。

### 調べ方

- Rhino の Rendered やレイトレースと並べて比べます。発光や色は画素値で比べます。
- **向きの確認には、方位で色が連続して変わる画像を使います。** 90 度ごとに色が違う画像の中心を比べると、45 度までのずれを見落とします。
- 灰色一色のテクスチャを使うと、色を置き換えるのか掛けるのかが分かります。
- 原因の切り分けは、`SVSSave` で保存した `.fshot` を画面なしのエンジンで開き、`material.set_params` などで条件を 1 つずつ変えて描画します。
- Rhino の表示モードの画像は、切り替えた直後に撮ると前のモードになります。次のタイマーで撮ります。

### 未解決

- Cycles より、全体が暗く鮮やかさが低いことがあります。照明の係数は画像を見て決めた値で、色の変換は FormShot の `neutral` です。`srgb` にすると暗部は近づきます(プラグインは変更していません)。
- 「発光」マテリアルに貼ったテクスチャは送りません。

## 8. ログ

`SVSOption` の `Log` を On にすると、`%LOCALAPPDATA%\SakiViewShot\logs` に記録します(`src/Core/Log.cs`、`src/Rhino/Diagnostics.cs`)。
既定は Off です。各行は「時刻 [スレッド番号] 内容」で、UI スレッドはドキュメントの行と同じ番号です。

| ログの内容 | 分かること |
|---|---|
| `開始` があって `終了` がない | その処理の中で止まっています。5 秒、20 秒、80 秒で `*** 終わりません` も出ます |
| `*** Rhino の画面が応答していません` | UI スレッドが止まっています(プラグインの処理の外でも検出します) |
| `画像 … 明るさ=… *** 真っ黒` | FormShot から届いた画像が黒です |
| 画像は明るいのに画面が黒い | Rhino 側の表示の問題です。`IsFrameBufferAvailable` の変化と、呼び出しの順序を見ます |
| 画像の行がない | 画像が届いていません。直前の `状態`、`render.start`、エラーを見ます |

通信の内容(トークン、形状、画像)は記録しません。行を足すときも同じにしてください。

## 9. リリース

1. `src/Rhino/SakiViewShot.csproj` の `Version` と、ユーザーズガイドの版を更新します。
2. push すると、GitHub Actions (`.github/workflows/build.yml`) が Windows でビルドし、
   Release の出力を `SakiViewShot` という artifact にします。
3. `v0.1.0` の形のタグをプッシュすると、GitHub Actions が配布用の zip(プラグイン、かんたんガイド、ユーザーズガイド、ライセンス)を付けたリリースを作ります。

   ```
   git tag v0.1.0
   git push origin v0.1.0
   ```

4. 配布する zip を、開発環境でない Rhino にインストールして確認します。
   (ドラッグ&ドロップでのインストールは 2026-12-31 に確認しました。)

ライセンスは MIT です(`LICENSE`、`CONTRIBUTING.md`)。「FormShot」の名称の利用許諾は得ていないため、製品名には使いません。
