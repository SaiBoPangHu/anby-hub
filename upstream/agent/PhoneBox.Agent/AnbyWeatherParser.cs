using System.Globalization;
using System.Text.Json;

namespace PhoneBox.Agent;

internal static class WeatherParser
{
    private const long Hour = 3_600_000;
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static double Number(JsonElement item)
    {
        var value = item.ValueKind == JsonValueKind.String
            ? double.Parse(item.GetString()!, NumberStyles.Float, Invariant) : item.GetDouble();
        return double.IsFinite(value) ? value : throw new FormatException();
    }

    private static int Integer(JsonElement item)
    {
        var value = Number(item);
        if (Math.Truncate(value) != value) throw new FormatException();
        return checked((int)value);
    }

    private static long Epoch(JsonElement item) => checked(item.GetInt64() * 1000);
    private static DateTimeOffset Local(long ms, int offset) =>
        DateTimeOffset.FromUnixTimeMilliseconds(ms).ToOffset(TimeSpan.FromSeconds(offset));
    private static long Unix(DateOnly date, TimeOnly time, int offset) =>
        new DateTimeOffset(date.ToDateTime(time), TimeSpan.FromSeconds(offset)).ToUnixTimeMilliseconds();

    private static void AddPoint(List<WeatherPoint> points, long time, JsonElement value, long now)
    {
        if (time < now - 3 * Hour || time > now + 33 * Hour || value.ValueKind == JsonValueKind.Null) return;
        double temp = Number(value);
        if (temp is < -100 or > 70 || (points.Count != 0 && time <= points[^1].At)) throw new FormatException();
        points.Add(new(time, temp));
    }

    internal static WeatherReading? OpenMeteo(JsonElement root, WeatherPlace place, WeatherOrigin origin, long now)
    {
        if (!place.Near(Number(root.GetProperty("latitude")), Number(root.GetProperty("longitude")))) return null;
        int offset = Integer(root.GetProperty("utc_offset_seconds"));
        if (offset is < -43200 or > 50400 || offset % 60 != 0) return null;
        var units = root.GetProperty("current_units");
        if (units.GetProperty("time").GetString() != "unixtime"
            || units.GetProperty("temperature_2m").GetString() != "°C"
            || units.GetProperty("apparent_temperature").GetString() != "°C"
            || units.GetProperty("relative_humidity_2m").GetString() != "%"
            || units.GetProperty("wind_speed_10m").GetString() != "km/h"
            || root.GetProperty("hourly_units").GetProperty("temperature_2m").GetString() != "°C") return null;
        var current = root.GetProperty("current");
        int code = Integer(current.GetProperty("weather_code"));
        int day = Integer(current.GetProperty("is_day"));
        if (day is not (0 or 1) || code is not (0 or 1 or 2 or 3 or 45 or 48 or 51 or 53 or 55 or 56 or 57 or 61
            or 63 or 65 or 66 or 67 or 71 or 73 or 75 or 77 or 80 or 81 or 82 or 85 or 86 or 95 or 96 or 99)) return null;

        // Only sunrise/sunset are formatted as local time. Hourly and current
        // Unix timestamps already encode UTC, so never add the offset twice.
        var today = Local(now, offset).Date;
        var daily = root.GetProperty("daily");
        var days = daily.GetProperty("time");
        if (days.GetArrayLength() is < 1 or > 4) return null;
        string? SunriseOrSet(string field, int i)
        {
            var sun = daily.GetProperty(field)[i];
            if (sun.ValueKind == JsonValueKind.Null) return null;
            var local = Local(Epoch(sun), offset);
            return local.Date == today ? local.ToString("HH:mm", Invariant) : null;
        }
        string? sunrise = null, sunset = null;
        for (int i = 0; i < days.GetArrayLength(); i++)
            if (Local(Epoch(days[i]), offset).Date == today)
            {
                sunrise = SunriseOrSet("sunrise", i);
                sunset = SunriseOrSet("sunset", i);
                break;
            }
        var hourly = root.GetProperty("hourly");
        var times = hourly.GetProperty("time");
        var values = hourly.GetProperty("temperature_2m");
        if (times.GetArrayLength() is < 24 or > 96 || times.GetArrayLength() != values.GetArrayLength()) return null;
        var points = new List<WeatherPoint>(36);
        for (int i = 0; i < times.GetArrayLength(); i++) AddPoint(points, Epoch(times[i]), values[i], now);
        return new(Number(current.GetProperty("temperature_2m")), code, day == 1, Epoch(current.GetProperty("time")), now,
            origin == WeatherOrigin.Ecmwf ? "Open-Meteo ECMWF" : "Open-Meteo",
            Number(current.GetProperty("apparent_temperature")), Number(current.GetProperty("relative_humidity_2m")),
            Number(current.GetProperty("wind_speed_10m")), sunrise, sunset, offset, points.ToArray());
    }

