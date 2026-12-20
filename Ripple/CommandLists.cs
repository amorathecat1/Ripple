using System.Text;

static class CommandLists
{
    public static string[] Build(IEnumerable<Rule> rules, string verb, string args, int rank, int cap)
    {
        bool sounds = verb != "!commands";
        var all = rules.Where(r => r.enabled && rank >= Renderer.Rank(r.role) && (!sounds || r.file != "")).SelectMany(r => r.Names()).Concat(sounds ? Array.Empty<string>() : new[] { "!title", "!game", "!sounds", "!sfx", "!commands" }).Distinct().Order().ToArray();
        var words = args.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        int page = 1;
        if (words.Length > 0 && int.TryParse(words[^1], out var n))
        {
            page = Math.Max(1, n);
            words = words[..^1];
        }

        var filter = string.Join(" ", words);
        if (filter.Length > 32)
            return["Search term too long."];
        var chosen = all.Where(x => x.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (chosen.Length == 0)
            return["No matching " + (sounds ? "sounds." : "commands.")];
        List<string> chunks = new();
        string chunk = "";
        foreach (var name in chosen)
        {
            if (Encoding.UTF8.GetByteCount(chunk + " " + name) > 370)
            {
                chunks.Add(chunk);
                chunk = "";
            }

            chunk += (chunk == "" ? "" : ", ") + name;
        }

        if (chunk != "")
            chunks.Add(chunk);
        cap = Math.Clamp(cap, 1, 5);
        int pages = (chunks.Count + cap - 1) / cap;
        if (page > pages)
            return[$"Page {page} unavailable. Choose 1–{pages}."];
        return chunks.Skip((page - 1) * cap).Take(cap).Select((s, i) => $"{(sounds ? "Sounds" : "Commands")} {((page - 1) * cap + i + 1)}/{chunks.Count}: {s}" + (i == cap - 1 && page < pages ? $" | {verb} {filter} {page + 1}" : "")).ToArray();
    }
}
