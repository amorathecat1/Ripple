using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

partial class Program
{
    static CancellationTokenSource rewardSession = new(), videoSession = new();
    static string rewardStatus = "Disabled", obsStatus = "Not connected";
    static Queue<Reward> videos = new();
    static bool videoPlaying;
    static Task videoTask = Task.CompletedTask, rewardTask = Task.CompletedTask;
    static string obsSecret => Path.Combine(home, "obs.dat");

    static void RestartRewards()
    {
        ReplaceSession(ref rewardSession, rewardTask);
        rewardStatus = db.rewards.Any(x => x.enabled) ? "Waiting for broadcaster" : "Disabled";
        if (!shuttingDown && owner != "" && broadcast != "" && db.rewards.Any(x => x.enabled))
            rewardTask = RewardLoop(owner, rewardSession.Token);
    }

    static async Task RewardLoop(string token, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await EventSocket(token, [("channel.channel_points_custom_reward_redemption.add", new() { { "broadcaster_user_id", broadcast } })], (type, e) =>
                {
                    var id = Str(e.GetProperty("reward"), "id");
                    var r = db.rewards.Find(x => x.id == id && x.enabled);
                    if (r != null)
                        PlayReward(r);
                    return Task.CompletedTask;
                }, () => rewardStatus = "Listening", ct);
            }
            catch (Exception e)
            {
                if (ct.IsCancellationRequested)
                    return;
                if (!RetryPolicy.IsTransient(e))
                {
                    rewardStatus = "Reward connection failed · " + e.Message;
                    return;
                }

                rewardStatus = "Reconnecting · check broadcaster authorization";
            }

