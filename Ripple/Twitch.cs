using System.IO;
using System.Net.Http;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

partial class Program
{
    static CancellationTokenSource session = new();
    static Task chatTask = Task.CompletedTask;
    static HttpClient http = new()
    {
        BaseAddress = new Uri("https://id.twitch.tv/oauth2/"),
        Timeout = TimeSpan.FromSeconds(20)
    };
    static string chatUser = "", chatLogin = "", chatOwner = "";
    static string owner => chatOwner != "" ? chatOwner : separateOwner;

    static string separateOwner = "";
    static string EffectiveOwnerState => chatOwner != "" ? "Linked through chat as " + chatLogin : ownerState;

    static void Disconnect()
    {
        session.Cancel();
        manager.Cancel();
        File.Delete(ownerFile);
        File.Delete(auth);
        separateOwner = chatOwner = accessChat = broadcast = live = broadcastName = category = chatUser = chatLogin = "";
        ownerState = "Not linked";
        ownerCode = code = "";
        events = "Waiting for Twitch";
        status = "Offline";
        RestartRewards();
    }

    static void Start(bool fresh)
    {
        ReplaceSession(ref session, chatTask);
        chatOwner = accessChat = chatUser = chatLogin = "";
        if (db.channel != "" && File.Exists(ownerFile))
            Link(false);
        RestartRewards();
        chatTask = Connect(fresh, session.Token);
    }

