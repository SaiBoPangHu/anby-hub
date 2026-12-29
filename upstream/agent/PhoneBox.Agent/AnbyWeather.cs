namespace PhoneBox.Agent;

internal static class AnbyWeather
{
    internal const string WeatherPath = "/api/anby/weather";
    private static readonly WeatherCache Cache = new(WeatherFetch.Get, () => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());

    private static WeatherPlace Place(ConfigStore store)
    {
        var weather = store.Get().Weather;
        return new WeatherPlace(weather.City?.Trim() ?? "", weather.Lat, weather.Lon);
    }

    internal static void Map(WebApplication app, RequestGate gate) =>
        app.MapGet(WeatherPath, async Task<IResult> (HttpContext ctx, ConfigStore store, CancellationToken ct) =>
        {
            var request = ctx.Request;
            if (request.Path != WeatherPath || gate.OnPhonePort(ctx) && !RequestGate.FromPhone(ctx))
                return Results.StatusCode(403);
            bool manual = request.QueryString.HasValue;
            if (manual && (request.Query.Count != 1 || request.Query["refresh"].Count != 1 || request.Query["refresh"] != "1"))
                return Results.StatusCode(403);
            var place = Place(store);
            if (!place.Configured)
                return Results.Json(new { city = "", lat = 0, lon = 0, temperature = (double?)null, code = (int?)null,
                    isDay = (bool?)null, observedAt = (long?)null, fetchedAt = (long?)null, stale = false,
                    source = (string?)null, reason = "unconfigured", hourly = Array.Empty<WeatherPoint>(),
                    manualAfter = 0, throttled = false });
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(11_900);
            WeatherResult result;
            try { result = await Cache.Read(place, budget.Token, manual); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                return Results.Json(new { error = "天气请求超时，请稍后重试。", reason = "timeout",
                    refreshAfter = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + WeatherReading.RetryMs }, statusCode: 503);
            }
            if (Place(store) != place) return Results.Json(new { error = "天气位置已更改，请刷新。", reason = "changed" }, statusCode: 409);
            if (result.Data is not { } data)
                return Results.Json(new { error = "天气服务暂时不可用，请稍后重试。", reason = "unavailable",
                    result.RefreshAfter, result.ManualAfter, result.Throttled }, statusCode: 503);
            return Results.Json(new { place.City, place.Lat, place.Lon, data.Temperature, data.Code, data.IsDay,
                data.ObservedAt, data.FetchedAt, result.Stale, data.Source, result.RefreshAfter,
                data.FeelsLike, data.Humidity, data.WindKmh, data.Sunrise, data.Sunset, data.UtcOffsetSec, data.Hourly,
                data.Condition, data.EstimatedTime, result.ManualAfter, result.Throttled });
        });
}
