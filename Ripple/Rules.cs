using System.IO;
using System.Text.RegularExpressions;

record Rule(string cmd, string file = "", string reply = "", int volume = 50, int delay = 10, int personal = 20, string role = "Everyone", bool enabled = true, bool random = false, bool recursive = false, bool avoid = true, string aliases = "")
{
    public string[] Names() => aliases.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Prepend(cmd).ToArray();
}

class SoundPicker
{
    readonly Dictionary<string, string> previous = new(StringComparer.OrdinalIgnoreCase);
    public string Pick(Rule rule)
    {
        if (!rule.random)
            return rule.file;
        var choices = Directory.EnumerateFiles(rule.file, "*", new EnumerationOptions { RecurseSubdirectories = rule.recursive, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System }).Where(f => Path.GetExtension(f).ToLowerInvariant()is ".wav" or ".mp3").ToList();
        if (choices.Count == 0)
            throw new IOException("No readable MP3 or WAV files found in this folder.");
        lock (previous)
        {
            if (rule.avoid && choices.Count > 1 && previous.TryGetValue(rule.file, out var last))
                choices.Remove(last);
            return previous[rule.file] = choices[Random.Shared.Next(choices.Count)];
        }
    }
}

class Rules
{
    public List<Reward> rewards { get; set; } = new();
    public int obsPort { get; set; } = 4455;
    public string obsSource { get; set; } = "";
    public Options settings { get; set; } = new();
    public List<Intro> intros { get; set; } = new();
    public List<Rule> items { get; set; } = new();
    public string folder { get; set; } = "";
    public string channel { get; set; } = "";
    public string client { get; set; } = "";
    public bool mute { get; set; }

    readonly Dictionary<string, long> until = new();
    public void Save(string old, Rule r)
    {
        if (!Regex.IsMatch(r.cmd, @"^![a-z0-9_-]{1,32}$") || r.delay < 0 || r.personal < 0 || r.volume is < 0 or > 100 || r.delay > 86400 || r.personal > 86400)
            throw new Exception("Check command and slider values.");
        var names = r.Names();
        if (r.random && string.IsNullOrEmpty(r.file))
            throw new Exception("Choose a folder.");
        if (names.Any(n => !Regex.IsMatch(n, @"^![a-z0-9_-]{1,32}$")) || names.Distinct().Count() != names.Length)
            throw new Exception("Use distinct commands and aliases starting with !.");
        var conflict = items.Where(a => a.cmd != old).SelectMany(a => a.Names()).Intersect(names).FirstOrDefault();
        if (conflict != null)
            throw new Exception(conflict + " already assigned.");
        if (r.file == "" && (string.IsNullOrWhiteSpace(r.reply) || r.reply.Length > 180 || r.reply.Contains('\n') || r.reply.Contains('\r') || r.reply.TrimStart().StartsWith("/") || r.reply.TrimStart().StartsWith(".")))
            throw new Exception("Enter a plain chat response up to 180 characters.");
        items.RemoveAll(x => x.cmd == old);
        items.Add(r);
    }

    public void Batch(Rule[] rules, Action persist)
    {
        var before = items;
        items = new(before);
        try
        {
            foreach (var r in rules)
                Save("", r);
            persist();
        }
        catch
        {
            items = before;
            throw;
        }
    }

    public void Manage(Rule[] original, Rule[] updated, Action persist)
    {
        var before = items;
        if (!before.Where(x => x.file != "").SequenceEqual(original))
            throw new Exception("Assignments changed. Reopen Bulk edit.");
        var files = original.GroupBy(x => (x.file, x.random)).ToDictionary(g => g.Key, g => g.Count());
        foreach (var r in updated)
            if (!files.ContainsKey((r.file, r.random)) || --files[(r.file, r.random)] < 0)
                throw new Exception("Unexpected sound change.");
        items = before.Where(x => x.file == "").ToList();
        try
        {
            Batch(updated, persist);
        }
        catch
        {
            items = before;
            throw;
        }
    }

    public string Run(string msg, string user, int rank, Action<Rule> play, out string reply)
    {
        reply = "";
        var trigger = msg.Trim().Split(' ')[0].ToLowerInvariant();
        var r = items.Find(x => x.enabled && (x.cmd == trigger || x.aliases.Length > 0 && x.Names().Contains(trigger)));
        if (r == null)
            return "No active command";
        if (rank < Renderer.Rank(r.role))
            return "Permission denied";
        if (r.file != "" && mute)
            return "Muted";
        var now = Environment.TickCount64;
        var key = r.cmd + " " + user;
        var wait = Math.Max(until.GetValueOrDefault(key), until.GetValueOrDefault(r.cmd)) - now;
        if (wait > 0)
            return $"Cooldown · {(wait + 999) / 1000}s left";
        if (r.file != "")
            play(r);
        else
        {
            var result = Renderer.Render(r.reply, user, msg.Trim()[trigger.Length..].Trim(), channel);
            if (result.warning != "")
                return result.warning;
            reply = result.text;
        }

        if (until.Count > 500)
            foreach (var k in until.Where(p => p.Value <= now).Select(p => p.Key).ToArray())
                until.Remove(k);
        until[key] = now + r.personal * 1000;
        until[r.cmd] = now + r.delay * 1000;
        return reply == "" ? "Playing " + r.cmd : reply;
    }
}
