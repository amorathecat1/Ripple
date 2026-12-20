using System.Net;
using System.Net.Http;
using System.Net.WebSockets;
using System.IO;

static class RetryPolicy
{
    public static bool IsTransient(Exception error) => error switch
    {
        HttpRequestException request => request.StatusCode is not { } status ||
            status == HttpStatusCode.TooManyRequests || (int)status >= 500,
        IOException or WebSocketException or OperationCanceledException => true,
        _ => false
    };

    public static TimeSpan Backoff(int failures) =>
        TimeSpan.FromSeconds(Math.Min(60, 2 * (1 << Math.Clamp(failures - 1, 0, 5))));
}
