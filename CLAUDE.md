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
- Rhino 8.38 (.NET 10.0.16) で読み込み確認済み。`launch.json` と同じ引数と `RHINO_PACKAGE_DIRS` で起動し、表示モード SakiViewShot と 2 コマンド(現在は 3 コマンド)が登録される。FormShot 未起動時は HUD とコマンド欄に理由が出る。F5 起動は下記のとおり確認済み
- 2026-12-31: FormShot 0.37.0 の Windows portable 版 (CPU) で、Rhino の F5 起動、画像の表示、視点操作を確認。scripting channel は使える
- `ground.set` の引数は `{"values": {...}}`(修正済み)。引数の形式は起動中の FormShot の `catalogue` op で確認できる
- `Output` は Linear が正しい(sRGB はガンマが二重になる)。既定値を Linear にした
- FormShot 側が別のサイズ(1083x609 など)で描画を始め直すことがあり、球が潰れた。サイズを指定し直す対策を入れ、Rhino で確認した(視点回転、SVSResync、ビュー最大化で球は丸いまま)
- PBR のクリアコートを送る(赤の塗装の球で確認)
- `ViewCaptureToFile` は保存時に完成まで `IsFrameBufferAvailable` を false にして解決(128 サンプルで 40〜60 秒。ビューのサイズと 800x600 で確認)
- 0.37.0 portable は `formshot-engine-backend.exe` だけで動く(画面なし)。環境変数 `FORMSHOT_PARENT_PID` に起動中のプロセスの PID を指定する(そのプロセスが終わるとバックエンドも終了)。指定しないと `FormShot.exe` を起動して終了する(`--help` でも同じ)。非公開の仕組み。この状態では 1083x609 への描画し直しは起きなかった(割り込み元は FormShot アプリ)
- 自動起動 (`src/Core/FormShotBackend.cs`): `SVSOption` の `AutoStart` / `BackendPath`、アプリへの切り替えは `SVSOpenApp`。同時起動、起動失敗、アプリ起動中、Rhino 終了時の動作を確認した。画面なしのエンジンが動いている間は FormShot アプリを直接起動するとエラーになる
- Claude から確認する方法: `RHINO_PACKAGE_DIRS` を指定して Rhino を `/runscript="-_RunPythonScript x.py"` で起動し、Idle イベントで操作する。py は `# -*- coding: utf-8 -*-` が必要。PBR マテリアルは `RenderContentType.NewContentFromTypeId` で作る(`CreateBasicMaterial` は PBR が失われる)
- FormShot のプリセット (`SVSMaterials`、`src/Core/PresetLibrary.cs`): `.rmtl` を直接書き出し、メモ欄の `formshot:<ID>` を `link.sync` の `preset` にする。Rhino の `SaveToFile` はサムネイル描画で 1 個約 1 秒かかるので使わない。2026-12-31 に Rhino で 325 個の読み込みと、塗装・金属の球の描画を確認した。ドラッグ&ドロップ操作は未確認
- 2026-12-31: フォルダー名を SakiViewShot に変えた後、Rhino 8.38 で確認: ビルド警告 0、E2E 6/6、描画、4 コマンドの登録、プリセット材質の適用(スクリプト)、ブロック、単位変更(mm→m)、Perspective と Front の切り替え。`RHINO_PACKAGE_DIRS` で登録された開発ビルドは、通常起動では読み込まれない(開発者ガイド記載の動作)
- 背景と照明 (`SVSEnvironment`、`src/Core/EnvironmentSpec.cs`、`src/Rhino/EnvironmentExtractor.cs`): 2026-12-31 に Rhino の Rendered と並べて確認(単色、グラデーション、壁紙、360° 環境の 4 方向、太陽、矩形・平行・点・スポットのライト)。ライトの係数は画像を見て決めた値
- FormShot は PNG / JPEG の環境画像をエラーなしで受け付けるが描画に使わないので `.hdr` に変換する。Rhino は環境画像を左右反転して映すので、反転して 90 度回す。`.exr` は未対応
- Rhino での撮影: `ViewCapture` は表示モードを切り替えた直後だと前のモードの画像になる(次のタイマーで撮る)。Rendered は `view.CaptureToBitmap(size, mode)` で撮る。SakiViewShot はこの方法では描画されない
- テクスチャ (`src/Rhino/TextureExtractor.cs`): `link.sync` の `textures` と `uvs` で送る。2026-12-31 に Rhino の Rendered と並べて確認(基本色、法線、バンプ、粗さ、メタリック、不透明度、発光、繰り返し・オフセット・回転、ボックスマッピング、適用量、手続き型、通常マテリアル、オフへの切り替え)。クリアコート、スペキュラーは FormShot 単体で確認。fuzz (Sheen)、サブサーフェス、ブロック内は未確認
- FormShot の入力名は `material.set_slot` のもの(`specular_roughness`、`base_metalness`、`geometry_opacity` など)。`displacement` は受け付けるが 0.37.0 では画像が変わらない。UV の v は下向き。画像は同じパスでも中身が変われば読み直す
- `StandardChildSlots` は `PbrBaseColor`=`Diffuse`、`PbrOpacity`=`Transparency` が同じ値。適用量はパーセント
- 地平面 (`SceneExtractor.Ground`): 自動で反映する。影のみは FormShot の shadow catcher、マテリアル表示は大きな板を `ground@…` パーツとして送る。2026-12-31 に Rhino で確認(オフ、影のみ、テクスチャ、高さ指定、鏡面)。新規ドキュメントの初期値はオン + 影のみ。`SVSOption` の `AutoFloor` は廃止(Core の `AutoFloor` は E2E 用に残る)
- 環境画像の向き (2026-12-31): HDR テクスチャはシミュレーション結果が存在しないキャッシュになるため `RenderTexture.Filename` を使う(以前は標準スタジオになっていた)。オフセット X の回転は向き・量とも一致。色が連続する画像で測ると、絶対的な向きは -X 方向では一致し、他の方向では最大 0.1 周ほどずれる。+X 方向では Rhino の表示に極が出る。原因は未解明。以前の「4 方向で一致」は 90 度ごとの単色画像で比べたもので、45 度までのずれは検出できない

