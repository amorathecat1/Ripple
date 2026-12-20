var db = new Rules();
db.Save("", new Rule("!ping", "chime.wav"));
db.Save("", new Rule("!time", "", "{user} {time}"));
db.Save("", new Rule("!mod", "a", role: "Mods"));
int hits = 0;
string Run(string cmd, string user = "a", int role = 0) => db.Run(cmd, user, role, r => hits++, out _);
if (Run("!mod") != "Permission denied" || Run("!mod", "b", 2) != "Playing !mod" || Run("!PING arg") != "Playing !ping" || !Run("!ping", "b").StartsWith("Cooldown") || !Run("!time").StartsWith("a ") || hits != 2)
    throw new Exception();
db.Save("", new Rule("!solo", "a", delay: 0));
Run("!solo");
Run("!solo");
Run("!solo", "b");
if (hits != 4)
    throw new Exception();
db.mute = true;
if (Run("!ping") != "Muted")
    throw new Exception();
Console.WriteLine("Rules passed");
var legacy = System.Text.Json.JsonSerializer.Deserialize<Rules>("""{"channel":"demo","client":"oldclient","folder":"sounds","items":[{"cmd":"!time","file":"","reply":"Local time is {time}","volume":50,"delay":10,"personal":20,"role":"Everyone","enabled":true}]}""")!;
var batch = Enumerable.Range(0, 45).Select(i => new Rule("!s" + i, "test" + i + ".mp3")).ToArray();
legacy.Batch(batch, () =>
{
});
try
{
    legacy.Batch([new("!test", "foo"), batch[2]], () =>
    {
    });
}
catch
{
}

if (legacy.items.Count != 46 || legacy.client != "oldclient" || legacy.items[0].reply != "Local time is {time}")
    throw new Exception();
foreach (var x in Renderer.Guide)
    if (Renderer.Render(x.token, "Alice", "@Bob hello", "demo").warning != "")
        throw new Exception(x.token);
if (Renderer.Render("{unknown}", "a", "", "").warning == "" || Renderer.Render("{target}", "a", "", "").warning == "")
    throw new Exception();
var hug = new Rule("!hug", "", "{user} hugs {target} {2} {channel}");
legacy.Save("", hug);
for (int i = 0; i < 10; i++)
    Renderer.Render(hug.reply, "Alice", "@Bob today", "demo");
if (legacy.Run("!hug @Bob today", "Alice", 0, x =>
{
}, out _) != "Alice hugs Bob today demo")
    throw new Exception();
Console.WriteLine("Import, legacy settings, preview and variables passed");
var dir = Directory.CreateTempSubdirectory();
try
{
    var picker = new SoundPicker();
    var rule = new Rule("!laugh", dir.FullName, random: true, aliases: "!lol, !haha");
    var path = Path.Combine(dir.FullName, "one.MP3");
    var sub = dir.CreateSubdirectory("sub");
    File.WriteAllText(Path.Combine(sub.FullName, "two.wav"), "");
    File.WriteAllText(Path.Combine(dir.FullName, "skip.txt"), "");
    try
    {
        picker.Pick(rule);
        throw new Exception("empty");
    }
    catch (IOException)
    {
    }

    File.WriteAllText(path, "");
    if (picker.Pick(rule) != path || picker.Pick(rule) != path)
        throw new Exception("single");
    if (picker.Pick(rule with { recursive = true }) == path)
        throw new Exception("nested");
    var last = picker.Pick(rule);
    File.WriteAllText(Path.Combine(dir.FullName, "new.wav"), "");
    for (int i = 0; i < 100; i++)
    {
        var next = picker.Pick(rule);
        if (next == last)
            throw new Exception("repeat");
        last = next;
    }

    legacy.Save("", rule);
    if (legacy.Run("!LOL", "a", 0, x => hits++, out _) != "Playing !laugh" || !legacy.Run("!haha", "b", 0, x => hits++, out _).StartsWith("Cooldown"))
        throw new Exception("aliases");
    var old = legacy.items.Where(r => r.file != "").ToArray();
    try
    {
        legacy.Manage(old, [rule with { cmd = "!time" }], () =>
        {
        });
        throw new Exception("accepted duplicate");
    }
    catch (Exception e)when (e.Message.Contains("assigned"))
    {
    }

    legacy.Manage(old, [rule with { volume = 25 }], () =>
    {
    });
    if (!File.Exists(path) || legacy.items.Count != 3 || legacy.items.Last().volume != 25)
        throw new Exception("manage");
    if (legacy.items.First().aliases != "")
        throw new Exception("migration");
    Console.WriteLine("Shuffle, new files, nested, repeat, aliases, rollback and bulk removal passed");
}
finally
{
    dir.Delete(true);
}

