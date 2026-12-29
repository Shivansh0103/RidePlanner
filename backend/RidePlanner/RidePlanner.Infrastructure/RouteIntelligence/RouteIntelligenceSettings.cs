namespace RidePlanner.Infrastructure.RouteIntelligence;

public sealed class RouteIntelligenceSettings
{
    public const string SectionName = "RouteIntelligence";

    public WeatherSettings Weather { get; set; } = new();

    public ElevationSettings Elevation { get; set; } = new();

    public PlacePhotosSettings PlacePhotos { get; set; } = new();
}

public sealed class WeatherSettings
{
    public bool Enabled { get; set; } = true;

    public string ForecastBaseUrl { get; set; } = "https://api.open-meteo.com/v1";

    public string ArchiveBaseUrl { get; set; } = "https://archive-api.open-meteo.com/v1";

    public int TimeoutSeconds { get; set; } = 8;

    public int ForecastCacheMinutes { get; set; } = 60;

    public int ArchiveCacheMinutes { get; set; } = 1440;

    public int MaxForecastDaysAhead { get; set; } = 15;
}

public sealed class ElevationSettings
{
    public bool Enabled { get; set; } = true;

    public string BaseUrl { get; set; } = "https://api.open-meteo.com/v1";

    public int TimeoutSeconds { get; set; } = 8;

    public int MaxSamplePoints { get; set; } = 100;

    public int CacheMinutes { get; set; } = 1440;
}

public sealed class PlacePhotosSettings
{
    public bool Enabled { get; set; } = true;

    public int CacheMinutes { get; set; } = 360;

    public int MaxCachedEntries { get; set; } = 150;

    public int DefaultMaxWidthPx { get; set; } = 640;
}
