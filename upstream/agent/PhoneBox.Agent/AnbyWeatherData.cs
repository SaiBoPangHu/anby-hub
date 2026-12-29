using System.Globalization;
using System.Text;
using System.Text.Json;

namespace PhoneBox.Agent;

internal enum WeatherOrigin { BestMatch, Ecmwf, Wttr }

internal sealed record WeatherPlace(string City, double Lat, double Lon)
{
    internal bool Configured => !string.IsNullOrWhiteSpace(City) && City.EnumerateRunes().Count() <= 32
        && !City.Any(c => char.IsControl(c) || c is '<' or '>')
        && AnbyAccess.ValidPosition(Lat, Lon) && (Lat != 0 || Lon != 0);

    // Never send the saved label, request URL, cookies or phone identifiers.
    internal Uri Url(WeatherOrigin origin)
    {
        if (!Configured) throw new InvalidOperationException("Weather location is not configured.");
        if (origin == WeatherOrigin.Wttr)
            return new Uri(FormattableString.Invariant($"https://wttr.in/{Lat:0.00######},{Lon:0.00######}?format=j1"));
        var pair = FormattableString.Invariant($"latitude={Lat:R}&longitude={Lon:R}");
        return new Uri("https://api.open-meteo.com/v1/forecast?" + pair
            + "&current=temperature_2m,apparent_temperature,relative_humidity_2m,wind_speed_10m,weather_code,is_day"
            + "&hourly=temperature_2m&daily=sunrise,sunset&temperature_unit=celsius&wind_speed_unit=kmh"
            + "&timezone=auto&timeformat=unixtime&forecast_days=3"
            + (origin == WeatherOrigin.Ecmwf ? "&models=ecmwf_ifs025" : ""));
    }

    // Both services use nearby grid cells/towns. Reject unrelated locations
    // without relying on a language-specific spelling of the city name.
    internal bool Near(double lat, double lon)
    {
        if (!AnbyAccess.ValidPosition(lat, lon)) return false;
        var dx = Math.IEEERemainder(lon - Lon, 360) * Math.Cos((lat + Lat) * Math.PI / 360);
        return dx * dx + (lat - Lat) * (lat - Lat) <= 0.25;
    }
}

internal sealed record WeatherPoint(long At, double Temp);

internal sealed record WeatherReading(double Temperature, int Code, bool IsDay, long ObservedAt, long FetchedAt,
    string Source, double FeelsLike, double Humidity, double WindKmh, string? Sunrise, string? Sunset,
    int UtcOffsetSec, WeatherPoint[] Hourly, string? Condition = null, bool EstimatedTime = false)
{
    internal const long Minute = 60_000, FreshMs = 15 * Minute, RetryMs = 2 * Minute, MaxAgeMs = 120 * Minute;
    internal const int Limit = 128 * 1024;
    internal long FreshUntil => Math.Min(FetchedAt + FreshMs,
        ObservedAt + (Source == "wttr.in" ? MaxAgeMs : 45 * Minute));
    internal bool Usable(long now) => now >= FetchedAt && now - FetchedAt < MaxAgeMs
        && ObservedAt <= now + Minute && now - ObservedAt < MaxAgeMs;
    internal bool Fresh(long now) => Usable(now) && now < FreshUntil;

    internal static WeatherReading? Parse(ReadOnlyMemory<byte> bytes, WeatherOrigin origin, WeatherPlace place, long now)
    {
        if (bytes.Length is 0 or > Limit || !place.Configured) return null;
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 10, AllowDuplicateProperties = false });
            var data = origin == WeatherOrigin.Wttr
                ? WeatherParser.Wttr(json.RootElement, place, now)
                : WeatherParser.OpenMeteo(json.RootElement, place, origin, now);
            if (data is null || !data.Usable(now) || data.ObservedAt <= 0
                || data.Temperature is not (>= -100 and <= 70) || data.FeelsLike is not (>= -130 and <= 100)
                || data.Humidity is not (>= 0 and <= 100) || data.WindKmh is not (>= 0 and <= 550)
                || data.Hourly.Length < 8 || data.Hourly[0].At > now + 3 * 60 * Minute
                || data.Hourly[^1].At < now + 24 * 60 * Minute) return null;
            return data;
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or ArgumentException
            or IndexOutOfRangeException or InvalidOperationException or OverflowException) { return null; }
    }
}

internal sealed record WeatherResult(WeatherReading? Data, long RefreshAfter, long ManualAfter, bool Throttled, bool Stale);

// Shared, bounded, on-demand cache. The gate serializes concurrent phone and
// desktop requests. Coordinates never come from URL query parameters.
internal sealed class WeatherCache(Func<WeatherPlace, WeatherOrigin, CancellationToken, Task<WeatherReading?>> fetch,
    Func<long> now)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private WeatherPlace? _place;
    private WeatherReading? _last;
    private long _retryAt, _manualAfter;
    private const long ManualInterval = 30_000;
    private static readonly WeatherOrigin[] Sources = [WeatherOrigin.BestMatch, WeatherOrigin.Ecmwf, WeatherOrigin.Wttr];

    internal async Task<WeatherResult> Read(WeatherPlace place, CancellationToken ct, bool manual = false)
    {
        if (!place.Configured) return new(null, 0, 0, false, false);
        await _gate.WaitAsync(ct);
        try
        {
            if (_place != place)
            {
                _place = place;
                _last = null;
                _retryAt = _manualAfter = 0;
            }
            long at = now();
            if (_last?.Usable(at) == false) _last = null;
            if (_manualAfter - at > ManualInterval) _manualAfter = 0;
            if (_retryAt - at > WeatherReading.RetryMs) _retryAt = 0;
            bool throttled = manual && at < _manualAfter;
            bool refresh = manual ? !throttled : at >= _retryAt && _last?.Fresh(at) != true;
            if (refresh)
            {
                if (manual) _manualAfter = at + ManualInterval;
                _retryAt = at + WeatherReading.RetryMs;
                foreach (var origin in Sources)
                {
                    ct.ThrowIfCancellationRequested();
                    var candidate = await fetch(place, origin, ct);
                    if (candidate is null || !candidate.Usable(now())
                        || (_last is not null && candidate.ObservedAt < _last.ObservedAt)) continue;
                    _last = candidate;
                    if (candidate.Fresh(now())) { _retryAt = 0; break; }
                }
                if (_retryAt != 0) _retryAt = now() + WeatherReading.RetryMs;
            }
            at = now();
            if (_last?.Usable(at) == false) _last = null;
            bool stale = _last is not null && (_retryAt != 0 || !_last.Fresh(at));
            var next = _retryAt != 0 ? _retryAt : _last?.FreshUntil ?? at;
            return new(_last, next, _manualAfter > at ? _manualAfter : 0, throttled, stale);
        }
        finally { _gate.Release(); }
    }
}