await Program.ValidateV4();
var listings = Enumerable.Range(0, 90).Select(i => new Rule("!sound" + i.ToString("D3"), "file.wav")).Append(new Rule("!secret", "secret.wav", role: "Mods")).Append(new Rule("!disabled", "file.wav", enabled: false)).Append(new Rule("!text", reply: "hello")).ToArray();
var messages = CommandLists.Build(listings, "!sounds", "", 0, 2);
if (messages.Length != 2 || messages.Any(x => System.Text.Encoding.UTF8.GetByteCount(x) > 450 || x.Contains("!secret") || x.Contains("!disabled") || x.Contains("!text")))
    throw new Exception("List filters/limits");
if (!CommandLists.Build(listings, "!sounds", "secret", 2, 3)[0].Contains("!secret"))
    throw new Exception("List permission");
if (!CommandLists.Build(listings, "!sounds", "2", 0, 2)[0].Contains("3/"))
    throw new Exception("List pagination");
if (!CommandLists.Build(listings, "!commands", "text", 0, 3)[0].Contains("!text"))
    throw new Exception("List commands");
Console.WriteLine("v0.5 discovery permissions, filtering, chunking and pagination passed");
var authDir = Directory.CreateTempSubdirectory();
try
{
    var settingsFile = Path.Combine(authDir.FullName, "settings.json");
    var chatFile = Path.Combine(authDir.FullName, "login.dat");
    var ownerFile = Path.Combine(authDir.FullName, "owner.dat");
    File.WriteAllText(settingsFile, "old settings");
    File.WriteAllText(chatFile, "old encrypted chat");
    File.WriteAllText(ownerFile, "old encrypted owner");
    var migrated = new Rules
    {
        client = "old-client",
        channel = "example"
    };
    if (!AuthSetup.Migrate(migrated, settingsFile, chatFile, ownerFile) || migrated.client != AuthSetup.ClientId || migrated.channel != "example" || File.Exists(chatFile) || File.Exists(ownerFile) || File.ReadAllText(chatFile + ".pre051") != "old encrypted chat" || File.ReadAllText(settingsFile + ".pre051") != "old settings")
        throw new Exception("Auth migration");
    File.WriteAllText(chatFile, "new encrypted chat");
    if (AuthSetup.Migrate(migrated, settingsFile, chatFile, ownerFile) || !File.Exists(chatFile))
        throw new Exception("Repeated migration");
    if (AuthSetup.Channel(" #MyChannel ") != "mychannel" || AuthSetup.Channel("") != "")
        throw new Exception("Channel normalization");
    if (AuthSetup.ActivationUrl("https://evil.example/activate") != "https://www.twitch.tv/activate" || AuthSetup.ActivationUrl("https://www.twitch.tv/activate?device-code=ABCD") != "https://www.twitch.tv/activate?device-code=ABCD")
        throw new Exception("Activation URL");
    Console.WriteLine("v0.5.1 OAuth identity migration, rollback backups, channel selection and trusted activation URL passed");
}
finally
{
    authDir.Delete(true);
}

await ObsTests.Run();
// Tests run the same retry policy compiled into Ripple.
if (!RetryPolicy.IsTransient(new HttpRequestException("busy", null, System.Net.HttpStatusCode.TooManyRequests)) || !RetryPolicy.IsTransient(new HttpRequestException("server", null, System.Net.HttpStatusCode.ServiceUnavailable)) || !RetryPolicy.IsTransient(new IOException()) || RetryPolicy.IsTransient(new HttpRequestException("forbidden", null, System.Net.HttpStatusCode.Forbidden)) || RetryPolicy.IsTransient(new HttpRequestException("bad input", null, System.Net.HttpStatusCode.BadRequest)) || RetryPolicy.Backoff(1) != TimeSpan.FromSeconds(2) || RetryPolicy.Backoff(100) != TimeSpan.FromSeconds(60))
    throw new Exception("Retry policy");
Console.WriteLine("Transient HTTP retry classification and capped backoff passed");
