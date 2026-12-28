#region
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json.Nodes;
#endregion

namespace Brigid.SmokeTests;

/// <summary>A report server on this machine (BRIG-229): it stores each report in memory and answers with a reference.</summary>
public sealed class ReportServer : IAsyncDisposable
{
    private readonly HttpListener Listener = new();
    private readonly ConcurrentQueue<JsonNode> Reports = new();
    private readonly Task Loop;

    public ReportServer()
    {
        using (var probe = new TcpListener(IPAddress.Loopback, 0))
        {
            probe.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint)probe.LocalEndpoint).Port}/v1/reports";
        }

        Listener.Prefixes.Add(Url + "/");
        Listener.Start();
        Loop = AnswerAsync();
    }

    public string Url { get; }

    public IReadOnlyCollection<JsonNode> Received => Reports;

    private async Task AnswerAsync()
    {
        while (Listener.IsListening)
        {
            HttpListenerContext context;

            try
            {
                context = await Listener.GetContextAsync();
            } catch (Exception ex) when (ex is HttpListenerException or ObjectDisposedException)
            {
                //the stop of the listener ends the wait
                return;
            }

            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            Reports.Enqueue(JsonNode.Parse(await reader.ReadToEndAsync())!);
            context.Response.StatusCode = 201;
            context.Response.ContentType = "application/json";
            context.Response.Close("""{"reference":"RPT-1"}"""u8.ToArray(), willBlock: false);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Listener.Stop();
        await Loop;
        Listener.Close();
    }
}