- `SVSSave`: 送信待ちを反映してから `file.save`。2026-12-31 に Rhino で保存し、別の画面なしエンジンで開いて確認(テクスチャは `.fshot` に埋め込まれる)。FormShot アプリで開く操作は未確認
- 発光: PBR は `emission-multiplier` を掛ける(テクスチャは `multiply: true`)。「発光」マテリアル (`EmissionMaterialType`) は `intensity` を掛ける。2026-12-31 に Rhino で確認。「発光」マテリアルのテクスチャは未対応(スクリプトでは有効にできなかった)
- 発光の画素値の比較 (2026-12-31、レイトレース Cycles と): 発光色とテクスチャの両方があるとテクスチャが色を置き換える(両者同じ)。Cycles は不透明度で発光を弱めないが、FormShot の `geometry_opacity` は弱めるので、0.5 以上は倍率を 1/不透明度 にする(0.55 で 137→184、Cycles 192)。FormShot の neutral は中間の明るさで 8〜10 低い。0.5 未満(ガラス)は反射が加わって明るめ
- テクスチャのフィルタ: FormShot の初期値 trilinear は離れると模様が消えるので、送信後に `material.set_slot` で bilinear にする(`link.sync` は filter を受け付けない)。手を加えた扱いになると以後の書き換えが無視されるため、送る直前に trilinear へ戻す。2026-12-31 に E2E と、ユーザーの車のモデルで確認
- 別の PC で保存したファイルは環境画像の場所が違う。`Rhino.Render.Utilities.FindFile` で探し、見つからなければ警告する
- ランプは Cycles より暗く鮮やかさが低い。照明は `SVSEnvironment` で近づくが、残りの差は未解決。色の変換 `srgb` は暗部が Cycles に近い(プラグインは変更していない)

- 未解決: SakiViewShot 表示で保存したファイルを開き直すと、高い確率でビューが黒くなる(まれに Rhino が固まる。2026-12-31 のユーザー報告)。調査用に `SVSOption` の `Log`(既定 Off、`%LOCALAPPDATA%\SakiViewShot\logs`)を追加した。記録と報告のしかたは `docs/TROUBLE-LOG.ja.md`。車のモデルを起動と同時に開く方法で 3 回試し、再現しなかった

## 次にやること
1. v0.1.4 の zip を、開発環境でない Rhino に導入して、かんたんガイドの手順を確認する(`.rhp` のドラッグ&ドロップでのインストールは 2026-12-31 に確認済み)
2. マテリアル(`.rmtl`)をオブジェクトへドラッグ&ドロップする操作を確認する(手操作)。ライブラリパネルからの利用とサムネイルも
3. `SVSEnvironment` の未確認項目: 透明背景、写真や HDR の環境画像
4. (保留) FormShot の MCP / スキルとの併用調査。前回は結論を出す前に中断(記録は `~/.claude/projects/f--GitHub-RhinoFormShot/`)

## 設計上の注意
- FormShot は Y アップ・メートル。`(x, y, z) → (x, z, -y)`
- FormShot のドキュメントとレンダラーは 1 つなので、描画できるビューは 1 つ
- FormShot はパーツに最初に割り当てたマテリアルを保持するため、同期キーにマテリアル ID を含めている
- FormShot で New するとカメラも初期化されるので、再送信時にカメラも送り直す
- 未対応: 環境の強さ、面ごとのマテリアル、クリッピング平面、表示色
- 名称は SakiViewShot(2026-12-31 に RhinoFormShot から変更)。「FormShot」は接続先の製品を指すときだけ使う。GitHub のリポジトリも k-s-saki/SakiViewShot に変更済み
- ライセンスは MIT、著作権者は SAKIWAI Inc.。次のリリースから zip に含める
