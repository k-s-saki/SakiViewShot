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
| `SceneExtractor` | UI スレッドでメッシュとマテリアルを取り出します |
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
6 項目の `PASS` / `FAIL` を表示し、画像を出力フォルダーに保存します。Rhino は使いません。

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

## 7. リリース

1. `src/Rhino/SakiViewShot.csproj` の `Version` と、ユーザーズガイドの版を更新します。
2. push すると、GitHub Actions (`.github/workflows/build.yml`) が Windows でビルドし、
   Release の出力を `SakiViewShot` という artifact にします。
3. `v0.1.0` の形のタグをプッシュすると、GitHub Actions が配布用の zip(プラグイン、かんたんガイド、ユーザーズガイド、ライセンス)を付けたリリースを作ります。

   ```
   git tag v0.1.0
   git push origin v0.1.0
   ```

4. 配布する zip を、開発環境でない Rhino にインストールして確認します。
   (ドラッグ&ドロップでのインストールは、まだ確認していません。)

ライセンスは MIT です(`LICENSE`、`CONTRIBUTING.md`)。「FormShot」の名称の利用許諾は得ていないため、製品名には使いません。
