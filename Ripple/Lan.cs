using System.Net;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;

partial class Program
{
    static HttpListener lan;
    static string lanUrl = "", lanKey = "", lanStatus = "Off";
    static bool PrivateIp(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && (b[0] == 10 || b[0] == 192 && b[1] == 168 || b[0] == 172 && b[1] >= 16 && b[1] <= 31);
    }

    static void StopLan()
    {
        lan?.Close();
        lan = null;
        lanKey = lanUrl = "";
        lanStatus = "Off";
    }

    static void StartLan(string address, bool tls)
    {
        if (!IPAddress.TryParse(address, out var ip) || !PrivateIp(ip) || !System.Net.NetworkInformation.NetworkInterface.GetAllNetworkInterfaces().SelectMany(x => x.GetIPProperties().UnicastAddresses).Any(x => x.Address.Equals(ip)))
            throw new Exception("Enter this PC's private LAN IPv4 address.");
        StopLan();
        var listener = new HttpListener();
        string prefix = (tls ? "https://" : "http://") + ip + ":8751/";
        try
        {
            listener.Prefixes.Add(prefix);
            listener.Start();
        }
        catch
        {
            listener.Close();
            throw new Exception("Cannot bind LAN port. See documentation for Windows URL reservation and firewall.");
        }

        lan = listener;
        lanUrl = prefix;
        lanKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(16));
        lanStatus = "Playback access enabled";
        _ = Task.Run(async () =>
        {
            try
            {
                while (listener.IsListening)
                {
                    var c = await listener.GetContextAsync();
                    _ = LanRequest(c, prefix);
                }
            }
            catch
            {
            }
        });
    }

    static async Task LanRequest(HttpListenerContext c, string prefix)
    {
        using var res = c.Response;
        var req = c.Request;
        try
        {
            res.Headers["Cache-Control"] = "no-store";
            res.Headers["X-Frame-Options"] = "DENY";
            res.Headers["Referrer-Policy"] = "no-referrer";
            res.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'";
            if (req.Headers["Host"] != new Uri(prefix).Authority || req.RemoteEndPoint == null || !PrivateIp(req.RemoteEndPoint.Address) || lanUrl != prefix)
            {
                res.StatusCode = 403;
                return;
            }

            string content;
            if (req.HttpMethod == "GET" && req.RawUrl == "/")
            {
                res.ContentType = "text/html; charset=utf-8";
                content = LanPage;
            }
            else
            {
                if (req.HttpMethod != "POST" || req.Headers["Origin"] != prefix.TrimEnd('/') || req.ContentLength64 is < 0 or > 2048 || lanKey == "" || !CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(req.Headers["X-Ripple-Key"] ?? ""), Encoding.UTF8.GetBytes(lanKey)))
                {
                    res.StatusCode = 403;
                    return;
                }

                res.ContentType = "application/json";
                var d = JsonSerializer.Deserialize<JsonElement>(await new StreamReader(req.InputStream).ReadToEndAsync());
                var value = await ui.InvokeAsync<object>(() =>
                {
                    if (shuttingDown || lanUrl != prefix || lanKey == "" || req.Headers["X-Ripple-Key"] != lanKey)
                        throw new Exception("Session ended");
                    switch (req.RawUrl)
                    {
                        case "/state":
                            return new
                            {
                                sounds = db.items.Where(x => x.enabled && x.file != "").Select(x => x.cmd).ToArray(),
                                queued = waiting.Count,
                                active = playing.Count,
                                mute = db.mute,
                                video = videoPlaying,
                                rewards = db.rewards.Where(x => x.enabled).Select(x => new { x.id, x.title }).ToArray()
                            };
                        case "/play":
                            var r = db.items.Find(x => x.enabled && x.file != "" && x.cmd == Str(d, "cmd"));
                            if (r != null)
                                Trigger(r);
                            break;
                        case "/reward":
                            var reward = db.rewards.Find(x => x.enabled && x.id == Str(d, "id"));
                            if (reward != null)
                                PlayReward(reward);
                            break;
                        case "/stop":
                            StopAll();
                            StopVideo();
                            break;
                        case "/skip":
                            if (playing.Count > 0)
                                End(playing[0]);
                            else if (videoPlaying)
                                SkipVideo();
                            break;
                        case "/clear":
                            waiting.Clear();
                            videos.Clear();
                            break;
                        default:
                            throw new Exception("Playback endpoint only");
                    }

                    return true;
                });
                content = JsonSerializer.Serialize(value);
            }

            var bytes = Encoding.UTF8.GetBytes(content);
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes);
        }
        catch
        {
            res.StatusCode = 400;
        }
    }

    const string LanPage = """
 <!doctype html><html lang=en><meta charset=utf-8><meta name=viewport content="width=device-width,initial-scale=1"><title>Ripple remote playback</title><style>
 body{background:#101016;color:#f5f4fc;font:16px system-ui;margin:20px;max-width:800px}h1{color:#c2adff}button,input{font:inherit;padding:12px;margin:5px;background:#292936;border:1px solid #514668;border-radius:9px;color:inherit}input{max-width:90%}#sounds{display:flex;flex-wrap:wrap}p{color:#aaaabd}
 </style><h1>Ripple • Remote playback</h1><p>Trusted local network only. Enter the temporary key shown in the PC dashboard. Check that the address starts with HTTPS; HTTP is unencrypted.</p><input id=key type=password placeholder="Access key" autocomplete=off><button onclick="login()">Connect</button><button onclick="logout()">Disconnect</button><p id=status></p><div id=controls hidden><button onclick="call('stop')">Stop</button><button onclick="call('skip')">Skip</button><button onclick="call('clear')">Clear queue</button><div id=sounds></div></div><script>
 let session='';const $=id=>document.getElementById(id);
 async function api(p,d={}){let r=await fetch('/'+p,{method:'POST',headers:{'X-Ripple-Key':session,'Content-Type':'application/json'},body:JSON.stringify(d)});if(!r.ok)throw Error('Access denied or session expired');return r.json()}
 async function refresh(){if(!session)return;try{let s=await api('state');$('controls').hidden=false;$('status').textContent=s.active+' playing · '+s.queued+' queued'+(s.mute?' · Muted':'');let x=$('sounds');if(x.dataset.list!==JSON.stringify([s.sounds,s.rewards])){x.dataset.list=JSON.stringify([s.sounds,s.rewards]);x.replaceChildren();for(let cmd of s.sounds){let b=document.createElement('button');b.textContent=cmd;b.onclick=()=>call('play',{cmd});x.append(b)}for(let r of s.rewards){let b=document.createElement('button');b.textContent=r.title;b.onclick=()=>call('reward',{id:r.id});x.append(b)}}}catch(e){logout();$('status').textContent=e.message}}
 async function login(){session=$('key').value.trim().toUpperCase();$('key').value='';await refresh()}
 function logout(){session='';$('controls').hidden=true;$('status').textContent='Disconnected'}
 async function call(p,d){try{await api(p,d);await refresh()}catch(e){$('status').textContent=e.message}}
 setInterval(refresh,3000);
 </script></html>
 """;
}