            try
            {
                await Task.Delay(10000, ct);
            }
            catch
            {
                return;
            }
        }
    }

    static async Task<object> RewardList()
    {
        if (owner == "" || broadcast == "")
            throw new Exception("Link broadcaster first.");
        return (await ApiCall("channel_points/custom_rewards?broadcaster_id=" + broadcast, token: owner)).EnumerateArray().Select(x => new { id = Str(x, "id"), title = Str(x, "title") }).ToArray();
    }

    static void PlayReward(Reward r)
    {
        if (shuttingDown)
            return;
        if (db.mute)
        {
            activity = "Muted reward";
            return;
        }

        if (!r.video)
        {
            Submit(new(new("reward-" + r.id, r.file, volume: r.volume, random: r.random, recursive: r.recursive), false));
            return;
        }

        if (db.obsSource == "")
        {
            activity = "Configure OBS media source first";
            return;
        }

        if (videoPlaying)
        {
            if (db.settings.mode == "Interrupt")
            {
                StopVideo();
            }
            else if (db.settings.mode == "Queue" && videos.Count < db.settings.limit)
            {
                videos.Enqueue(r);
                return;
            }
            else
            {
                activity = "Video reward skipped while busy";
                return;
            }
        }

        videoPlaying = true;
        videoTask = PlayAfter(videoTask, r, videoSession.Token);
    }

    static async Task PlayAfter(Task prior, Reward r, CancellationToken ct)
    {
        try
        {
            await prior;
        }
        catch
        {
        }

        if (!ct.IsCancellationRequested)
            await PlayVideo(r, ct);
    }

    static void SkipVideo()
    {
        ReplaceSession(ref videoSession, videoTask);
        videoPlaying = false;
        if (videos.TryDequeue(out var next))
            PlayReward(next);
    }

    static void StopVideo()
    {
        ReplaceSession(ref videoSession, videoTask);
        videos.Clear();
        videoPlaying = false;
    }

    static async Task PlayVideo(Reward r, CancellationToken ct)
    {
        string source = db.obsSource;
        int port = db.obsPort;
        string password = "";
        bool restartRequested = false;
        try
        {
            string path = r.file;
            if (r.random)
            {
                var files = await Task.Run(() => Directory.EnumerateFiles(r.file, "*", new EnumerationOptions { RecurseSubdirectories = r.recursive, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System }).Where(x => VideoFile(x)).ToArray(), ct);
                if (files.Length == 0)
                    throw new Exception("No video clips found");
                path = files[Random.Shared.Next(files.Length)];
            }

            if (!File.Exists(path))
                throw new Exception("Video missing");
            password = ObsPassword();
            using var ws = await ObsProtocol.Connect(port, () => password, ct);
            obsStatus = "Connected";
            await ObsRequest(ws, "SetInputSettings", new { inputName = source, inputSettings = new { is_local_file = true, local_file = path, looping = false }, overlay = true }, ct);
            await ObsRequest(ws, "SetInputVolume", new { inputName = source, inputVolumeMul = r.volume / 100d }, ct);
            restartRequested = true;
            await ObsRequest(ws, "TriggerMediaInputAction", new { inputName = source, mediaAction = "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_RESTART" }, ct);
            activity = "Playing reward · " + Path.GetFileName(path);
            await Task.Delay(750, ct);
            var end = DateTime.UtcNow.AddHours(2);
            while (DateTime.UtcNow < end)
            {
                var result = await ObsRequest(ws, "GetMediaInputStatus", new { inputName = source }, ct);
                if (Str(result, "mediaState")is "OBS_MEDIA_STATE_ENDED" or "OBS_MEDIA_STATE_STOPPED" or "OBS_MEDIA_STATE_ERROR" or "OBS_MEDIA_STATE_NONE")
                    break;
                await Task.Delay(700, ct);
            }
        }
        catch (Exception e)
        {
            if (!ct.IsCancellationRequested)
            {
                activity = "OBS · " + e.Message;
                obsStatus = e.Message;
            }
        }
        finally
        {
            if (ct.IsCancellationRequested && restartRequested)
            {
                try
                {
                    using var cleanup = new CancellationTokenSource(3000);
                    using var stopWs = await ObsProtocol.Connect(port, () => password, cleanup.Token);
                    await ObsRequest(stopWs, "TriggerMediaInputAction", new { inputName = source, mediaAction = "OBS_WEBSOCKET_MEDIA_INPUT_ACTION_STOP" }, cleanup.Token);
                }
                catch (Exception e)
                {
                    if (!shuttingDown)
                        activity = "OBS stop · " + e.Message;
                }
            }

            if (!ct.IsCancellationRequested)
            {
                videoPlaying = false;
                if (!shuttingDown && videos.TryDequeue(out var next))
                    PlayReward(next);
            }
        }
    }

    static bool VideoFile(string p) => Path.GetExtension(p).ToLowerInvariant()is ".mp4" or ".mkv" or ".webm" or ".mov" or ".avi";
    static string ObsPassword() => File.Exists(obsSecret) ? Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(obsSecret), null, DataProtectionScope.CurrentUser)) : "";
    static async Task<ClientWebSocket> ConnectObs(CancellationToken ct)
    {
        try
        {
            var ws = await ObsProtocol.Connect(db.obsPort, ObsPassword, ct);
            obsStatus = "Connected";
            return ws;
        }
        catch (Exception e)
        {
            obsStatus = e.Message;
            throw;
        }
    }

    static Task<JsonElement> ObsRequest(ClientWebSocket ws, string type, object args, CancellationToken ct) => ObsProtocol.Request(ws, type, args, ct);
    static async Task<string> TestObs()
    {
        try
        {
            using var ws = await ConnectObs(session.Token);
            var version = await ObsRequest(ws, "GetVersion", new { }, session.Token);
            obsStatus = "Connected to OBS " + Str(version, "obsVersion");
            if (string.IsNullOrWhiteSpace(db.obsSource))
                return obsStatus + " · choose a Media Source to play videos.";
            var source = await ObsRequest(ws, "GetInputSettings", new { inputName = db.obsSource }, session.Token);
            if (Str(source, "inputKind") != "ffmpeg_source")
                throw new IOException("Connected to OBS, but the selected source is not a native Media Source.");
            return obsStatus += " · Media Source verified";
        }
        catch (Exception e)
        {
            obsStatus = e.Message;
            throw;
        }
    }
}
