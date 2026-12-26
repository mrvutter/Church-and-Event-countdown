using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;

namespace ChurchCountdownTimer;

/// <summary>
/// A tiny web page so a phone on the church Wi-Fi can drive the timer (start, pause, +1 min, send a message).
/// Every request must carry the 4-digit code shown on the operator screen.
/// Built on a plain socket so it needs no admin rights or extra installs.
/// </summary>
public sealed class RemoteServer : IDisposable
{
    private TcpListener? _listener;
    private CancellationTokenSource? _cts;
    private readonly Func<string> _stateJson;
    private readonly Action<string, string> _command;
    private readonly string _pin;
    // After 5 wrong codes a device is locked out for 10 minutes, so the code cannot be guessed.
    private readonly Dictionary<IPAddress, (int fails, DateTime until)> _fails = new();

    public int Port { get; }

    public RemoteServer(int port, string pin, Func<string> stateJson, Action<string, string> command)
    {
        Port = port; _pin = pin; _stateJson = stateJson; _command = command;
    }

    public void Start()
    {
        _cts = new CancellationTokenSource();
        _listener = new TcpListener(IPAddress.Any, Port);
        _listener.Start();
        _ = AcceptLoop(_cts.Token);
    }

    public static List<string> LocalAddresses() =>
        NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().UnicastAddresses)
            .Where(a => a.Address.AddressFamily == AddressFamily.InterNetwork && !a.Address.ToString().StartsWith("169.254."))
            .Select(a => a.Address.ToString())
            .Distinct().ToList();

    private async Task AcceptLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener!.AcceptTcpClientAsync(ct); }
            catch { return; }
            _ = Task.Run(() => Handle(client), ct);
        }
    }

    private async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.ReceiveTimeout = 5000;
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.UTF8, false, 4096, leaveOpen: true);
                var requestLine = await reader.ReadLineAsync() ?? "";
                string? header;
                while (!string.IsNullOrEmpty(header = await reader.ReadLineAsync())) { }

                var parts = requestLine.Split(' ');
                var target = parts.Length > 1 ? parts[1] : "/";
                var q = target.IndexOf('?');
                var path = q >= 0 ? target[..q] : target;
                var query = ParseQuery(q >= 0 ? target[(q + 1)..] : "");
                query.TryGetValue("k", out var key);

                if (path == "/favicon.ico") { await Write(stream, 404, "text/plain", "not found"); return; }
                var ip = (client.Client.RemoteEndPoint as IPEndPoint)?.Address ?? IPAddress.None;
                bool locked;
                lock (_fails) locked = _fails.TryGetValue(ip, out var f) && f.until > DateTime.UtcNow;
                bool ok = !locked && key != null && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
                    Encoding.UTF8.GetBytes(key), Encoding.UTF8.GetBytes(_pin));
                if (!ok)
                {
                    lock (_fails)
                    {
                        var f = _fails.GetValueOrDefault(ip);
                        f.fails++;
                        if (f.fails >= 5) { f.until = DateTime.UtcNow.AddMinutes(10); f.fails = 0; }
                        _fails[ip] = f;
                    }
                    await Write(stream, 403, "text/html; charset=utf-8",
                        "<meta name=viewport content='width=device-width'><body style='font:18px system-ui,sans-serif;background:#141414;color:#ededed;padding:30px'>" +
                        "Open the exact link shown in the Countdown Timer window (it includes the access code).</body>");
                    return;
                }

                switch (path)
                {
                    case "/":
                        await Write(stream, 200, "text/html; charset=utf-8", Page.Replace("__PIN__", _pin));
                        break;
                    case "/api/state":
                        await Write(stream, 200, "application/json", _stateJson());
                        break;
                    case "/api/cmd":
                        query.TryGetValue("c", out var cmd);
                        query.TryGetValue("text", out var text);
                        _command(cmd ?? "", text ?? "");
                        await Write(stream, 200, "application/json", _stateJson());
                        break;
                    default:
                        await Write(stream, 404, "text/plain", "not found");
                        break;
                }
            }
            catch { /* a dropped phone connection must never affect the timer */ }
        }
    }

    private static Dictionary<string, string> ParseQuery(string qs)
    {
        var d = new Dictionary<string, string>();
        foreach (var pair in qs.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var i = pair.IndexOf('=');
            var k = Uri.UnescapeDataString((i >= 0 ? pair[..i] : pair).Replace('+', ' '));
            var v = i >= 0 ? Uri.UnescapeDataString(pair[(i + 1)..].Replace('+', ' ')) : "";
            d[k] = v;
        }
        return d;
    }

    private static async Task Write(Stream s, int code, string type, string body)
    {
        var bytes = Encoding.UTF8.GetBytes(body);
        var status = code switch { 200 => "OK", 403 => "Forbidden", _ => "Not Found" };
        var head = $"HTTP/1.1 {code} {status}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\n" +
                   "Cache-Control: no-store\r\nConnection: close\r\n\r\n";
        await s.WriteAsync(Encoding.ASCII.GetBytes(head));
        await s.WriteAsync(bytes);
        await s.FlushAsync();
    }

    public void Dispose()
    {
        _cts?.Cancel();
        try { _listener?.Stop(); } catch { }
    }

    private const string Page = """
<!doctype html><html><head><meta charset="utf-8">
<meta name="viewport" content="width=device-width,initial-scale=1,user-scalable=no">
<title>Countdown Remote</title>
<style>
 body{margin:0;font-family:Geist,system-ui,-apple-system,"Segoe UI",sans-serif;background:#141414;color:#ededed;padding:16px;-webkit-font-smoothing:antialiased}
 #time{font-size:23vw;font-weight:700;letter-spacing:-.02em;text-align:center;font-variant-numeric:tabular-nums;line-height:1.1}
 #over{font-size:7vw;font-weight:600;text-align:center;font-variant-numeric:tabular-nums;line-height:1.2;min-height:1.2em}
 #info{text-align:center;color:#9C9C9C;font-size:15px;margin-bottom:16px;min-height:1.3em}
 .g{display:grid;grid-template-columns:1fr 1fr 1fr;gap:8px;margin-bottom:8px}
 button{font-family:inherit;font-size:17px;font-weight:500;line-height:24px;padding:16px 6px;border:0;border-radius:10px;background:#2A2A2A;color:#ededed;box-shadow:inset 0 1px #ffffff14;transition:transform .12s}
 button:active{transform:scale(.97);filter:brightness(1.25)} .big{grid-column:span 3;background:#c08532;color:#141414;font-weight:600}
 .red{background:#3a2016;color:#e8917e} input{width:100%;box-sizing:border-box;font-family:inherit;font-size:17px;padding:14px;border-radius:10px;border:1px solid #353535;background:#202020;color:#ededed;margin-bottom:8px}
</style></head><body>
<div id="time">--:--</div><div id="over"></div><div id="info"></div>
<div class="g"><button class="big" id="go" onclick="c('toggle')">Start / Pause</button>
<button onclick="c('sub60')">−1 min</button><button onclick="c('add60')">+1 min</button><button onclick="c('add300')">+5 min</button>
<button onclick="c('reset')">Clear</button><button onclick="c('hide')">Show / Hide</button><button class="red" onclick="c('clear')">Clear msg</button></div>
<input id="msg" placeholder="Message to the stage screen"><div class="g"><button class="big" onclick="c('msg',document.getElementById('msg').value)">Send message</button></div>
<script>
const K='__PIN__';
function show(s){const t=document.getElementById('time');t.textContent=s.time;t.style.color=s.color;
 const o=document.getElementById('over');o.textContent=s.over;o.style.color=s.color;document.getElementById('go').textContent=s.go;
 document.getElementById('info').textContent=(s.running?'Running':'Paused')+(s.visible?' · on screen':' · hidden')+(s.message?' · "'+s.message+'"':'');}
function c(cmd,text){fetch('/api/cmd?k='+K+'&c='+cmd+(text!==undefined?'&text='+encodeURIComponent(text):'')).then(r=>r.json()).then(show);}
function poll(){fetch('/api/state?k='+K).then(r=>r.json()).then(show).catch(()=>{document.getElementById('info').textContent='Not connected';});}
setInterval(poll,500);poll();
</script></body></html>
""";
}
