// 実際に起動している FormShot に対する end-to-end テスト(Rhino は不要)。
// FormShot を起動してから: dotnet run --project tests/E2E -- <出力フォルダ>
using System.Collections.Concurrent;
using SakiViewShot.Core;

var output = Directory.CreateDirectory(args.Length > 0 ? args[0] : "e2e-out").FullName;
var frames = new BlockingCollection<Frame>();
var failures = 0;

void Check(bool ok, string what)
{
    Console.WriteLine((ok ? "PASS " : "FAIL ") + what);
    if (!ok) failures++;
}

Frame Next(CameraState camera, string name)
{
    var until = DateTime.UtcNow.AddSeconds(90);
    while (DateTime.UtcNow < until)
    {
        if (!frames.TryTake(out var f, 1000)) continue;
        if (f.Completed && f.Camera.NearlyEquals(camera))
        {
            File.WriteAllBytes(Path.Combine(output, name + ".png"), f.Png);
            return f;
        }
    }
    return null;
}

// Rhino 座標(mm, Z アップ)の正方形。XZ 平面に立てて、-Y 方向のカメラから見る。
SceneItem Square(string key, double cx, double cz, double half, double r, double g, double b)
{
    var corners = new[] { (-half, -half), (half, -half), (half, half), (-half, half) };
    var positions = corners.SelectMany(c => CameraMath.ToYUp(cx + c.Item1, 0, cz + c.Item2, 0.001))
        .Select(v => (float)v).ToArray();
    var material = new MaterialSpec("m-" + key, 0, 0, 0, 0, 1, 1, r, g, b, false, 1.5);
    return new SceneItem(key, key, positions, null, new[] { 0, 1, 2, 0, 2, 3 }, material);
}

CameraState Camera(bool parallel, double l, double r, double b, double t) =>
    CameraMath.FromFrustum(new double[] { 0, -4000, 0 }, new double[] { 0, 1, 0 }, new double[] { 0, 0, 1 },
        4000, l, r, b, t, parallel ? 1 : 100, parallel, 0.001);

var options = new SessionOptions { Samples = 8, Denoise = false, AutoFloor = false };
using var session = new RenderSession(options, 400, 300, frames.Add, s => Console.WriteLine("  status: " + s));

// frustum は near=100 で、奥行き 4000 の位置に幅 2000 x 高さ 1500 が写る
var persp = Camera(false, -25, 25, -18.75, 18.75);
var red = Square("red", 500, 250, 100, 1, 0, 0);
var green = Square("green", -500, -250, 100, 0, 1, 0);

session.SetScene("rhino:e2e", new[] { red, green });
session.SetCamera(persp);
var texture = Path.Combine(output, "texture.png");
// 4x4 の黄色い PNG
File.WriteAllBytes(texture, Convert.FromBase64String(
    "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAIAAAAmkwkpAAAAEklEQVR4nGP8f4cBDpgQTHwcAF7JAeNUJVMCAAAAAElFTkSuQmCC"));
session.Start();
Check(Next(persp, "1_perspective") != null, "perspective の収束フレームを受信");

var shifted = Camera(false, -15, 35, -18.75, 18.75);
session.SetCamera(shifted);
Check(Next(shifted, "2_shifted") != null, "シフトした frustum(2点透視相当)");

var ortho = Camera(true, -1000, 1000, -750, 750);
session.SetCamera(ortho);
Check(Next(ortho, "3_parallel") != null, "平行投影");

while (frames.TryTake(out _)) { }
session.SetScene("rhino:e2e", new[] { red with { Material = red.Material with { EmissionR = 0, EmissionB = 1 } } });
Check(Next(ortho, "4_edited") != null, "削除とマテリアル変更の反映");


while (frames.TryTake(out _)) { }
var textured = red with
{
    Uvs = new float[] { 0, 1, 1, 1, 1, 0, 0, 0 },
    Material = red.Material with
    {
        EmissionR = 1, EmissionG = 1, EmissionB = 1,
        Textures = new TextureSet(new[] { new TextureSpec("emission_color", texture, "srgb") }),
    },
};
session.SetScene("rhino:e2e", new[] { textured });
Check(Next(ortho, "4b_textured") != null, "テクスチャ付きマテリアルの反映");

// フィルタを切り替えた後も、Rhino 側の変更が反映されること
string Slot()
{
    using var client = FormShotClient.Connect();
    foreach (var m in client.Command("scene.summary")["materials"].AsArray())
    {
        if ((string)m["name"] != textured.Material.Name) continue;
        var slots = client.Command("material.get", new() { ["key"] = (string)m["key"] })["material"]["slots"];
        return string.Join(",", slots.AsObject().Select(s => s.Key + ":" + (string)s.Value["filter"]));
    }
    return "";
}
Check(Slot() == "emission_color:bilinear", "テクスチャのフィルタは bilinear: " + Slot());
while (frames.TryTake(out _)) { }
session.SetScene("rhino:e2e", new[] { textured with
    { Material = textured.Material with { Textures = new TextureSet(new[] { new TextureSpec("base_color", texture, "srgb") }) } } });
Check(Next(ortho, "4c_retextured") != null && Slot() == "base_color:bilinear", "テクスチャの差し替え: " + Slot());

while (frames.TryTake(out _)) { }
session.Resize(320, 240);
Check(Next(ortho, "5_resized") != null, "ビューサイズ変更");

while (frames.TryTake(out _)) { }
using (var other = FormShotClient.Connect()) other.Command("file.new");
session.SetScene("rhino:e2e", new[] { red, Square("glass", -500, 250, 100, 0, 0, 0) with
    { Material = new MaterialSpec("glass", 0.9, 0.9, 0.9, 0, 0, 0.1, 0, 0, 0, true, 1.52) } });
Thread.Sleep(3000);
while (frames.TryTake(out var f)) if (f.Completed) File.WriteAllBytes(Path.Combine(output, "6_after_new.png"), f.Png);
Check(File.Exists(Path.Combine(output, "6_after_new.png")), "FormShot で New した後の再送信");

return failures;
