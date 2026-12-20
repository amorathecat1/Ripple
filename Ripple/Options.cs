record Options(bool startup = false, bool dashboard = true, bool auto = true, bool mods = false, string sfx = "", string intro = "same", bool fallback = false, string mode = "Interrupt", int limit = 10, int gap = 0, bool duplicates = false, int parallel = 3, bool skipCommands = true, int spacing = 3, int listCooldown = 20, int listCap = 3);
record Intro(string login, string message, string file, bool random, bool recursive, int volume, bool enabled);
class History
{
    public string stream { get; set; } = "";
    public HashSet<string> seen { get; set; } = new();

    public bool Take(string id, string user)
    {
        if (id == "")
            return false;
        if (id != stream)
        {
            stream = id;
            seen.Clear();
        }

        return seen.Add(user);
    }
}

static class Policy
{
    public static bool CanEdit(bool mods, int rank) => rank >= (mods ? 2 : 3);
    public static string ActionFor(Options o, int running, int waiting, bool duplicate)
    {
        if (o.mode == "Interrupt")
            return "interrupt";
        if (duplicate && o.duplicates)
            return "reject";
        if (o.mode == "Queue" && (running + waiting) > 0)
            return waiting < o.limit ? "wait" : "reject";
        return running >= (o.mode == "Overlap" ? o.parallel : 1) ? "reject" : "start";
    }
}
