# SakiViewShot かんたんガイド

[English](QUICKSTART.md)

Rhino は使っているけれど、FormShot は初めて、という方向けの説明です。
詳しい設定や制限は[ユーザーズガイド](USER-GUIDE.ja.md)を見てください。

## これは何?

Rhino のビュー表示モードに **SakiViewShot** が増えます。このモードにしたビューには、モデルの写実的なレンダリング画像が表示されます。

画像を描くのは [FormShot](https://github.com/nodemode-dev/formshot) という別のレンダリングソフトです。
プラグインが、Rhino の形状、マテリアル、視点を FormShot へ自動で送ります。
ふだんは FormShot の画面を開く必要はなく、操作は Rhino だけで済みます。

SakiViewShot は非公式のプラグインで、FormShot の開発元および McNeel 社とは関係がありません。

## 準備(最初の 1 回だけ)

Windows と Rhino 8.38 以降が必要です。

1. **FormShot を入手する。** [FormShot](https://github.com/nodemode-dev/formshot) の Windows portable 版(0.37.0 で確認)をダウンロードして、好きな場所に展開します。
2. **プラグインを入手する。** [Releases](https://github.com/k-s-saki/SakiViewShot/releases) から `SakiViewShot-<版>.zip` をダウンロードします。ファイルのプロパティで「許可する(ブロックの解除)」を確認してから、移動しない場所に展開します。
3. **インストールする。** `SakiViewShot.rhp` を Rhino のウィンドウにドラッグ&ドロップして、Rhino を再起動します。
4. **FormShot の場所を教える。** Rhino で `SVSOption` を実行し、`BackendPath` で、展開した FormShot のフォルダーにある `formshot-engine-backend.exe` を選んで、Enter で確定します。

## まず 1 枚表示する

1. 球など、何かオブジェクトを作ります。
2. Perspective ビューのタイトルのメニューから **SakiViewShot** を選びます。
3. しばらく待ちます。FormShot は裏で自動的に起動します。
4. ビュー下の帯の数字が `128/128` になれば完成です(帯の文字は「レンダリング中」のままです)。

視点を動かしている間は Rhino の通常の表示になり、止めるとレンダリング画像に切り替わります。
形状やマテリアルを変えた場合も、自動で描き直します。

## マテリアルを付ける

Rhino の物理ベースマテリアルは、色、メタリック、粗さ、クリアコートなどがそのまま使えます。
加えて、FormShot に付属するプリセット(金属、塗装、ガラス、布など。0.37.0 では 325 個)も使えます。

1. Rhino で `SVSMaterials` を実行します(最初の 1 回だけ)。
   `ドキュメント\SakiViewShot Materials\` に、分類ごとのマテリアルファイル(`.rmtl`)ができます。
2. エクスプローラーでそのフォルダーを開き、使いたいファイルをオブジェクトにドラッグ&ドロップします。
   例: `Paint\Metallic paint, red.rmtl`

知っておくこと:

- Rhino のマテリアルパネルには、モデルで使っているものだけが表示されます。
- ラメなどの質感は、SakiViewShot の画像にだけ出ます。Rhino のシェーディング表示は近似です。
- プリセットは、Rhino で色などを変えてもレンダリングには反映されません。色を調整したい場合は、物理ベースマテリアルを新しく作ってください。

## 背景と照明を Rhino に合わせる

最初は FormShot の標準スタジオ(明るい撮影スタジオ風の照明)で表示されます。
Rhino で背景や照明を設定して `SVSEnvironment` コマンドで送ると、Rhino の Rendered 表示に近い見た目になります。

1. Rhino で、いつものように設定します。必要なものだけで構いません。

   | 設定するもの | Rhino での操作 |
   |---|---|
   | 背景(単色、グラデーション、360° 環境、壁紙) | レンダリングパネル。壁紙の画像は `Wallpaper` コマンドで置きます |
   | スカイライト | レンダリングパネル |
   | 太陽 | `Sun` コマンド |
   | ライト | `PointLight`、`Spotlight`、`RectangularLight`、`DirectionalLight` |

2. 送りたいビュー(壁紙はこのビューのものを使います)をクリックしてから、`SVSEnvironment` を実行し、Enter を押します。
   コマンド欄に、送った内容が表示されます。
3. そのビューを **SakiViewShot** 表示にします(すでにそうなら、自動で描き直します)。

知っておくこと:

- **Rhino の設定を変えても自動では反映されません。** もう一度 `SVSEnvironment` を実行してください。
- 標準スタジオに戻すには、`SVSEnvironment` の `Studio` オプションを選びます。
- 送った内容は、Rhino を終了するまで有効です。次に起動したときは、もう一度実行してください。
- 地平面(`GroundPlane` コマンド)の設定とマテリアルは、`SVSEnvironment` を使わなくても自動で反映します。
- 単色などの背景だけを指定した場合、照明は標準スタジオのままです。ライトや太陽を目立たせたいときは、スカイライトを Off にします。
- 影の濃さや、球に映り込む色は、Rhino と少し違います。

## 画像を保存する

`ViewCaptureToFile` を実行します。レンダリングが完成してから保存するので、少し待ちます(CPU では数十秒かかることがあります)。

## FormShot で続きを調整する

`SVSSave` を実行すると、モデルを FormShot の `.fshot` ファイルに保存できます。FormShot アプリで開いて調整してください(FormShot での変更は Rhino に戻りません)。

## いまできないこと

- テクスチャのうち、異方性やディスプレイスメントなど一部の欄は反映されません。
- 背景と照明は Rhino の Rendered 表示と完全には一致せず、自動でも反映されません(`SVSEnvironment` で送ります)。
- **同時にレンダリングできるビューは 1 つ**です。
- 曲線、点、寸法は表示されません。
- 1 つのオブジェクトに付くマテリアルは 1 つです(面ごとの指定は反映されません)。

## うまくいかないとき

| 症状 | 対処 |
|---|---|
| シェーディング表示と変わらず、ビュー下に帯も出ない | プラグインが読み込まれていません。`PlugInManager` で SakiViewShot の状態を確認してください |
| 「FormShot が起動していません」と出る | `SVSOption` の `BackendPath` を指定してください |
| 画像が古いまま | `SVSResync` を実行してください |
| Rhino で変えた背景やライトが反映されない | `SVSEnvironment` をもう一度実行してください |
| FormShot.exe を開くと「another copy of its engine holds its data folder」と出る | FormShot の画面は、Rhino の `SVSOpenApp` コマンドで開いてください |

FormShot の画面で別の作業をしている場合は、先に保存してください。プラグインは、開いている FormShot のドキュメントにモデルを追加し、カメラと床の設定を書き換えます。