    static async Task Connect(bool fresh, CancellationToken ct, bool admin = false)
    {
        string file = admin ? ownerFile : auth;
        string scopes = admin ? "channel:manage:broadcast channel:read:redemptions" : "user:read:chat user:write:chat channel:manage:broadcast channel:read:redemptions";
        async Task<JsonElement> Post(string path, Dictionary<string, string> form)
        {
            form["client_id"] = AuthSetup.ClientId;
            using var body = new FormUrlEncodedContent(form);
            using var result = await http.PostAsync(path, body, ct);
            if ((int)result.StatusCode == 429 || (int)result.StatusCode >= 500)
                throw new HttpRequestException("Twitch authorization service temporarily unavailable.", null, result.StatusCode);
            var data = JsonSerializer.Deserialize<JsonElement>(await result.Content.ReadAsStringAsync(ct));
            ct.ThrowIfCancellationRequested();
            return data;
        }

        void Store(JsonElement token)
        {
            if (!token.TryGetProperty("access_token", out _))
                throw new Exception("Authorization failed; request a new code.");
            File.WriteAllBytes(file + ".tmp", ProtectedData.Protect(JsonSerializer.SerializeToUtf8Bytes(token), null, DataProtectionScope.CurrentUser));
            File.Move(file + ".tmp", file, true);
        }

        void Set(string s)
        {
            if (admin)
                ownerState = s;
            else
                status = s;
        }

        void Code(string s)
        {
            if (admin)
                ownerCode = s;
            else
                code = s;
        }

        try
        {
            Set("Connecting");
            if (fresh)
            {
                var dev = await Post("device", new() { { "scopes", scopes } });
                Code(Str(dev, "user_code"));
                Set("Awaiting approval");
                // Launch Twitch only after an explicit Connect or Link action. The manual link remains available.
                try
                {
                    var activation = AuthSetup.ActivationUrl(dev.TryGetProperty("verification_uri", out var target) ? target.GetString() ?? "" : "");
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(activation) { UseShellExecute = true });
                }
                catch
                {
                }

                var end = DateTime.UtcNow.AddSeconds(dev.GetProperty("expires_in").GetInt32());
                int interval = Math.Max(5, dev.GetProperty("interval").GetInt32());
                while (true)
                {
                    await Task.Delay(TimeSpan.FromSeconds(interval), ct);
                    if (DateTime.UtcNow > end)
                        throw new Exception("Code expired");
                    var token = await Post("token", new() { { "device_code", Str(dev, "device_code") }, { "scopes", scopes }, { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" } });
                    if (token.TryGetProperty("message", out var m))
                    {
                        if (m.GetString() == "authorization_pending")
                            continue;
                        if (m.GetString() == "slow_down")
                        {
                            interval += 5;
                            continue;
                        }
                    }

                    Store(token);
                    Code("");
                    break;
                }
            }

            int failures = 0;
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    var token = JsonSerializer.Deserialize<JsonElement>(ProtectedData.Unprotect(File.ReadAllBytes(file), null, DataProtectionScope.CurrentUser));
                    string access = Str(token, "access_token");
                    async Task<JsonElement> Validate()
                    {
                        using var req = new HttpRequestMessage(HttpMethod.Get, "validate");
                        req.Headers.Authorization = new("OAuth", access);
                        using var res = await http.SendAsync(req, ct);
                        if ((int)res.StatusCode == 401)
                            return default;
                        res.EnsureSuccessStatusCode();
                        return JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsStringAsync(ct));
                    }

                    var v = await Validate();
                    if (v.ValueKind != JsonValueKind.Undefined && Str(v, "client_id") != AuthSetup.ClientId)
                        throw new Exception("Reconnect Twitch using the new Ripple application.");
                    if (v.ValueKind == JsonValueKind.Undefined || v.GetProperty("expires_in").GetInt32() < 120)
                    {
                        Store(await Post("token", new() { { "grant_type", "refresh_token" }, { "refresh_token", Str(token, "refresh_token") } }));
                        continue;
                    }

                    var nick = Str(v, "login");
                    var uid = Str(v, "user_id");
                    if (Str(v, "client_id") != AuthSetup.ClientId)
                        throw new Exception("Client ID changed. Reauthorize.");
                    var granted = v.GetProperty("scopes").EnumerateArray().Select(x => x.GetString()).ToHashSet();
                    if ((admin ? new[]
                    {
                        "channel:manage:broadcast",
                        "channel:read:redemptions"
                    }

                    : new[]
                    {
                        "user:read:chat",
                        "user:write:chat"
                    }

                    ).Any(s => !granted.Contains(s)))
                    {
                        Set("New permissions required · get sign-in code");
                        return;
                    }

                    ct.ThrowIfCancellationRequested();
                    int lifetime = Math.Min(3000, v.GetProperty("expires_in").GetInt32() - 100);
                    if (admin)
                    {
                        if (nick != db.channel)
                        {
                            Set("Wrong account. Sign in as " + db.channel);
                            return;
                        }

                        separateOwner = access;
                        Set("Linked as " + nick);
                        RestartRewards();
                        failures = 0;
                        await Task.Delay(TimeSpan.FromSeconds(lifetime), ct);
                        continue;
                    }

                    using var connection = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    connection.CancelAfter(TimeSpan.FromSeconds(lifetime));
                    if (db.channel == "")
                    {
                        db.channel = AuthSetup.Channel(nick);
                        Persist();
                    }

                    accessChat = access;
                    chatUser = uid;
                    chatLogin = nick;
                    chatOwner = nick == db.channel && granted.Contains("channel:manage:broadcast") && granted.Contains("channel:read:redemptions") ? access : "";
                    broadcast = Str((await ApiCall("users?login=" + db.channel, ct: connection.Token))[0], "id");
                    await Info();
                    await CheckLive(connection.Token);
                    RestartRewards();
                    await ChatSocket(connection.Token, () => failures = 0);
                }
                catch (Exception e)when (RetryPolicy.IsTransient(e))
                {
                    if (ct.IsCancellationRequested)
                        return;
                    failures = Math.Min(failures + 1, 6);
                    activity = "Twitch connection interrupted; reconnecting in " + RetryPolicy.Backoff(failures).TotalSeconds + "s";
                    if (admin)
                    {
                        separateOwner = "";
                        Set("Reconnecting");
                        RestartRewards();
                    }
                }

                if (!admin)
                {
                    accessChat = chatOwner = live = "";
                    events = "Reconnecting";
                    status = "Reconnecting";
                    RestartRewards();
                }

                await Task.Delay(RetryPolicy.Backoff(failures), ct);
            }
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested && !shuttingDown)
            {
                if (admin)
                    separateOwner = "";
                else
                    accessChat = chatOwner = "";
                Code("");
                Set("Connection failed · " + e.Message);
                RestartRewards();
            }
        }
    }

    static readonly Queue<string> eventIds = new();
    static readonly HashSet<string> eventSet = new();
    static bool Seen(string id)
    {
        if (!eventSet.Add(id))
            return true;
        eventIds.Enqueue(id);
        if (eventIds.Count > 512)
            eventSet.Remove(eventIds.Dequeue());
        return false;
    }

    static readonly SemaphoreSlim sendLock = new(1);
    static int pendingSends;
    static long nextSend, nextList;
    static HashSet<string> pendingIntros = new();
    static async Task IntroRespond(Intro i, CancellationToken ct)
    {
        try
        {
            await Respond(Welcome(i, ct), ct);
        }
        finally
        {
            pendingIntros.Remove(i.login);
        }
    }

    static readonly Queue<(string text, long until)> recent = new();
    static async Task SendChat(string[] messages, CancellationToken ct)
    {
        if (messages.Length == 0 || pendingSends >= 4)
            return;
        pendingSends++;
        try
        {
            await sendLock.WaitAsync(ct);
            try
            {
                foreach (var text in messages)
                {
                    if (string.IsNullOrWhiteSpace(text) || text.Any(char.IsControl) || Encoding.UTF8.GetByteCount(text) > 450)
                        continue;
                    await Task.Delay((int)Math.Max(0, nextSend - Environment.TickCount64), ct);
                    nextSend = Environment.TickCount64 + 1600;
                    recent.Enqueue((text, Environment.TickCount64 + 30000));
                    while (recent.Count > 20)
                        recent.Dequeue();
                    var data = await ApiCall("chat/messages", new { broadcaster_id = broadcast, sender_id = chatUser, message = text }, ct: ct);
                    if (!data[0].GetProperty("is_sent").GetBoolean())
                        activity = "Twitch declined chat message";
                }
            }
            finally
            {
                sendLock.Release();
            }
        }
        catch (Exception)
        {
            if (!ct.IsCancellationRequested)
                activity = "Chat reply failed · check Twitch permissions";
        }
        finally
        {
            pendingSends--;
        }
    }

    static async Task Respond(Task<string> pending, CancellationToken ct)
    {
        try
        {
            var result = await pending;
            if (result != "")
                await SendChat([result], ct);
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
            {
                activity = e.Message;
                await SendChat(["Ripple could not complete the request. Check the dashboard."], ct);
            }
        }
    }

    static async Task ChatSocket(CancellationToken ct, Action connected)
    {
        await EventSocket(accessChat, new[] { ("channel.chat.message", new Dictionary<string, string> { { "broadcaster_user_id", broadcast }, { "user_id", chatUser } }), ("stream.online", new Dictionary<string, string> { { "broadcaster_user_id", broadcast } }), ("stream.offline", new Dictionary<string, string> { { "broadcaster_user_id", broadcast } }) }, async (type, e) =>
        {
            if (type == "stream.online")
            {
                live = Str(e, "id");
                return;
            }

            if (type == "stream.offline")
            {
                live = "";
                return;
            }

            if (type != "channel.chat.message")
                return;
            string user = Str(e, "chatter_user_login"), msg = Str(e.GetProperty("message"), "text").Trim();
            if (user == chatLogin && recent.Any(x => x.text == msg && x.until > Environment.TickCount64))
                return;
            if (e.TryGetProperty("source_broadcaster_user_id", out var source) && source.ValueKind == JsonValueKind.String && source.GetString() != broadcast)
                return;
            var badges = e.GetProperty("badges").EnumerateArray().Select(x => Str(x, "set_id")).ToHashSet();
            int rank = user == db.channel ? 3 : badges.Contains("moderator") ? 2 : badges.Contains("subscriber") || badges.Contains("founder") ? 1 : 0;
            bool command = msg.StartsWith('!');
            var intro = db.intros.Find(i => i.enabled && i.login == user);
            if (intro != null && user != chatLogin && (!command || !db.settings.skipCommands) && live != "" && (history.stream != live || !history.seen.Contains(user)) && pendingIntros.Count < 64 && pendingIntros.Add(user))
                _ = IntroRespond(intro, ct);
            if (!command)
                return;
            var split = msg.Split(' ', 2);
            string verb = split[0].ToLowerInvariant(), args = split.Length > 1 ? split[1].Trim() : "";
            if (verb is "!title" or "!game")
            {
                _ = Respond(ChatControl(verb, args, rank), ct);
                return;
            }

            if (verb is "!sounds" or "!sfx" or "!commands")
            {
                if (Environment.TickCount64 >= nextList)
                {
                    nextList = Environment.TickCount64 + db.settings.listCooldown * 1000L;
                    _ = SendChat(CommandLists.Build(db.items, verb, args, rank, db.settings.listCap), ct);
                }

                return;
            }

            var note = db.Run(msg, user, rank, Trigger, out var reply);
            if (note != "No active command")
                activity = user + " · " + note;
            if (reply != "")
                _ = SendChat([reply], ct);
            await Task.CompletedTask;
        }, () =>
        {
            status = "Connected as " + chatLogin;
            events = "EventSub connected";
            connected();
        }, ct);
    }

    static async Task EventSocket(string token, (string type, Dictionary<string, string> condition)[] subscriptions, Func<string, JsonElement, Task> onEvent, Action ready, CancellationToken ct)
    {
        var uri = new Uri("wss://eventsub.wss.twitch.tv/ws");
        ClientWebSocket previous = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var ws = new ClientWebSocket();
                try
                {
                    await ws.ConnectAsync(uri, ct);
                    int seconds = 15;
                    while (true)
                    {
                        var json = await ReadSocket(ws, seconds + 10, ct);
                        var payload = json.GetProperty("payload");
                        var meta = json.GetProperty("metadata");
                        switch (Str(meta, "message_type"))
                        {
                            case "session_welcome":
                                var s = payload.GetProperty("session");
                                seconds = s.TryGetProperty("keepalive_timeout_seconds", out var ka) && ka.ValueKind == JsonValueKind.Number ? ka.GetInt32() : 30;
                                if (previous == null)
                                {
                                    foreach (var sub in subscriptions)
                                        await ApiCall("eventsub/subscriptions", new { type = sub.type, version = "1", condition = sub.condition, transport = new { method = "websocket", session_id = Str(s, "id") } }, token, ct);
                                }
                                else
                                {
                                    previous.Dispose();
                                    previous = null;
                                }

                                ready();
                                break;
                            case "notification":
                                if (!Seen(Str(meta, "message_id")))
                                    try
                                    {
                                        await onEvent(Str(payload.GetProperty("subscription"), "type"), payload.GetProperty("event"));
                                    }
                                    catch (Exception e)
                                    {
                                        activity = "Event · " + e.Message;
                                    }

                                break;
                            case "session_reconnect":
                                uri = new Uri(Str(payload.GetProperty("session"), "reconnect_url"));
                                if (uri.Scheme != "wss" || uri.Host != "eventsub.wss.twitch.tv")
                                    throw new IOException("Invalid Twitch reconnect address");
                                // Reopen immediately; Twitch retains subscriptions during the handoff.
                                previous = ws;
                                goto Reconnect;
                            case "revocation":
                                throw new IOException("Twitch revoked a subscription");
                        }
                    }

                    Reconnect:
                        ;
                }
                finally
                {
                    if (!ReferenceEquals(previous, ws))
                        ws.Dispose();
                }
            }
        }
        finally
        {
            previous?.Dispose();
        }
    }

    static async Task<JsonElement> ReadSocket(ClientWebSocket ws, int seconds, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(seconds));
        using var data = new MemoryStream();
        var buf = new byte[8192];
        while (true)
        {
            var part = await ws.ReceiveAsync(new ArraySegment<byte>(buf), timeout.Token);
            if (part.MessageType != WebSocketMessageType.Text)
                throw new IOException("Socket closed");
            data.Write(buf, 0, part.Count);
            if (data.Length > 262144)
                throw new IOException("Oversized message");
            if (part.EndOfMessage)
                return JsonSerializer.Deserialize<JsonElement>(data.ToArray());
        }
    }
}
