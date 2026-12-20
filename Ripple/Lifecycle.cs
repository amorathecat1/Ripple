using System.Threading;
using System.Threading.Tasks;

partial class Program
{
    // The old token source lives until its operation has returned.
    static void ReplaceSession(ref CancellationTokenSource source, Task operation)
    {
        var old = source;
        source = new CancellationTokenSource();
        old.Cancel();
        _ = operation.ContinueWith(_ => old.Dispose(), CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
    }

    static async Task ExitRipple()
    {
        if (shuttingDown) return;
        shuttingDown = true;
        activity = "Shutting down";
        try
        {
            StopLan();
            session.Cancel();
            manager.Cancel();
            rewardSession.Cancel();
            StopAll();
            StopVideo();
            // Keep the UI message pump alive for OBS cleanup, but never hang exit.
            await Task.WhenAny(Task.WhenAll(chatTask, managerTask, rewardTask, videoTask),
                Task.Delay(TimeSpan.FromSeconds(5)));
        }
        finally
        {
            System.Windows.Forms.Application.Exit();
        }
    }
}