    // World Weather Online condition identifiers, as returned by wttr.in.
    // Keep a Chinese description where a WMO family is less specific.
    internal static (int Code, string? Condition) Translate(int code) => code switch
    {
        113 => (0, null), 116 => (1, null), 119 => (2, null), 122 => (3, null),
        125 => (5, "霾"), 128 => (6, "浮尘"), 131 => (7, "扬尘"),
        134 => (31, "尘暴"), 137 => (31, "沙尘暴"), 140 => (34, "强沙尘暴"),
        143 => (10, "轻雾"), 146 => (4, "烟"), 149 => (5, "烟霾"), 152 => (5, "烟雾"),
        155 => (5, "重度烟雾"), 158 or 161 => (6, "浮尘"),
        176 => (80, "局部阵雨"), 179 => (85, "局部阵雪"), 182 => (68, "局部雨夹雪"),
        185 => (56, "局部冻毛雨"), 200 => (95, "局部雷雨"), 227 => (38, "吹雪"),
        230 => (75, "暴风雪"), 248 => (45, null), 260 => (48, null),
        263 or 266 => (51, null), 281 => (56, null), 284 => (57, null),
        293 or 296 => (61, null), 299 or 302 => (63, null), 305 or 308 => (65, null),
        311 => (66, null), 314 => (67, null), 317 => (68, "小雨夹雪"), 320 => (69, "雨夹雪"),
        323 or 326 => (71, null), 329 or 332 => (73, null), 335 or 338 => (75, null),
        350 => (79, "冰粒"), 353 => (80, null), 356 => (81, null), 359 => (82, null),
        362 => (83, "阵性雨夹雪"), 365 => (84, "强阵性雨夹雪"),
        368 => (85, null), 371 => (86, null), 374 => (87, "阵性冰粒"), 377 => (88, "强阵性冰粒"),
        386 or 389 => (95, "雷雨"), 392 or 395 => (95, "雷雪"), _ => throw new FormatException()
    };

    private static TimeOnly Clock(string? value) => TimeOnly.ParseExact(value!,
        ["hh:mm tt", "h:mm tt", "HH:mm", "H:mm"], Invariant, DateTimeStyles.AllowWhiteSpaces);

