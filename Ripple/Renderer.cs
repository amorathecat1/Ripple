using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

record Example(string token, string meaning);
record Output(string text, string warning);
static class Renderer
{
    public static readonly Example[] Guide = [new("{user}", "Login of the viewer who sent the command"), new("{target}", "First word after the command, with an optional @ removed. Requires a username."), new("{channel}", "Channel login from Twitch setup"), new("{time}", "Windows local time, 12-hour clock"), new("{time:HH:mm:ss}", "24-hour clock with seconds"), new("{time:h:mm:ss tt}", "12-hour clock with seconds and AM or PM"), new("{date}", "Local date, MM/dd/yyyy"), new("{date:yyyy-MM-dd}", "Year, month and day"), new("{date:dddd, MMMM d}", "Day of week, month name and day"), new("{args}", "All text after the command. Requires input and repeats viewer text publicly."), new("{1}", "First word after the command, including any @. Use {1} through {9}."), new("{random:1-100}", "Random whole number including both ends. Range must be within 0 to 999999.")];
    public static int Rank(string role) => role switch
    {
        "Everyone" => 0,
        "Subscribers" => 1,
        "Mods" => 2,
        _ => 3
    };
    public static Output Render(string template, string user, string args, string channel)
    {
        var now = DateTime.Now;
        var words = args.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var errors = new HashSet<string>();
        string Flag(string token, string why)
        {
            errors.Add(why);
            return token;
        }

        var text = Regex.Replace(template, @"\{([^{}]*)\}", m =>
        {
            var key = m.Groups[1].Value;
            switch (key)
            {
                case "user":
                    return user;
                case "channel":
                    return channel.Length == 0 ? Flag(m.Value, "Set a channel in Twitch setup.") : channel;
                case "args":
                    return args.Trim().Length == 0 ? Flag(m.Value, "Enter arguments after the command.") : args.Trim();
                case "target":
                    var target = (words.FirstOrDefault() ?? "").TrimStart('@');
                    return Regex.IsMatch(target, "^[A-Za-z0-9_]{1,25}$") ? target : Flag(m.Value, "Try a username such as @Ginger.");
                case "time":
                    return now.ToString("h:mm tt", CultureInfo.InvariantCulture);
                case "date":
                    return now.ToString("MM/dd/yyyy", CultureInfo.InvariantCulture);
            }

            if (key.StartsWith("time:") || key.StartsWith("date:"))
            {
                var fmt = key[5..];
                if (fmt.Length is >= 2 and <= 48 && Regex.IsMatch(fmt, @"^[yMdHhmst /:.,-]+$"))
                    return now.ToString(fmt, CultureInfo.InvariantCulture);
            }

            if (Regex.IsMatch(key, "^[1-9]$"))
            {
                var i = key[0] - '1';
                return i < words.Length ? words[i] : Flag(m.Value, "Missing argument " + key + ".");
            }

            var range = Regex.Match(key, @"^random:([0-9]{1,6})-([0-9]{1,6})$");
            if (range.Success)
            {
                int lo = int.Parse(range.Groups[1].Value), hi = int.Parse(range.Groups[2].Value);
                if (lo <= hi)
                    return Random.Shared.Next(lo, hi + 1).ToString();
            }

            return Flag(m.Value, "Unsupported variable or format " + m.Value + ".");
        }).Trim();
        if (string.IsNullOrEmpty(text))
            errors.Add("Enter a response.");
        if (text.StartsWith('/') || text.StartsWith('.') || text.Any(char.IsControl))
            errors.Add("Use plain chat text.");
        if (Encoding.UTF8.GetByteCount(text) > 450)
            errors.Add("Reply exceeds 450 UTF-8 bytes.");
        return new(text, string.Join(" ", errors));
    }
}
