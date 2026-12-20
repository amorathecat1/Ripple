using System.IO;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using Microsoft.Win32;

partial class Program
{
    record Job(Rule rule, bool intro, string device = null);
    class Voice : IDisposable
    {
        public Job job;
        public AudioFileReader source;
        public WasapiOut output;
        public MMDevice endpoint;
        public void Dispose()
        {
            try
            {
                output?.Dispose();
            }
            finally
            {
                try
                {
                    source?.Dispose();
                }
                finally
                {
                    endpoint?.Dispose();
                }
            }
        }
    }

    static List<Voice> playing = new();
    static Queue<Job> waiting = new();
    static long gapUntil;
    static int wake;
    static string warning = "";
    static string Route(bool intro)
    {
        var o = db.settings;
        return intro && o.intro != "same" ? o.intro : o.sfx;
    }

    static Dictionary<string, string> Devices()
    {
        var list = new Dictionary<string, string>();
        try
        {
            using var en = new MMDeviceEnumerator();
            foreach (var d in en.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active))
            {
                using (d)
                    list[d.ID] = d.FriendlyName;
            }

            warning = list.Count == 0 ? "No active Windows outputs" : new[]
            {
                Route(false),
                Route(true)
            }.Any(k => k != "" && !list.ContainsKey(k)) ? "Selected output missing. " + (db.settings.fallback ? "Using default when needed." : "Playback on that route paused.") : "";
        }
        catch
        {
            warning = "Windows audio unavailable";
        }

        return list;
    }

    static void Trigger(Rule r) => Submit(new(r, false));
    static void Play(string file, int volume) => Trigger(new("preview", file, volume: volume));
    static void Submit(Job job)
    {
        if (shuttingDown)
            return;
        if (db.mute)
        {
            activity = "Muted";
            return;
        }

        bool duplicate = playing.Any(v => v.job.rule.file == job.rule.file) || waiting.Any(v => v.rule.file == job.rule.file);
        var decision = Policy.ActionFor(db.settings, playing.Count, waiting.Count, duplicate);
        if (decision == "reject")
        {
            activity = "Sound ignored by playback limits";
            return;
        }

        if (decision == "interrupt")
            StopAll();
        if (decision == "wait")
        {
            waiting.Enqueue(job);
            return;
        }

        Begin(job);
    }

    static void StopAll()
    {
        wake++;
        gapUntil = 0;
        waiting.Clear();
        foreach (var v in playing.ToArray())
        {
            playing.Remove(v);
            DisposeVoice(v);
        }
    }

    static void DisposeVoice(Voice v)
    {
        try
        {
            v.Dispose();
        }
        catch (Exception e)
        {
            activity = "Audio cleanup · " + e.Message;
        }
    }

    static void End(Voice v)
    {
        if (!playing.Remove(v))
            return;
        DisposeVoice(v);
        if (waiting.Count == 0)
            return;
        gapUntil = Environment.TickCount64 + db.settings.gap;
        Pump(++wake);
    }

    static async void Pump(int stamp)
    {
        await Task.Delay((int)Math.Max(1, gapUntil - Environment.TickCount64));
        if (stamp == wake && playing.Count == 0 && waiting.TryDequeue(out var next))
            Begin(next);
    }

    static async void Begin(Job job)
    {
        var v = new Voice
        {
            job = job
        };
        playing.Add(v);
        try
        {
            var r = job.rule;
            var path = r.random ? await Task.Run(() => picker.Pick(r)) : r.file;
            if (!playing.Contains(v))
                return;
            if (!File.Exists(path))
                throw new Exception("Missing sound file");
            var id = job.device ?? Route(job.intro);
            using var en = new MMDeviceEnumerator();
            if (id != "")
            {
                try
                {
                    v.endpoint = en.GetDevice(id);
                    if (v.endpoint.State != DeviceState.Active)
                        throw new Exception();
                }
                catch
                {
                    v.endpoint?.Dispose();
                    v.endpoint = null;
                    warning = "Selected audio device unavailable";
                    if (!db.settings.fallback || job.device != null)
                        throw new Exception(warning);
                }
            }

            if (v.endpoint != null && warning != "")
                Devices();
            v.endpoint ??= en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia);
            v.source = new AudioFileReader(path)
            {
                Volume = Math.Clamp(r.volume, 0, 100) / 100f
            };
            v.output = new WasapiOut(v.endpoint, AudioClientShareMode.Shared, true, 60);
            v.output.Init(v.source);
            v.output.PlaybackStopped += (_, e) =>
            {
                if (!ui.IsDisposed)
                    ui.BeginInvoke(new Action(() =>
                    {
                        if (e.Exception != null && playing.Contains(v))
                            activity = "Playback error · check audio device";
                        End(v);
                    }));
            };
            v.output.Play();
            activity = "Playing " + Path.GetFileName(path);
        }
        catch (Exception e)
        {
            activity = "Audio · " + e.Message;
            End(v);
        }
    }

    static void Settings(Options o)
    {
        if (o.listCooldown is < 5 or > 300 || o.listCap is < 1 or > 5 || o.limit is < 1 or > 100 || o.gap is < 0 or > 30000 || o.parallel is < 1 or > 10 || o.spacing is < 0 or > 60 || o.mode is not ("Interrupt" or "Queue" or "Ignore" or "Overlap"))
            throw new Exception("Check playback settings");
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (o.startup)
            key.SetValue("Ripple", "\"" + Environment.ProcessPath + "\" --startup");
        else
            key.DeleteValue("Ripple", false);
        if (o.mode != db.settings.mode)
            StopAll();
        db.settings = o;
        Persist();
        Devices();
    }
}
