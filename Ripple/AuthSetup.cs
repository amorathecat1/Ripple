using System.IO;
using System.Text.RegularExpressions;

static class AuthSetup
{
    // Public OAuth application ID, not a secret. Registered specifically for Ripple.
    public const string ClientId = "4gi784g52gtcgdnhlycezupmlzy6x5";
    public static string Channel(string input)
    {
        var channel = input.Trim().TrimStart('#').ToLowerInvariant();
        if (channel != "" && !Regex.IsMatch(channel, "^[a-z0-9_]{1,25}$"))
            throw new Exception("Enter a valid Twitch channel login or leave it blank for your own channel.");
        return channel;
    }

    public static bool Migrate(Rules db, string settings, string chat, string owner)
    {
        if (db.client == ClientId)
            return false;
        foreach (var path in new[]
        {
            settings,
            chat,
            owner
        }

        )
        {
            if (File.Exists(path) && !File.Exists(path + ".pre051"))
                File.Copy(path, path + ".pre051");
        }

        var hadLogin = File.Exists(chat) || File.Exists(owner);
        // Old tokens are tied to the previous application ID; keep backups, not active credentials.
        File.Delete(chat);
        File.Delete(owner);
        db.client = ClientId;
        return hadLogin;
    }

    public static string ActivationUrl(string supplied)
    {
        if (Uri.TryCreate(supplied, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.Host == "www.twitch.tv" && uri.IsDefaultPort && uri.AbsolutePath == "/activate" && uri.UserInfo == "")
            return uri.AbsoluteUri;
        return "https://www.twitch.tv/activate";
    }
}
