using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

/// <summary>On-demand relay for one public, location-independent element set.
/// No observer coordinates, phone headers, tokens, or cookies are sent to the provider.
/// All propagation, pass and lighting calculations take place in the phone.</summary>
internal static class AnbyOrbit
{
    internal const string OrbitPath = "/api/anby/orbit";
    private const string Source = "https://celestrak.org/NORAD/elements/gp.php?CATNR=25544&FORMAT=TLE";
    private const long Hour = 3600_000, Refresh = 6 * Hour;
    private const int Limit = 4096;
    private sealed record Entry(string Line1, string Line2, long FetchedAt);
    private static readonly SemaphoreSlim Sync = new(1, 1);
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = TimeSpan.FromSeconds(9), MaxResponseContentBufferSize = Limit };
    private static Entry? current;
    private static long retryAt;
    private static string Cache => Path.Combine(AppPaths.LocalDir, "iss-25544.json");

    internal static void Map(WebApplication app, RequestGate gate) =>
        app.MapGet(OrbitPath, (HttpContext ctx, CancellationToken ct) =>
        {
            // Same-origin settings requests and authenticated app traffic only.
            // The outer middleware validates the settings origin or phone token.
            if (ctx.Request.QueryString.HasValue ||
                (gate.OnPhonePort(ctx) && !RequestGate.FromPhone(ctx)))
                return Task.FromResult<IResult>(Results.StatusCode(403));
            return Get(ct);
        });

    private static bool CheckLine(string? line, string start)
    {
        if (line is not { Length: 69 } || !line.StartsWith(start, StringComparison.Ordinal)
            || line.Any(c => c < ' ' || c > '~') || !char.IsAsciiDigit(line[68])) return false;
        var sum = 0;
        foreach (var c in line.AsSpan(0,68)) sum += char.IsAsciiDigit(c) ? c-'0' : c == '-' ? 1 : 0;
        return sum % 10 == line[68]-'0';
    }

    internal static long Epoch(string? a, string? b)
    {
        if (!CheckLine(a, "1 25544U ") || !CheckLine(b, "2 25544 ")
            || !int.TryParse(a!.AsSpan(18,2), NumberStyles.None, CultureInfo.InvariantCulture, out int y)
            || !double.TryParse(a.AsSpan(20,12), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var day)
            || !double.IsFinite(day) || day < 1 || day >= (DateTime.IsLeapYear(2000+y) ? 367 : 366))
            return 0;
        return new DateTimeOffset(2000 + y, 1, 1, 0, 0, 0, TimeSpan.Zero).AddDays(day - 1).ToUnixTimeMilliseconds();
    }

    private static bool Sane(Entry? e, long now) => e is not null
        && e.FetchedAt > 0 && e.FetchedAt <= now + 60000
        && Epoch(e.Line1,e.Line2) is > 0 and var t && t <= now + 6 * Hour;

    private static Entry? Load()
    {
        try
        {
            var f = new FileInfo(Cache);
            if (f.Exists && f.Length <= Limit && (f.Attributes & FileAttributes.ReparsePoint) == 0)
                return JsonSerializer.Deserialize<Entry>(File.ReadAllBytes(f.FullName));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return null;
    }

    private static void Persist(Entry e)
    {
        var temp = Cache + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            if ((File.GetAttributes(AppPaths.LocalDir) & FileAttributes.ReparsePoint) != 0) return;
            using (var f = File.Open(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                JsonSerializer.Serialize(f, e);
            File.Move(temp, Cache, true);
        }
        catch (Exception err) when (err is IOException or UnauthorizedAccessException)
        {
            try { File.Delete(temp); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }

    private static async Task<IResult> Get(CancellationToken ct)
    {
        await Sync.WaitAsync(ct);
        try
        {
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            var last = current ?? Load();
            if (!Sane(last, now)) last = null;
            if ((last is null || now >= last.FetchedAt + Refresh) && now >= retryAt)
            {
                retryAt = now + 30 * 60_000;
                try
                {
                    using var req = new HttpRequestMessage(HttpMethod.Get, Source);
                    req.Headers.UserAgent.ParseAdd("AnbyPhonePanel/1.3.0");
                    using var response = await Client.SendAsync(req, ct);
                    response.EnsureSuccessStatusCode();
                    var lines = Encoding.ASCII.GetString(await response.Content.ReadAsByteArrayAsync(ct))
                        .Split(['\r','\n'],StringSplitOptions.RemoveEmptyEntries);
                    if (lines.Length is 2 or 3)
                    {
                        var data = new Entry(lines[^2],lines[^1],now);
                        if (Sane(data,now) && (last is null || Epoch(data.Line1,data.Line2) >= Epoch(last.Line1,last.Line2)))
                        {
                            current = last = data;
                            Persist(data);
                            retryAt = 0;
                        }
                    }
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or TaskCanceledException) { }
            }
            if (last is null) return Results.Json(new { error = "轨道数据暂不可用，请稍后重试" }, statusCode:503);
            current = last;
            var epoch = Epoch(last.Line1,last.Line2);
            return Results.Json(new { line1 = last.Line1, line2 = last.Line2, fetchedAt = last.FetchedAt, epoch,
                expires = epoch + 168 * Hour, refreshAfter = Math.Max(last.FetchedAt + Refresh, retryAt), source = "CelesTrak" });
        }
        finally { Sync.Release(); }
    }
}
