using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.Json;

static class ObsTests
{
    public static async Task Run()
    {
        // Protocol reference example, independently calculated in Python.
        if (ObsProtocol.Authentication("password", "salt", "challenge") != "zTM5ki6L2vVvBQiTG9ckH1Lh64AbnCf6XZ226UmnkIA=")
            throw new Exception("OBS hash differs");
        await Scenario(false);
        await Scenario(true);
        Console.WriteLine("OBS mock WebSocket: explicit JSON negotiation, authentication, requests, and 4009 diagnostic passed");
    }

    static async Task Scenario(bool reject)
    {
        var tcp = new TcpListener(IPAddress.Loopback, 0);
        tcp.Start();
        int port = ((IPEndPoint)tcp.LocalEndpoint).Port;
        tcp.Stop();
        using var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        var ct = deadline.Token;
        var server = Task.Run(async () =>
        {
            var context = await listener.GetContextAsync().WaitAsync(ct);
            using var ws = (await context.AcceptWebSocketAsync("obswebsocket.json")).WebSocket;
            await Send(ws, new { op = 0, d = new { rpcVersion = 1, authentication = new { salt = "salt", challenge = "challenge" } } }, ct);
            var id = await Read(ws, ct);
            if (id.GetProperty("op").GetInt32() != 1 || id.GetProperty("d").GetProperty("authentication").GetString() != "zTM5ki6L2vVvBQiTG9ckH1Lh64AbnCf6XZ226UmnkIA=")
                throw new Exception("OBS identify mismatch");
            if (reject)
            {
                await ws.CloseOutputAsync((WebSocketCloseStatus)4009, "Authentication failed.", ct);
                return;
            }

            await Send(ws, new { op = 2, d = new { negotiatedRpcVersion = 1 } }, ct);
            var request = await Read(ws, ct);
            var args = request.GetProperty("d");
            await Send(ws, new { op = 7, d = new { requestType = "GetVersion", requestId = args.GetProperty("requestId").GetString(), requestStatus = new { result = true, code = 100 }, responseData = new { obsVersion = "mock" } } }, ct);
        }, ct);
        try
        {
            using var ws = await ObsProtocol.Connect(port, () => "password", ct);
            if (reject)
                throw new Exception("Expected OBS rejection");
            var v = await ObsProtocol.Request(ws, "GetVersion", new { }, ct);
            if (v.GetProperty("obsVersion").GetString() != "mock")
                throw new Exception("OBS request response mismatch");
        }
        catch (IOException e)when (reject && e.Message.Contains("4009") && e.Message.Contains("Authentication failed"))
        {
        }

        await server;
    }

    static async Task Send(WebSocket ws, object packet, CancellationToken ct) => await ws.SendAsync(new ArraySegment<byte>(JsonSerializer.SerializeToUtf8Bytes(packet)), WebSocketMessageType.Text, true, ct);
    static async Task<JsonElement> Read(WebSocket ws, CancellationToken ct)
    {
        var b = new byte[8192];
        var r = await ws.ReceiveAsync(new ArraySegment<byte>(b), ct);
        return JsonSerializer.Deserialize<JsonElement>(b.AsSpan(0, r.Count));
    }
}
