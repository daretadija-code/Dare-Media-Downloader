using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace DareMediaDownloader.Services;

public sealed record LiveChatMessage(string Author, string Message, string Timestamp);

/// <summary>
/// Reads live chat messages from a public YouTube Live stream in real time
/// using YouTube's public live_chat continuation endpoint.
/// </summary>
public sealed partial class LiveChatService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/126.0.0.0 Safari/537.36");
        return c;
    }

    public async Task MonitorAsync(
        string youtubeUrl,
        Action<LiveChatMessage> onMessage,
        Action<string> onStatus,
        CancellationToken ct)
    {
        onStatus("Connecting to YouTube Live Chat...");
        var html = await Http.GetStringAsync(youtubeUrl, ct);

        var apiKeyMatch = ApiKeyRegex().Match(html);
        var contMatch = ContinuationRegex().Match(html);
        if (!apiKeyMatch.Success || !contMatch.Success)
        {
            throw new InvalidOperationException("The video is not an active live broadcast with live chat enabled.");
        }

        var apiKey = apiKeyMatch.Groups[1].Value;
        var continuation = contMatch.Groups[1].Value;
        onStatus("Connected. Monitoring live chat...");

        var seenIds = new HashSet<string>(StringComparer.Ordinal);
        int failures = 0;

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var payload = JsonSerializer.Serialize(new
                {
                    context = new
                    {
                        client = new
                        {
                            clientName = "WEB",
                            clientVersion = "2.20240701.00.00"
                        }
                    },
                    continuation
                });

                using var req = new HttpRequestMessage(HttpMethod.Post, $"https://www.youtube.com/youtubei/v1/live_chat/get_live_chat?key={apiKey}")
                {
                    Content = new StringContent(payload, Encoding.UTF8, "application/json")
                };
                using var resp = await Http.SendAsync(req, ct);
                resp.EnsureSuccessStatusCode();
                var json = await resp.Content.ReadAsStringAsync(ct);

                using var doc = JsonDocument.Parse(json);
                var root = doc.RootElement;
                failures = 0;

                int delayMs = 2500;
                if (root.TryGetProperty("continuationContents", out var cc) &&
                    cc.TryGetProperty("liveChatContinuation", out var lcc))
                {
                    if (lcc.TryGetProperty("actions", out var actions) && actions.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var act in actions.EnumerateArray())
                        {
                            if (!act.TryGetProperty("addChatItemAction", out var addItem)) continue;
                            if (!addItem.TryGetProperty("item", out var item)) continue;
                            if (!item.TryGetProperty("liveChatTextMessageRenderer", out var msg)) continue;

                            var id = msg.TryGetProperty("id", out var idProp) ? idProp.GetString() ?? "" : "";
                            if (!string.IsNullOrEmpty(id) && !seenIds.Add(id)) continue;

                            var author = msg.TryGetProperty("authorName", out var an) && an.TryGetProperty("simpleText", out var st)
                                ? st.GetString() ?? "User"
                                : "User";

                            var text = ExtractRunsText(msg);
                            var ts = DateTime.Now.ToString("HH:mm:ss");
                            if (!string.IsNullOrWhiteSpace(text))
                                onMessage(new LiveChatMessage(author, text, ts));
                        }
                    }

                    if (lcc.TryGetProperty("continuations", out var conts) && conts.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var cItem in conts.EnumerateArray())
                        {
                            if (cItem.TryGetProperty("invalidationContinuationData", out var icd) &&
                                icd.TryGetProperty("continuation", out var nc))
                            {
                                continuation = nc.GetString() ?? continuation;
                                if (icd.TryGetProperty("timeoutMs", out var tm) && tm.TryGetInt32(out var ms))
                                    delayMs = Math.Clamp(ms, 1500, 6000);
                                break;
                            }
                            if (cItem.TryGetProperty("timedContinuationData", out var tcd) &&
                                tcd.TryGetProperty("continuation", out var tc))
                            {
                                continuation = tc.GetString() ?? continuation;
                                if (tcd.TryGetProperty("timeoutMs", out var tm) && tm.TryGetInt32(out var ms))
                                    delayMs = Math.Clamp(ms, 1500, 6000);
                                break;
                            }
                        }
                    }
                }

                await Task.Delay(delayMs, ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch
            {
                failures++;
                if (failures >= 5)
                {
                    onStatus("Could not recover chat connection after multiple attempts.");
                    break;
                }
                await Task.Delay(3000, ct);
            }
        }
    }

    private static string ExtractRunsText(JsonElement msg)
    {
        if (!msg.TryGetProperty("message", out var m) || !m.TryGetProperty("runs", out var runs) || runs.ValueKind != JsonValueKind.Array)
            return string.Empty;

        var sb = new StringBuilder();
        foreach (var run in runs.EnumerateArray())
        {
            if (run.TryGetProperty("text", out var t))
                sb.Append(t.GetString());
            else if (run.TryGetProperty("emoji", out var em) && em.TryGetProperty("shortcuts", out var sc) && sc.ValueKind == JsonValueKind.Array && sc.GetArrayLength() > 0)
                sb.Append(sc[0].GetString());
        }
        return sb.ToString().Trim();
    }

    public static string FormatMessage(LiveChatMessage msg, int formatIndex) => formatIndex switch
    {
        0 => msg.Message,
        1 => $"{msg.Author}: {msg.Message}",
        2 => $"[{msg.Timestamp}] {msg.Message}",
        3 => $"[{msg.Timestamp}] {msg.Author}: {msg.Message}",
        4 => $"{msg.Message} ({msg.Author})",
        5 => $"{msg.Message} [{msg.Timestamp}]",
        6 => $"{msg.Message} ({msg.Author}, {msg.Timestamp})",
        7 => $"{msg.Message} [{msg.Timestamp}] ({msg.Author})",
        _ => $"{msg.Author}: {msg.Message}"
    };

    [GeneratedRegex(@"""INNERTUBE_API_KEY""\s*:\s*""([^""]+)""", RegexOptions.Compiled)]
    private static partial Regex ApiKeyRegex();

    [GeneratedRegex(@"""continuation""\s*:\s*""([A-Za-z0-9_\-%=]{30,})""", RegexOptions.Compiled)]
    private static partial Regex ContinuationRegex();
}
