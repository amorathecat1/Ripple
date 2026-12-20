#nullable enable
using System.IO;
using System.Net.Http;
using System.Net.Http.Json;
using System.Net.WebSockets;
using System.Text.Json;
using System.Text.RegularExpressions;

partial class Program
{
    static string accessChat = "", ownerCode = "", ownerState = "Not linked", broadcast = "", broadcastName = "", category = "", live = "", events = "Waiting for Twitch";
    static CancellationTokenSource manager = new();
    static Task managerTask = Task.CompletedTask;
    static string ownerFile => Path.Combine(home, "owner.dat");

    static void Link(bool fresh)
    {
        ReplaceSession(ref manager, managerTask);
        separateOwner = "";
        ownerCode = "";
        ownerState = "Connecting";
        managerTask = Connect(fresh, manager.Token, true);
    }

    static void Unlink()
    {
        manager.Cancel();
        separateOwner = "";
        ownerCode = "";
        ownerState = "Not linked";
        File.Delete(ownerFile);
        RestartRewards();
    }

    static async Task<JsonElement> ApiCall(string path, object? body = null, string? token = null, CancellationToken ct = default)
    {
        if (ct == default)
            ct = session.Token;
        var key = token ?? accessChat;
        if (key == "")
            throw new Exception("Connect Twitch chat first");
        using var req = new HttpRequestMessage(body == null ? HttpMethod.Get : path.StartsWith("channels?") ? HttpMethod.Patch : HttpMethod.Post, "https://api.twitch.tv/helix/" + path);
        req.Headers.Authorization = new("Bearer", key);
        req.Headers.Add("Client-Id", AuthSetup.ClientId);
        if (body != null)
            req.Content = JsonContent.Create(body);
        using var res = await http.SendAsync(req, ct);
        ct.ThrowIfCancellationRequested();
        if (!res.IsSuccessStatusCode)
            throw new HttpRequestException("Twitch returned " + (int)res.StatusCode + ". Check authorization and input.", null, res.StatusCode);
        if ((int)res.StatusCode == 204)
            return default;
        var result = JsonSerializer.Deserialize<JsonElement>(await res.Content.ReadAsStringAsync(ct));
        ct.ThrowIfCancellationRequested();
        return result.GetProperty("data");
    }

    static string Str(JsonElement e, string key) => e.GetProperty(key).GetString()!;
    static async Task Info()
    {
        if (broadcast == "")
            throw new Exception("Waiting for Twitch channel");
        var data = (await ApiCall("channels?broadcaster_id=" + broadcast))[0];
        broadcastName = Str(data, "title");
        category = Str(data, "game_name");
    }

    record Game(string id, string name);
    static async Task<Game[]> Search(string q)
    {
        if (string.IsNullOrWhiteSpace(q))
            return[];
        return (await ApiCall("search/categories?first=20&query=" + Uri.EscapeDataString(q))).EnumerateArray().Select(x => new Game(Str(x, "id"), Str(x, "name"))).ToArray();
    }

    static bool changing;
    static async Task<string> Change(string title, string game)
    {
        if (owner == "" || broadcast == "")
            throw new Exception("Link the broadcaster in Stream controls first.");
        if (changing)
            throw new Exception("Another update is in progress.");
        changing = true;
        try
        {
            Dictionary<string, string> patch = new();
            if (title != "")
            {
                if (title.Length > 140 || string.IsNullOrWhiteSpace(title) || title.Any(char.IsControl))
                    throw new Exception("Use a title of 1–140 characters.");
                patch["title"] = title;
            }

            if (game != "")
            {
                var matches = await Search(game);
                var match = matches.FirstOrDefault(g => g.name.Equals(game, StringComparison.OrdinalIgnoreCase));
                if (match == null)
                    throw new Exception(matches.Length == 0 ? "No matching Twitch category." : "Use an exact category name. Try " + string.Join(" / ", matches.Take(3).Select(g => g.name)));
                patch["game_id"] = match.id;
            }

            if (patch.Count == 0)
                return "No changes";
            if (owner == "")
                throw new Exception("Reconnect broadcaster");
            await ApiCall("channels?broadcaster_id=" + broadcast, patch, owner);
            try
            {
                await Info();
            }
            catch
            {
                return "Saved on Twitch. Refresh to check the result.";
            }

            return "Updated · " + string.Join(" / ", new[] { title == "" ? "" : broadcastName, game == "" ? "" : category }.Where(s => s != ""));
        }
        finally
        {
            changing = false;
        }
    }

    static long nextRead;
    static async Task<string> ChatControl(string command, string value, int rank)
    {
        if (value != "")
        {
            if (!Policy.CanEdit(db.settings.mods, rank))
                return "";
            return await Change(command == "!title" ? value : "", command == "!game" ? value : "");
        }

        if (nextRead > Environment.TickCount64)
            return "";
        nextRead = Environment.TickCount64 + 5000;
        await Info();
        return command == "!title" ? "Title · " + broadcastName : "Category · " + category;
    }

    static async Task CheckLive(CancellationToken ct)
    {
        var data = await ApiCall("streams?user_id=" + broadcast, ct: ct);
        live = data.GetArrayLength() == 0 ? "" : Str(data[0], "id");
    }

    static string logPath => Path.Combine(home, "intros.json");

    static History history = new();
    static string Greeting(Intro i)
    {
        var messages = i.message.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (messages.Length == 0)
            return "";
        var output = Renderer.Render(messages[Random.Shared.Next(messages.Length)], i.login, "", db.channel);
        if (output.warning != "")
            throw new Exception(output.warning);
        return output.text;
    }

    static void IntroSound(Intro i)
    {
        if (i.file != "")
            Submit(new(new("intro-" + i.login, i.file, volume: i.volume, random: i.random, recursive: i.recursive), true));
    }

    static readonly SemaphoreSlim introLock = new(1);
    static async Task<string> Welcome(Intro i, CancellationToken ct)
    {
        await introLock.WaitAsync(ct);
        try
        {
            if (!db.intros.Contains(i))
                return "";
            if (history.stream == live && live != "" && history.seen.Contains(i.login) && events == "EventSub connected")
                return "";
            await CheckLive(ct);
            if (live == "" || !db.intros.Contains(i) || history.stream == live && history.seen.Contains(i.login))
                return "";
            string text = Greeting(i);
            if (!history.Take(live, i.login))
                return "";
            File.WriteAllText(logPath + ".tmp", JsonSerializer.Serialize(history));
            File.Move(logPath + ".tmp", logPath, true);
            IntroSound(i);
            return text;
        }
        finally
        {
            _ = ReleaseLater();
        }

        async Task ReleaseLater()
        {
            try
            {
                await Task.Delay(1000 * db.settings.spacing, ct);
            }
            catch
            {
            }
            finally
            {
                introLock.Release();
            }
        }
    }
}
