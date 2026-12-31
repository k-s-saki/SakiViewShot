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
- **Rhino 上では一度も実行していない。** VSCode の F5 デバッグ設定も未確認
- FormShot のリリース版 0.16.1 は未確認

## 次にやること
1. F5 でプラグインが読み込まれ、表示モードに FormShot が出るか(`.vscode/launch.json` の `RHINO_PACKAGE_DIRS` が効くか)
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
