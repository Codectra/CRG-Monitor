using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

/// <summary>A small web server on this computer that pretends to be the releases on GitHub.</summary>
internal sealed class FakeReleases : IDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);

    /// <summary>What is behind each path. A path that is missing here answers 404.</summary>
    public readonly ConcurrentDictionary<string, byte[]> Files = new();
    public readonly ConcurrentQueue<string> Requests = new();
    /// <summary>Answers everything with this status when set.</summary>
    public int? Status;
    /// <summary>Promises more than it sends and hangs up.</summary>
    public bool BreaksOff;
    /// <summary>Sends ten bytes a second.</summary>
    public bool Drips;
    /// <summary>The real server sends every file from another address.</summary>
    public bool Redirects = true;

    public Uri Address { get; }

    public FakeReleases()
    {
        _listener.Start();
        Address = new($"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}/releases/");
        _ = ServeAsync();
    }

    /// <param name="portable">The .zip with the portable version, releases before it had none.</param>
    public void Publish(string version, byte[] setup, byte[]? portable = null)
    {
        static string Checksum(byte[] file) => Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(file));
        Files["/releases/latest/download/update.txt"] = Encoding.UTF8.GetBytes(TestKey.Sign(version, Checksum(setup), portable: portable is null ? null : Checksum(portable)));
        Files[$"/releases/download/v{version}/CrgMonitorSetup.exe"] = setup;
        if (portable is not null) Files[$"/releases/download/v{version}/CrgMonitorPortable.zip"] = portable;
    }

    public void Dispose() => _listener.Dispose();

    private async Task ServeAsync()
    {
        try
        {
            while (true)
            {
                var client = await _listener.AcceptTcpClientAsync();
                _ = AnswerAsync(client);
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException) { /* The test has ended. */ }
    }

    private async Task AnswerAsync(TcpClient client)
    {
        using (client)
            try
            {
                var stream = client.GetStream();
                using var reader = new StreamReader(stream, leaveOpen: true);
                var request = new StringBuilder();
                while (await reader.ReadLineAsync() is { Length: > 0 } line) request.Append(line).Append('\n');
                Requests.Enqueue(request.ToString());
                string path = request.ToString().Split(' ')[1];
                bool moved = path.StartsWith("/moved");
                bool exists = Files.TryGetValue(moved ? path["/moved".Length..] : path, out byte[]? body);
                int status = Status ?? (!exists ? 404 : Redirects && !moved ? 302 : 200);
                if (status != 200) body = "Something else"u8.ToArray();
                string headers = $"HTTP/1.1 {status} Answer\r\nContent-Length: {body!.Length}\r\nConnection: close\r\n{(status == 302 ? $"Location: /moved{path}\r\n" : "")}\r\n";
                await stream.WriteAsync(Encoding.ASCII.GetBytes(headers));
                for (int i = 0; Drips && i < body.Length; i++)
                {
                    await stream.WriteAsync(body.AsMemory(i, 1));
                    await Task.Delay(100);
                }
                await stream.WriteAsync(BreaksOff ? body.AsMemory(0, body.Length / 2) : body);
            }
            catch (IOException) { /* The other side hung up. */ }
    }
}