    private static (long ObservedAt, int Offset, bool Estimated) Observation(JsonElement obs, JsonElement area, long now)
    {
        var utc = DateTimeOffset.FromUnixTimeMilliseconds(now);
        long? observed = null;
        if (obs.TryGetProperty("observation_time", out var utcTime) && !string.IsNullOrWhiteSpace(utcTime.GetString()))
        {
            var time = Clock(utcTime.GetString());
            observed = Unix(DateOnly.FromDateTime(utc.UtcDateTime), time, 0);
            if (observed > now + WeatherReading.Minute) observed -= 24 * Hour;
        }

        // The compact wttr response usually omits both offset and local date.
        // Never use the PC's timezone for a different configured location.
        int? offset = null;
        if (area.TryGetProperty("timezone", out var zones) && zones.ValueKind == JsonValueKind.Array
            && zones.GetArrayLength() > 0 && zones[0].TryGetProperty("offset", out var zone))
            offset = checked((int)Math.Round(Number(zone) * 3600));
        else if (area.TryGetProperty("country", out var countries) && countries.GetArrayLength() > 0
            && countries[0].GetProperty("value").GetString() is "China" or "Hong Kong" or "Macau" or "Taiwan")
            offset = 28800;

        bool estimated = true;
        if (obs.TryGetProperty("localObsDateTime", out var localObs) && !string.IsNullOrWhiteSpace(localObs.GetString()))
        {
            var local = DateTime.ParseExact(localObs.GetString()!,
                ["yyyy-MM-dd hh:mm tt", "yyyy-MM-dd h:mm tt", "yyyy-MM-dd HH:mm"], Invariant, DateTimeStyles.AllowWhiteSpaces);
            var wall = new DateTimeOffset(local, TimeSpan.Zero).ToUnixTimeMilliseconds();
            if (observed is { } utcMs) offset ??= checked((int)((wall - utcMs) / 1000));
            if (offset is null) throw new FormatException();
            var reported = wall - offset.Value * 1000L;
            // Use the explicit date when the two provider clocks agree.
            if (observed is not null && Math.Abs(reported - observed.Value) > WeatherReading.Minute)
                throw new FormatException();
            observed = reported;
            estimated = false;
        }
        if (observed is null || offset is null or < -43200 or > 50400 || offset % 900 != 0)
            throw new FormatException();
        return (observed.Value, offset.Value, estimated);
    }

    internal static WeatherReading? Wttr(JsonElement root, WeatherPlace place, long now)
    {
        var area = root.GetProperty("nearest_area")[0];
        if (!place.Near(Number(area.GetProperty("latitude")), Number(area.GetProperty("longitude")))) return null;
        var obs = root.GetProperty("current_condition")[0];
        var (observedAt, offset, estimated) = Observation(obs, area, now);
        var (code, condition) = Translate(Integer(obs.GetProperty("weatherCode")));
        var current = Local(now, offset);
        var today = DateOnly.FromDateTime(current.Date);
        var days = root.GetProperty("weather");
        if (days.GetArrayLength() is < 2 or > 4) return null;
        TimeOnly? rise = null, set = null;
        var points = new List<WeatherPoint>(13);
        foreach (var forecast in days.EnumerateArray())
        {
            var date = DateOnly.ParseExact(forecast.GetProperty("date").GetString()!, "yyyy-MM-dd", Invariant);
            if (date == today)
            {
                var sun = forecast.GetProperty("astronomy")[0];
                rise = Clock(sun.GetProperty("sunrise").GetString());
                set = Clock(sun.GetProperty("sunset").GetString());
            }
            var hourly = forecast.GetProperty("hourly");
            if (hourly.GetArrayLength() is < 1 or > 24) return null;
            foreach (var p in hourly.EnumerateArray())
            {
                int hhmm = Integer(p.GetProperty("time"));
                var time = new TimeOnly(hhmm / 100, hhmm % 100);
                AddPoint(points, Unix(date, time, offset), p.GetProperty("tempC"), now);
            }
        }
        if (rise is null || set is null || rise >= set) return null;
        var localTime = TimeOnly.FromDateTime(current.DateTime);
        return new(Number(obs.GetProperty("temp_C")), code, localTime >= rise && localTime < set, observedAt, now,
            "wttr.in", Number(obs.GetProperty("FeelsLikeC")), Number(obs.GetProperty("humidity")),
            Number(obs.GetProperty("windspeedKmph")), rise.Value.ToString("HH:mm", Invariant),
            set.Value.ToString("HH:mm", Invariant), offset, points.ToArray(), condition, estimated);
    }
}
