using RidePlanner.Application.Features.RouteIntelligence.DTOs;

namespace RidePlanner.Application.Features.RouteIntelligence.Services;

public static class WeatherHazardClassifier
{
    public const double FreezingThresholdC = 0.0;
    public const int HeavyRainProbabilityThresholdPct = 70;
    public const double HeavyRainMillimetersThreshold = 15.0;
    public const double HighWindThresholdKmh = 40.0;

    public static IReadOnlyList<WeatherHazardCode> Classify(
        double? tempMinC,
        int? precipitationProbabilityPct,
        double? precipitationMm,
        double? maxWindSpeedKmh,
        int? weatherCode)
    {
        var hazards = new List<WeatherHazardCode>(4);

        if (tempMinC.HasValue && tempMinC.Value <= FreezingThresholdC)
        {
            hazards.Add(WeatherHazardCode.Freezing);
        }

        if ((precipitationProbabilityPct.HasValue && precipitationProbabilityPct.Value >= HeavyRainProbabilityThresholdPct) ||
            (precipitationMm.HasValue && precipitationMm.Value >= HeavyRainMillimetersThreshold))
        {
            hazards.Add(WeatherHazardCode.HeavyRain);
        }

        if (maxWindSpeedKmh.HasValue && maxWindSpeedKmh.Value >= HighWindThresholdKmh)
        {
            hazards.Add(WeatherHazardCode.HighWind);
        }

        if (weatherCode.HasValue && IsSnowFogOrStormCode(weatherCode.Value))
        {
            hazards.Add(WeatherHazardCode.SnowOrFog);
        }

        return hazards;
    }

    public static string? GetConditionLabel(int? weatherCode) => weatherCode switch
    {
        null => null,
        0 => "Clear",
        1 => "Mainly clear",
        2 => "Partly cloudy",
        3 => "Overcast",
        45 or 48 => "Fog",
        51 or 53 or 55 => "Drizzle",
        56 or 57 => "Freezing drizzle",
        61 => "Light rain",
        63 => "Moderate rain",
        65 => "Heavy rain",
        66 or 67 => "Freezing rain",
        71 => "Light snow",
        73 => "Moderate snow",
        75 => "Heavy snow",
        77 => "Snow grains",
        80 or 81 or 82 => "Rain showers",
        85 or 86 => "Snow showers",
        95 => "Thunderstorm",
        96 or 99 => "Thunderstorm with hail",
        _ => "Mixed conditions"
    };

    public static int? CalculateDaylightMinutes(string? sunriseIso, string? sunsetIso)
    {
        if (string.IsNullOrWhiteSpace(sunriseIso) || string.IsNullOrWhiteSpace(sunsetIso))
        {
            return null;
        }

        if (!DateTime.TryParse(sunriseIso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var sunrise) ||
            !DateTime.TryParse(sunsetIso, null, System.Globalization.DateTimeStyles.RoundtripKind, out var sunset))
        {
            return null;
        }

        var minutes = (int)Math.Round((sunset - sunrise).TotalMinutes);
        return minutes >= 0 && minutes <= 24 * 60 ? minutes : null;
    }

    private static bool IsSnowFogOrStormCode(int code) =>
        code is 45 or 48 or 56 or 57 or 66 or 67 or (>= 71 and <= 77) or 85 or 86 or 95 or 96 or 99;
}
