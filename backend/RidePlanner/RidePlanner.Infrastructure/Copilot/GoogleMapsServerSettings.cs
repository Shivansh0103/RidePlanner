namespace RidePlanner.Infrastructure.Copilot;

public sealed class GoogleMapsServerSettings
{
    public const string SectionName = "GoogleMapsServer";

    public string ApiKey { get; set; } = string.Empty;

    public string PlacesBaseUrl { get; set; } = "https://places.googleapis.com";

    public string RoutesBaseUrl { get; set; } = "https://routes.googleapis.com";

    public int PerRequestTimeoutSeconds { get; set; } = 5;

    public int CacheTtlMinutes { get; set; } = 15;

    public int MaxCandidates { get; set; } = 3;

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);
}
