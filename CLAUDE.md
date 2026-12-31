# RhinoFormShot 引き継ぎメモ

Rhino 8 のビュー表示モード「FormShot」を追加するプラグイン(非公式)。やり取りは日本語。
使い方とビルド手順は README.md を参照。

## 構成
- `src/Core` : Rhino に依存しない部分。FormShot の scripting channel クライアント、差分同期、カメラ変換、レンダリング制御
- `src/Rhino` : RhinoCommon 8.38 を使う表示モード、シーン抽出、コマンド
- `tests/E2E` : 起動中の FormShot に対するテスト。開いている FormShot のドキュメントは新規に置き換わる
- FormShot 本体 (https://github.com/nodemode-dev/formshot) は改造しない。プロトコルは同リポジトリの `docs/LIVE-LINK.md` と `docs/SCRIPTING.md`

## 現状 (2026-12-31)
- GitHub Actions (Windows) のビルドはエラー 0、警告 0
- Core は Linux 上の FormShot 0.37.0 (CPU) で E2E テスト済み。RhinoCommon の版を上げる前後で Core のコードは同じ
- Rhino 8.38 (.NET 10.0.16) で読み込み確認済み。`launch.json` と同じ引数と `RHINO_PACKAGE_DIRS` で起動し、表示モード FormShot と 2 コマンドが登録される。FormShot 未起動時は HUD とコマンド欄に理由が出る。F5 操作そのものは未確認
- 2026-12-31: FormShot 0.37.0 の Windows portable 版 (CPU) で、Rhino の F5 起動、画像の表示、視点操作を確認。scripting channel は使える
- `ground.set` の引数は `{"values": {...}}`(修正済み)。引数の形式は起動中の FormShot の `catalogue` op で確認できる
- `Output` は Linear が正しい(sRGB はガンマが二重になる)。既定値を Linear にした
- FormShot 側が別のサイズ(1083x609 など)で描画を始め直すことがあり、球が潰れた。サイズを指定し直す対策を入れ、Rhino で確認した(視点回転、FormShotResync、ビュー最大化で球は丸いまま)
- PBR のクリアコートを送る(赤の塗装の球で確認)
- `ViewCaptureToFile` は保存時に完成まで `IsFrameBufferAvailable` を false にして解決(128 サンプルで 40〜60 秒。ビューのサイズと 800x600 で確認)
- Claude から確認する方法: `RHINO_PACKAGE_DIRS` を指定して Rhino を `/runscript="-_RunPythonScript x.py"` で起動し、Idle イベントで操作する。py は `# -*- coding: utf-8 -*-` が必要。PBR マテリアルは `RenderContentType.NewContentFromTypeId` で作る(`CreateBasicMaterial` は PBR が失われる)

## 次にやること
1. FormShot を用意して起動し、`%USERPROFILE%\.formshot\scripting.json` ができるか確認する
2. ビューに画像が出るか、視点操作後に切り替わるか
3. ガンマの確認(`FormShotOptions` の `Output`: sRGB / Linear)
4. `ViewCaptureToFile`、2 ビュー切り替え、単位の違うモデル、ブロックの確認

## 設計上の注意
- FormShot は Y アップ・メートル。`(x, y, z) → (x, z, -y)`
- FormShot のドキュメントとレンダラーは 1 つなので、描画できるビューは 1 つ
- FormShot はパーツに最初に割り当てたマテリアルを保持するため、同期キーにマテリアル ID を含めている
- FormShot で New するとカメラも初期化されるので、再送信時にカメラも送り直す
- 未対応: テクスチャ、Rhino のライトと環境、面ごとのマテリアル、クリッピング平面、表示色
- 配布や販売の前に、名称(「FormShot」は商標の利用許諾なし。FormShot は Apache-2.0)と LICENSE を決める
