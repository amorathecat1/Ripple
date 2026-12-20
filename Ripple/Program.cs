using System.Net;
using System.IO;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Security.Cryptography;
using Application = System.Windows.Forms.Application;
using Control = System.Windows.Forms.Control;

partial class Program
{
    const string url = "http://127.0.0.1:8750/";
    static string home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "RippleBot"), config = Path.Combine(home, "settings.json"), auth = Path.Combine(home, "login.dat");
    static Rules db = new();
    static Control ui = new();
    static bool shuttingDown;
    static string status = "Offline", activity = "Ready", code = "";
    static void Open() => Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    static void Persist()
    {
        File.WriteAllText(config + ".tmp", JsonSerializer.Serialize(db));
        File.Move(config + ".tmp", config, true);
    }

    static readonly SoundPicker picker = new();
    static readonly HashSet<string> folders = new(StringComparer.OrdinalIgnoreCase);
    [STAThread]
    static void Main()
    {
        using var mutex = new Mutex(true, "Local\\RippleBot8750", out bool first);
        if (!first)
        {
            Open();
            return;
        }

        try
        {
            Directory.CreateDirectory(home);
            if (File.Exists(config) && !File.Exists(config + ".pre05"))
                File.Copy(config, config + ".pre05");
            foreach (var path in new[]
            {
                auth,
                ownerFile
            }

            )
                if (File.Exists(path) && !File.Exists(path + ".pre05"))
                    File.Copy(path, path + ".pre05");
            if (File.Exists(config))
                db = JsonSerializer.Deserialize<Rules>(File.ReadAllText(config))!;
            else
            {
                db.folder = Path.Combine(home, "Sounds");
                Directory.CreateDirectory(db.folder);
                var demo = Path.Combine(db.folder, "Chime.wav");
                using (var f = File.Create(demo))
                    typeof(Program).Assembly.GetManifestResourceStream("Ripple.Chime.wav")!.CopyTo(f);
                db.Save("", new("!ping", demo));
                db.Save("", new("!time", "", "Local time is {time}"));
                Persist();
            }

            if (db.client != AuthSetup.ClientId)
            {
                bool reauth = AuthSetup.Migrate(db, config, auth, ownerFile);
                Persist();
                if (reauth)
                {
                    status = "Reconnect Twitch once";
                    activity = "Ripple now has its own Twitch application. Your settings are unchanged.";
                }
            }

            using var server = new HttpListener();
            server.Prefixes.Add(url);
            server.Start();
            ui.CreateControl();
            _ = ui.Handle;
            if (File.Exists(logPath))
                history = JsonSerializer.Deserialize<History>(File.ReadAllText(logPath))!;
            Devices();
            var menu = new ContextMenuStrip();
            menu.Items.Add("Open dashboard", null, (_, _) => Open());
            menu.Items.Add("Stop sound", null, (_, _) =>
            {
                StopAll();
                StopVideo();
            });
            menu.Items.Add("Exit Ripple", null, async (_, _) => await ExitRipple());
            using var icon = new NotifyIcon
            {
                Icon = new System.Drawing.Icon(typeof(Program).Assembly.GetManifestResourceStream("Ripple.Ripple.ico")!),
                Visible = true,
                Text = "Ripple • Twitch bot",
                ContextMenuStrip = menu
            };
            icon.DoubleClick += (_, _) => Open();
            var html = new StreamReader(typeof(Program).Assembly.GetManifestResourceStream("Ripple.index.html")!).ReadToEnd();
            _ = Task.Run(async () =>
            {
                try
                {
                    while (server.IsListening)
                    {
                        var c = await server.GetContextAsync();
                        _ = Handle(c, html);
                    }
                }
                catch (HttpListenerException)when (!server.IsListening)
                {
                }
                catch (ObjectDisposedException)
                {
                }
            });
            ui.BeginInvoke(new Action(() =>
            {
                if (db.settings.auto && File.Exists(auth))
                    Start(false);
                if (db.settings.dashboard && !Environment.GetCommandLineArgs().Contains("--silent"))
                    Open();
            }));
            Application.Run();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "Ripple startup");
        }
    }

    static async Task Handle(HttpListenerContext c, string html)
    {
        using var res = c.Response;
        var req = c.Request;
        try
        {
            if (req.Headers["Host"] != "127.0.0.1:8750")
            {
                res.StatusCode = 403;
                return;
            }

            res.Headers["Cache-Control"] = "no-store";
            res.Headers["X-Frame-Options"] = "DENY";
            res.Headers["Content-Security-Policy"] = "default-src 'none'; style-src 'unsafe-inline'; script-src 'unsafe-inline'; connect-src 'self'; frame-ancestors 'none'";
            string content;
            if (req.HttpMethod == "GET" && req.RawUrl == "/")
            {
                res.ContentType = "text/html; charset=utf-8";
                content = html;
            }
            else
            {
                if (req.HttpMethod != "POST" || req.Headers["Origin"] != url.TrimEnd('/') || req.Headers["X-Ripple"] != "1" || req.ContentLength64 is < 0 or > 2097152)
                {
                    res.StatusCode = 403;
                    return;
                }

                res.ContentType = "application/json";
                try
                {
                    var data = JsonSerializer.Deserialize<JsonElement>(await new StreamReader(req.InputStream).ReadToEndAsync());
                    var work = await ui.InvokeAsync<object>(() => Remote(req.RawUrl!, data));
                    content = await (Task<string>)work;
                }
                catch (Exception e)
                {
                    content = JsonSerializer.Serialize(new { error = e.Message });
                }
            }

            var bytes = Encoding.UTF8.GetBytes(content);
            res.ContentLength64 = bytes.Length;
            await res.OutputStream.WriteAsync(bytes);
        }
        catch
        {
        }
    }

    static async Task<string> Remote(string path, JsonElement d)
    {
        if (shuttingDown)
            throw new InvalidOperationException("Ripple is shutting down.");
        object value;
        switch (path)
        {
            case "/rewards":
                value = await RewardList();
                break;
            case "/obsTest":
                value = await TestObs();
                break;
            case "/info":
                await Info();
                value = true;
                break;
            case "/categories":
                value = await Search(Str(d, "q"));
                break;
            case "/change":
                value = await Change(Str(d, "title").Trim(), Str(d, "game").Trim());
                break;
            default:
                value = Api(path, d);
                break;
        }

        return JsonSerializer.Serialize(value);
    }

    static HashSet<string> scanned = new();
    static object Api(string path, JsonElement d)
    {
        string Get(string k) => d.GetProperty(k).GetString()!;
        bool FolderAllowed(string f) => folders.Contains(f) || db.items.Any(x => x.random && x.file == f);
        bool Known(string f) => scanned.Contains(f) || db.items.Any(x => x.file == f);
        switch (path)
        {
            case "/lanStart":
                StartLan(Get("address"), d.GetProperty("tls").GetBoolean());
                break;
            case "/lanStop":
                StopLan();
                break;
            case "/rewardSave":
                var reward = d.Deserialize<Reward>()!;
                if (reward.id == "" || reward.title == "" || reward.volume is < 0 or > 100 || reward.file == "" || !(reward.random ? Directory.Exists(reward.file) : File.Exists(reward.file)) || !reward.random && !(reward.video ? VideoFile(reward.file) : Path.GetExtension(reward.file).ToLowerInvariant()is ".wav" or ".mp3"))
                    throw new Exception("Select a valid reward and file or folder.");
                db.rewards.RemoveAll(x => x.id == reward.id);
                db.rewards.Add(reward);
                Persist();
                RestartRewards();
                break;
            case "/rewardDrop":
                db.rewards.RemoveAll(x => x.id == Get("id"));
                Persist();
                RestartRewards();
                break;
            case "/rewardTest":
                PlayReward(d.Deserialize<Reward>()!);
                break;
            case "/obsSave":
                int port = d.GetProperty("port").GetInt32();
                if (port is < 1 or > 65535)
                    throw new Exception("Invalid OBS port.");
                StopVideo();
                db.obsPort = port;
                db.obsSource = Get("source").Trim();
                if (Get("password") != "")
                    File.WriteAllBytes(obsSecret, ProtectedData.Protect(Encoding.UTF8.GetBytes(Get("password")), null, DataProtectionScope.CurrentUser));
                Persist();
                break;
            case "/videoBrowse":
                using (var video = new OpenFileDialog
                {
                    Filter = "Video|*.mp4;*.mkv;*.webm;*.mov;*.avi",
                    InitialDirectory = db.folder
                }

                )
                {
                    using var parent = new Form
                    {
                        TopMost = true,
                        Opacity = 0,
                        ShowInTaskbar = false
                    };
                    parent.Show();
                    return video.ShowDialog(parent) == DialogResult.OK ? video.FileName : "";
                }

            case "/guide":
                return Renderer.Guide;
            case "/preview":
                var sample = Renderer.Render(Get("reply"), Get("user"), Get("args"), db.channel);
                if (d.GetProperty("rank").GetInt32() < Renderer.Rank(Get("role")))
                    return new Output(sample.text, "This viewer lacks permission.");
                return sample;
            case "/batch":
                var batch = d.GetProperty("rules").Deserialize<Rule[]>()!;
                if (batch.Any(x => !scanned.Contains(x.file) || !File.Exists(x.file)))
                    throw new Exception("A file is unavailable. Rescan the folder.");
                db.Batch(batch, Persist);
                break;
            case "/state":
                return new
                {
                    db,
                    status,
                    activity,
                    code,
                    ownerCode,
                    ownerState = EffectiveOwnerState,
                    rewardStatus,
                    obsStatus,
                    lanUrl,
                    lanKey,
                    lanStatus,
                    broadcastName,
                    category,
                    live,
                    events,
                    warning,
                    queued = waiting.Count,
                    active = playing.Count,
                    saved = File.Exists(auth)
                };
            case "/link":
                if (db.client == "" || accessChat == "")
                    throw new Exception("Connect chat first");
                Link(true);
                break;
            case "/unlink":
                if (chatOwner != "")
                    throw new Exception("Broadcaster access comes from the chat login. Disconnect chat to remove it.");
                Unlink();
                break;
            case "/resume":
                if (File.Exists(auth))
                    Start(false);
                break;
            case "/settings":
                Settings(d.Deserialize<Options>()!);
                break;
            case "/devices":
                return Devices();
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
            case "/tone":
                var wav = Path.Combine(home, "tone.wav");
                if (!File.Exists(wav))
                    using (var f = File.Create(wav))
                        typeof(Program).Assembly.GetManifestResourceStream("Ripple.Chime.wav")!.CopyTo(f);
                Submit(new(new("test", wav), false, Get("device")));
                break;
            case "/browse":
                using (var file = new OpenFileDialog
                {
                    Filter = "Audio|*.mp3;*.wav",
                    InitialDirectory = db.folder
                }

                )
                {
                    using var parent = new Form
                    {
                        TopMost = true,
                        Opacity = 0,
                        ShowInTaskbar = false
                    };
                    parent.Show();
                    if (file.ShowDialog(parent) != DialogResult.OK)
                        return "";
                    scanned.Add(file.FileName);
                    return file.FileName;
                }

            case "/intro":
            case "/tryIntro":
                var i = d.GetProperty("entry").Deserialize<Intro>()!;
                if (!System.Text.RegularExpressions.Regex.IsMatch(i.login, "^[a-z0-9_]{1,25}$") || i.volume is < 0 or > 100 || i.file == "" && string.IsNullOrWhiteSpace(i.message))
                    throw new Exception("Enter a login and a greeting or sound");
                if (i.file != "" && !db.intros.Any(x => x.file == i.file && x.random == i.random) && !(i.random ? FolderAllowed(i.file) : Known(i.file)))
                    throw new Exception("Select the sound again");
                foreach (var line in i.message.Split('\n'))
                    if (!string.IsNullOrWhiteSpace(line))
                        Greeting(i with { message = line });
                if (path == "/tryIntro")
                {
                    IntroSound(i);
                    return Greeting(i);
                }

                if (db.intros.Any(x => x.login == i.login && x.login != Get("old")))
                    throw new Exception("Viewer already added");
                db.intros.RemoveAll(x => x.login == Get("old"));
                db.intros.Add(i);
                Persist();
                break;
            case "/dropIntro":
                db.intros.RemoveAll(x => x.login == Get("login"));
                Persist();
                break;
            case "/folder":
            case "/pick":
                using (var dlg = new FolderBrowserDialog
                {
                    InitialDirectory = db.folder,
                    ShowNewFolderButton = false
                }

                )
                {
                    using var owner = new Form
                    {
                        TopMost = true,
                        Opacity = 0,
                        ShowInTaskbar = false
                    };
                    owner.Show();
                    if (dlg.ShowDialog(owner) == DialogResult.OK)
                    {
                        if (path == "/folder")
                        {
                            folders.Add(dlg.SelectedPath);
                            return dlg.SelectedPath;
                        }

                        db.folder = dlg.SelectedPath;
                        scanned.Clear();
                        Persist();
                    }
                }

                if (path == "/folder")
                    return "";
                break;
            case "/manage":
                db.Manage(d.GetProperty("original").Deserialize<Rule[]>()!, d.GetProperty("updated").Deserialize<Rule[]>()!, () =>
                {
                    File.Copy(config, config + ".before-bulk", true);
                    Persist();
                });
                break;
            case "/shuffle":
                var sampleRule = d.GetProperty("rule").Deserialize<Rule>()!;
                if (!sampleRule.random || !FolderAllowed(sampleRule.file))
                    throw new Exception("Choose a folder first.");
                if (db.mute)
                    throw new Exception("Unmute first.");
                activity = "Choosing sound…";
                Trigger(sampleRule);
                break;
            case "/scan":
                scanned = Directory.EnumerateFiles(db.folder).Where(f => Path.GetExtension(f).ToLowerInvariant()is ".mp3" or ".wav").ToHashSet();
                return scanned.Order().ToArray();
            case "/test":
                if (Known(Get("file")))
                    Play(Get("file"), d.GetProperty("volume").GetInt32());
                break;
            case "/stop":
                StopAll();
                StopVideo();
                activity = "Stopped";
                break;
            case "/mute":
                db.mute = !db.mute;
                if (db.mute)
                {
                    StopAll();
                    StopVideo();
                }

                Persist();
                break;
            case "/save":
                var r = d.GetProperty("rule").Deserialize<Rule>()!;
                if (r.random ? !FolderAllowed(r.file) : r.file != "" && !Known(r.file))
                    throw new Exception("Scan folder again.");
                db.Save(Get("old"), r);
                Persist();
                break;
            case "/remove":
                db.items.RemoveAll(x => x.cmd == Get("cmd"));
                Persist();
                break;
            case "/simulate":
                var words = Get("msg").Trim().Split(' ', 2);
                var command = words[0].ToLowerInvariant();
                if (command is "!sounds" or "!sfx" or "!commands")
                    return string.Join("\n", CommandLists.Build(db.items, command, words.Length > 1 ? words[1] : "", 0, db.settings.listCap));
                if (Get("msg").Trim().Split(' ')[0].ToLowerInvariant()is "!title" or "!game")
                    return "Stream controls are available in Twitch chat. Local tests cannot change Twitch.";
                return db.Run(Get("msg"), "tester", 0, Trigger, out _);
            case "/connect":
                var chosen = AuthSetup.Channel(Get("channel"));
                if (db.channel != chosen)
                    Disconnect();
                db.channel = chosen;
                db.client = AuthSetup.ClientId;
                Persist();
                Start(true);
                break;
            case "/disconnect":
                Disconnect();
                break;
            default:
                throw new InvalidOperationException("Unknown dashboard action.");
        }

        return true;
    }
}
