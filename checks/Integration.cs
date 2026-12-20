using System.Text.Json;
using System.Net;
using System.Net.Http.Json;

partial class Program
{
    static string home = Directory.CreateTempSubdirectory().FullName;
    static Rules db = new();
    static CancellationTokenSource session = new();
    static Task Connect(bool b, CancellationToken c, bool a) => Task.CompletedTask;
    static string separateOwner = "";
    static string owner => separateOwner;

    static void RestartRewards()
    {
    }

    static void ReplaceSession(ref CancellationTokenSource source, Task operation)
    {
        source.Cancel();
        source.Dispose();
        source = new();
    }

    record Job(Rule r, bool intro);
    static void Submit(Job job)
    {
    }

    static Fake fake = new();
    static HttpClient http = new(fake);
    class Fake : HttpMessageHandler
    {
        public string title = "First", game = "Minecraft", stream = "11";
        public int sent;
        public bool fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage m, CancellationToken c)
        {
            if (m.Method == HttpMethod.Patch)
            {
                if (fail)
                    return new(HttpStatusCode.Forbidden);
                var fields = await m.Content!.ReadFromJsonAsync<Dictionary<string, string>>();
                if (fields!.ContainsKey("title"))
                    title = fields["title"];
                if (fields.ContainsKey("game_id"))
                    game = "Just Chatting";
                sent++;
                return new(HttpStatusCode.NoContent);
            }

            object[] data = m.RequestUri!.AbsolutePath switch
            {
                "/helix/channels" => [new
                {
                    title,
                    game_name = game
                }

                ],
                "/helix/search/categories" => [new
                {
                    id = "123",
                    name = "Just Chatting"
                }, new
                {
                    id = "14",
                    name = "Just Dance"
                }

                ],
                "/helix/streams" => stream == "" ? [] : [new
                {
                    id = stream
                }

                ],
                _ => throw new Exception()};
            return new(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { data })
            };
        }
    }

    public static async Task ValidateV4()
    {
        accessChat = separateOwner = "mock";
        broadcast = "12";
        await ChatControl("!title", "no", 2);
        await ChatControl("!game", "Just Chatting", 0);
        if (fake.sent != 0)
            throw new Exception();
        await ChatControl("!title", "hello", 3);
        if (broadcastName != "hello" || category != "Minecraft")
            throw new Exception();
        db.settings = new(mods: true, spacing: 0);
        await ChatControl("!game", "Just Chatting", 2);
        if (category != "Just Chatting" || broadcastName != "hello")
            throw new Exception();
        try
        {
            await Change("no", "Just");
            throw new Exception();
        }
        catch (Exception e)when (e.Message.Contains("exact"))
        {
        }

        if (fake.sent != 2)
            throw new Exception();
        await Change("dashboard", "Just Chatting");
        fake.fail = true;
        try
        {
            await Change("fail", "");
            throw new Exception();
        }
        catch (Exception e)when (e.Message.Contains("403"))
        {
        }

        if (fake.title != "dashboard")
            throw new Exception();
        Intro viewer = new("ginger", "Hi {user}", "", false, false, 30, true);
        db.intros.Add(viewer);
        if (await Welcome(viewer, session.Token) != "Hi ginger")
            throw new Exception();
        history = JsonSerializer.Deserialize<History>(File.ReadAllText(logPath))!;
        if (await Welcome(viewer, session.Token) != "")
            throw new Exception();
        fake.stream = "";
        if (await Welcome(viewer, session.Token) != "")
            throw new Exception();
        fake.stream = "22";
        if (await Welcome(viewer, session.Token) != "Hi ginger")
            throw new Exception();
        if (Policy.ActionFor(new(), 1, 0, false) != "interrupt" || Policy.ActionFor(new(mode: "Ignore"), 1, 0, false) != "reject" || Policy.ActionFor(new(mode: "Queue"), 1, 2, false) != "wait" || Policy.ActionFor(new(mode: "Queue"), 1, 10, false) != "reject" || Policy.ActionFor(new(mode: "Overlap"), 2, 0, false) != "start" || Policy.ActionFor(new(mode: "Overlap"), 3, 0, false) != "reject")
            throw new Exception();
        Unlink();
        if (owner != "" || ownerState != "Not linked" || ownerCode != "")
            throw new Exception("Unlink state");
        Directory.Delete(home, true);
        Console.WriteLine("Channel, permissions, failures, intro persistence and queue policies passed");
    }
}
