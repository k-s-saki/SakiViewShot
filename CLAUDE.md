# SakiViewShot 引き継ぎメモ

Rhino 8 のビュー表示モード「SakiViewShot」を追加するプラグイン(非公式)。やり取りは日本語。
使い方とビルド手順は README.md を参照。

## 構成
- `src/Core` : Rhino に依存しない部分。FormShot の scripting channel クライアント、差分同期、カメラ変換、レンダリング制御
- `src/Rhino` : RhinoCommon 8.38 を使う表示モード、シーン抽出、コマンド
- `tests/E2E` : 起動中の FormShot に対するテスト。開いている FormShot のドキュメントは新規に置き換わる
- FormShot 本体 (https://github.com/nodemode-dev/formshot) は改造しない。プロトコルは同リポジトリの `docs/LIVE-LINK.md` と `docs/SCRIPTING.md`

## 現状 (2026-12-31)
- GitHub Actions (Windows) のビルドはエラー 0、警告 0
- Core は Linux 上の FormShot 0.37.0 (CPU) で E2E テスト済み。RhinoCommon の版を上げる前後で Core のコードは同じ
- Rhino 8.38 (.NET 10.0.16) で読み込み確認済み。`launch.json` と同じ引数と `RHINO_PACKAGE_DIRS` で起動し、表示モード SakiViewShot と 2 コマンド(現在は 3 コマンド)が登録される。FormShot 未起動時は HUD とコマンド欄に理由が出る。F5 操作そのものは未確認
- 2026-12-31: FormShot 0.37.0 の Windows portable 版 (CPU) で、Rhino の F5 起動、画像の表示、視点操作を確認。scripting channel は使える
- `ground.set` の引数は `{"values": {...}}`(修正済み)。引数の形式は起動中の FormShot の `catalogue` op で確認できる
- `Output` は Linear が正しい(sRGB はガンマが二重になる)。既定値を Linear にした
- FormShot 側が別のサイズ(1083x609 など)で描画を始め直すことがあり、球が潰れた。サイズを指定し直す対策を入れ、Rhino で確認した(視点回転、SVSResync、ビュー最大化で球は丸いまま)
- PBR のクリアコートを送る(赤の塗装の球で確認)
- `ViewCaptureToFile` は保存時に完成まで `IsFrameBufferAvailable` を false にして解決(128 サンプルで 40〜60 秒。ビューのサイズと 800x600 で確認)
- 0.37.0 portable は `formshot-engine-backend.exe` だけで動く(画面なし)。環境変数 `FORMSHOT_PARENT_PID` に起動中のプロセスの PID を指定する(そのプロセスが終わるとバックエンドも終了)。指定しないと `FormShot.exe` を起動して終了する(`--help` でも同じ)。非公開の仕組み。この状態では 1083x609 への描画し直しは起きなかった(割り込み元は FormShot アプリ)
- 自動起動 (`src/Core/FormShotBackend.cs`): `SVSOption` の `AutoStart` / `BackendPath`、アプリへの切り替えは `SVSOpenApp`。同時起動、起動失敗、アプリ起動中、Rhino 終了時の動作を確認した。画面なしのエンジンが動いている間は FormShot アプリを直接起動するとエラーになる
- Claude から確認する方法: `RHINO_PACKAGE_DIRS` を指定して Rhino を `/runscript="-_RunPythonScript x.py"` で起動し、Idle イベントで操作する。py は `# -*- coding: utf-8 -*-` が必要。PBR マテリアルは `RenderContentType.NewContentFromTypeId` で作る(`CreateBasicMaterial` は PBR が失われる)

## 次にやること
1. FormShot を用意して起動し、`%USERPROFILE%\.formshot\scripting.json` ができるか確認する
2. ビューに画像が出るか、視点操作後に切り替わるか
3. ガンマの確認(`SVSOption` の `Output`: sRGB / Linear)
4. `ViewCaptureToFile`、2 ビュー切り替え、単位の違うモデル、ブロックの確認

## 設計上の注意
- FormShot は Y アップ・メートル。`(x, y, z) → (x, z, -y)`
- FormShot のドキュメントとレンダラーは 1 つなので、描画できるビューは 1 つ
- FormShot はパーツに最初に割り当てたマテリアルを保持するため、同期キーにマテリアル ID を含めている
- FormShot で New するとカメラも初期化されるので、再送信時にカメラも送り直す
- 未対応: テクスチャ、Rhino のライトと環境、面ごとのマテリアル、クリッピング平面、表示色
- 名称は SakiViewShot(2026-12-31 に RhinoFormShot から変更)。「FormShot」は接続先の製品を指すときだけ使う。GitHub のリポジトリも k-s-saki/SakiViewShot に変更済み
- ライセンスは MIT、著作権者は SAKIWAI Inc.。次のリリースから zip に含める
