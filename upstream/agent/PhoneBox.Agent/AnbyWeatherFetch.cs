namespace PhoneBox.Agent;

internal static class WeatherFetch
{
    private static readonly HttpClient Client = new(new HttpClientHandler
    {
        AllowAutoRedirect = false, UseCookies = false
    }) { Timeout = Timeout.InfiniteTimeSpan, MaxResponseContentBufferSize = WeatherReading.Limit };

    internal static async Task<WeatherReading?> Get(WeatherPlace place, WeatherOrigin origin, CancellationToken ct)
    {
        // Separate timeout per source so an unavailable Open-Meteo host never
        // consumes the time reserved for wttr.in. A full pass fits in 11.3 s.
        using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
        budget.CancelAfter(origin switch { WeatherOrigin.BestMatch => 2900, WeatherOrigin.Ecmwf => 3800, _ => 4600 });
        try
        {
            var bytes = await Client.GetByteArrayAsync(place.Url(origin), budget.Token).WaitAsync(budget.Token);
            return WeatherReading.Parse(bytes, origin, place, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        }
        catch (Exception e) when (e is HttpRequestException or IOException or OperationCanceledException or TimeoutException)
        {
            ct.ThrowIfCancellationRequested();
            return null;
        }
    }
}
