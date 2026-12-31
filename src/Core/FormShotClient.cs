using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SakiViewShot.Core
{
    public sealed class FormShotException : Exception
    {
        public string Code { get; }
        public FormShotException(string code, string message) : base(message) => Code = code;
    }

    /// <summary>FormShot の scripting channel(ローカル TCP + 改行区切り JSON)クライアント。</summary>
    public sealed class FormShotClient : IDisposable
    {
        private readonly TcpClient _tcp;
        private readonly StreamReader _reader;
        private readonly Stream _stream;
        private readonly string _token;
        private int _id;

        private FormShotClient(int port, string token)
        {
            _tcp = new TcpClient { NoDelay = true, ReceiveTimeout = 60000, SendTimeout = 60000 };
            _tcp.Connect("127.0.0.1", port);
            _stream = _tcp.GetStream();
            _reader = new StreamReader(_stream, new UTF8Encoding(false));
            _token = token;
        }

        public static string DiscoveryPath()
        {
            var home = Environment.GetEnvironmentVariable("FORMSHOT_HOME");
            if (string.IsNullOrEmpty(home))
                home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(home, ".formshot", "scripting.json");
        }

        public static FormShotClient Connect()
        {
            var path = DiscoveryPath();
            if (!File.Exists(path))
                throw new FormShotException("not_running", "FormShot が起動していません (" + path + " がありません)");
            var info = JsonNode.Parse(File.ReadAllText(path));
            if ((int)info["protocol"] != 1)
                throw new FormShotException("protocol", "未対応の scripting protocol です");
            return new FormShotClient((int)info["port"], (string)info["token"]);
        }

        public JsonNode Call(string op, JsonObject fields = null)
        {
            var message = fields ?? new JsonObject();
            // 返事がないまま止まったときに、どの要求かが分かるようにする(内容は記録しない)
            using var scope = Log.Enabled
                ? Log.Scope($"FormShot {op} {(string)message["name"]}", quiet: true) : null;
            var id = ++_id;
            message["id"] = id;
            message["token"] = _token;
            message["op"] = op;
            var bytes = Encoding.UTF8.GetBytes(message.ToJsonString() + "\n");
            _stream.Write(bytes, 0, bytes.Length);

            while (true)
            {
                var line = _reader.ReadLine();
                if (line == null) throw new IOException("FormShot が接続を閉じました");
                var reply = JsonNode.Parse(line);
                if (reply["id"] == null || (int)reply["id"] != id) continue;
                var error = reply["error"];
                if (error != null)
                {
                    Log.Write($"FormShot {op} のエラー: {(string)error["code"]} {(string)error["message"]}");
                    throw new FormShotException((string)error["code"], (string)error["message"]);
                }
                return reply["result"];
            }
        }

        public JsonNode Command(string name, JsonObject args = null) =>
            Call("command", new JsonObject { ["name"] = name, ["args"] = args ?? new JsonObject() });

        public void Dispose() => _tcp.Dispose();
    }
}
