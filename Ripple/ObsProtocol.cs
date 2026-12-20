using System.IO;
using System.Net.WebSockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

// OBS WebSocket 5 JSON protocol, shared by connection test and playback.
static class ObsProtocol
{
    public static string CloseMessage(int code, string reason, string stage)
    {
        string hint = code switch
        {
            4009 => "Authentication failed. Copy the OBS WebSocket server password again, save OBS settings, then retry.",
            4010 => "Unsupported OBS WebSocket protocol version. Ripple requires OBS WebSocket 5.x.",
            4011 => "OBS invalidated this connection.",
            4002 => "OBS rejected the message encoding.",
            4003 or 4004 or 4005 or 4006 or 4007 or 4008 => "OBS rejected the protocol message.",
            _ => "OBS ended the connection."
        };
        return $"OBS WebSocket {code} during {stage}: {hint}" + (string.IsNullOrWhiteSpace(reason) ? "" : " OBS reason: " + reason);
    }

    public static string Authentication(string password, string salt, string challenge)
    {
        string Hash(string s) => Convert.ToBase64String(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        return Hash(Hash(password + salt) + challenge);
    }

    public static async Task<ClientWebSocket> Connect(int port, Func<string> password, CancellationToken ct)
    {
        var ws = new ClientWebSocket();
        string stage = "opening socket";
        try
        {
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
            deadline.CancelAfter(TimeSpan.FromSeconds(10));
            ws.Options.AddSubProtocol("obswebsocket.json");
            await ws.ConnectAsync(new Uri("ws://127.0.0.1:" + port), deadline.Token);
            stage = "receiving Hello";
            var packet = await Read(ws, stage, deadline.Token);
            if (packet.GetProperty("op").GetInt32() != 0)
                throw new IOException("Expected OBS WebSocket 5 Hello message.");
            var hello = packet.GetProperty("d");
            if (hello.GetProperty("rpcVersion").GetInt32() < 1)
                throw new IOException("OBS WebSocket RPC version is not supported.");
            if (!hello.TryGetProperty("authentication", out var auth))
                throw new IOException("Enable password authentication in OBS WebSocket settings.");
            var secret = password();
            if (string.IsNullOrEmpty(secret))
                throw new IOException("No OBS WebSocket password saved. Enter the server password and click Save OBS settings.");
            stage = "authentication";
            var authentication = Authentication(secret, auth.GetProperty("salt").GetString()!, auth.GetProperty("challenge").GetString()!);
            await Send(ws, new { op = 1, d = new { rpcVersion = 1, authentication, eventSubscriptions = 0 } }, deadline.Token);
            packet = await Read(ws, stage, deadline.Token);
            if (packet.GetProperty("op").GetInt32() != 2)
                throw new IOException("Expected OBS Identified message.");
            return ws;
        }
        catch (OperationCanceledException)when (!ct.IsCancellationRequested)
        {
            ws.Dispose();
            throw new IOException("OBS connection timed out during " + stage + ". Check OBS is running and port is correct.");
        }
        catch (WebSocketException e)
        {
            ws.Dispose();
            throw new IOException("OBS WebSocket failed during " + stage + ": " + e.Message, e);
        }
        catch
        {
            ws.Dispose();
            throw;
        }
    }

    public static async Task Send(ClientWebSocket ws, object packet, CancellationToken ct) => await ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(packet)), WebSocketMessageType.Text, true, ct);
    static async Task<JsonElement> Read(ClientWebSocket ws, string stage, CancellationToken ct)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(10));
        using var data = new MemoryStream();
        var buffer = new byte[8192];
        try
        {
            while (true)
            {
                var part = await ws.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                if (part.MessageType == WebSocketMessageType.Close)
                {
                    throw new IOException(CloseMessage((int)(part.CloseStatus ?? ws.CloseStatus ?? WebSocketCloseStatus.Empty), part.CloseStatusDescription ?? ws.CloseStatusDescription ?? "", stage));
                }

                if (part.MessageType != WebSocketMessageType.Text)
                    throw new IOException("OBS returned a non-JSON text frame during " + stage + ". Check WebSocket protocol version.");
                data.Write(buffer, 0, part.Count);
                if (data.Length > 1048576)
                    throw new IOException("OBS returned an oversized message during " + stage + ".");
                if (part.EndOfMessage)
                    return JsonSerializer.Deserialize<JsonElement>(data.ToArray());
            }
        }
        catch (OperationCanceledException)when (!ct.IsCancellationRequested)
        {
            throw new IOException("OBS response timed out during " + stage + ".");
        }
    }

    public static async Task<JsonElement> Request(ClientWebSocket ws, string type, object args, CancellationToken ct)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(10));
        var id = Guid.NewGuid().ToString("N");
        await Send(ws, new { op = 6, d = new { requestType = type, requestId = id, requestData = args } }, deadline.Token);
        while (true)
        {
            var packet = await Read(ws, type, deadline.Token);
            if (packet.GetProperty("op").GetInt32() != 7)
                continue;
            var d = packet.GetProperty("d");
            if (d.GetProperty("requestId").GetString() != id)
                continue;
            var status = d.GetProperty("requestStatus");
            if (!status.GetProperty("result").GetBoolean())
            {
                var comment = status.TryGetProperty("comment", out var c) ? c.GetString() : "";
                throw new IOException($"OBS rejected {type} (code {status.GetProperty("code").GetInt32()})" + (string.IsNullOrWhiteSpace(comment) ? "" : ": " + comment));
            }

            return d.TryGetProperty("responseData", out var result) ? result : default;
        }
    }
}
