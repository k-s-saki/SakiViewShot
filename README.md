# RhinoFormShot

Rendering Plugin for Rhino from FormShot(非公式)

## FormShot 表示モード for Rhino 8 (Windows)

Rhino のビューの表示モードに **FormShot** を追加します。レンダリングはローカルで動く
[FormShot](https://github.com/nodemode-dev/formshot) が行い、このプラグインは
シーンとカメラを FormShot のライブリンクで送り、画像をビューに表示します。

## 状態

| 部分 | 確認内容 |
|---|---|
| 通信・差分同期・カメラ変換 (`src/Core`) | Linux 上で FormShot 0.37.0 の実サービス (CPU) に対してテスト済み |
| Rhino 側 (`src/Rhino`) | GitHub Actions (Windows) で RhinoCommon 8.38 に対してビルド確認。**Rhino 上では未実行** |

Rhino 上で動かすと、表示や動作の不具合が見つかる可能性があります。

## 準備

1. **FormShot** をソースから用意する(Rust 1.99.1 / Node 22.12+ / Python 3.12+)

       git clone https://github.com/nodemode-dev/formshot
       cd formshot
       formshot_oc_install.bat
       formshot.bat serve

2. **プラグインをビルド**(.NET SDK 8 以降)

       dotnet build src/Rhino -c Release

3. `src/Rhino/bin/Release/net7.0-windows/FormShot.Rhino.rhp` を Rhino にドラッグ&ドロップし、Rhino を再起動
4. ビュータイトルのメニューから **FormShot** を選ぶ

Rhino が .NET Framework モード (`SetDotNetRuntime` で NETFramework) の場合は読み込めません。

## VSCode で開発する

必要なもの: Windows、Rhino 8.38 以降(参照する RhinoCommon の版。下げる場合は csproj を変更)、.NET SDK 8 以降、VSCode の C# Dev Kit 拡張(このフォルダを開くと推奨として表示されます)。

- ビルド: `Ctrl+Shift+B`
- デバッグ: 「実行とデバッグ」で **Rhino 8 (plug-in debug)** を選び `F5`。
  Debug ビルドのあと Rhino が起動し、環境変数 `RHINO_PACKAGE_DIRS` でビルド出力を読み込みます。
- 以前に別の場所の `.rhp` を登録していると、そちらが読み込まれることがあります。
  Rhino の `PlugInManager` で登録パスを確認してください。
- Rhino が別の場所にある場合は `.vscode/launch.json` の `program` を書き換えてください。

push するたびに GitHub Actions (`.github/workflows/build.yml`) が Windows 上でビルドします。

## 使い方

| コマンド | 内容 |
|---|---|
| `FormShotOptions` | サンプル数、デノイズ、床の自動配置、出力ガンマ |
| `FormShotResync` | 接続し直してシーン全体を送り直す |

- ライティング、背景、材質の作り込みは FormShot の画面(ブラウザで http://127.0.0.1:8300)で行います。
  画面を開くときは、FormShot 側の表示を Solid にしてください(レンダラーは 1 つで、取り合いになります)。
- 画面が不要なら `formshot.bat serve --headless` で起動できます。
- 色が白っぽい、または暗い場合は `FormShotOptions` の `Output` を切り替えてください(既定は `Linear`)。

## 仕組みと制限

- 接続先は `%USERPROFILE%\.formshot\scripting.json` のローカルポート(`FORMSHOT_HOME` で変更可)
- FormShot で開いているドキュメントに Rhino 用のグループを作り、カメラと床の高さを書き換えます
- 視点の操作中は Rhino の通常表示になり、止めると FormShot の画像に切り替わります
- 同時にレンダリングするビューは 1 つです
- **未対応:** テクスチャ、Rhino のライトと環境、面ごとのマテリアル、クリッピング平面、
  オブジェクトの表示色、曲線などメッシュを持たないもの
- 削除したオブジェクトは FormShot 側では「非表示」になります
- FormShot のリリース版 0.16.1 は未確認です

## テスト(Rhino 不要)

FormShot を起動した状態で:

    dotnet run --project tests/E2E -- out

実行すると、開いている FormShot のドキュメントが新規に置き換わります。先に保存してください。
