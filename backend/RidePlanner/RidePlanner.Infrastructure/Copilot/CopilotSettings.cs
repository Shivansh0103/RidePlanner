namespace RidePlanner.Infrastructure.Copilot;

public sealed class CopilotSettings
{
    public const string SectionName = "Copilot";

    public bool Enabled { get; set; } = false;

    public string Provider { get; set; } = "Gemini";

    public GeminiSettings Gemini { get; set; } = new();

    public bool IsGeminiConfiguredAndEnabled =>
        Enabled &&
        string.Equals(Provider, "Gemini", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(Gemini.ApiKey);
}

public sealed class GeminiSettings
{
    public string ApiKey { get; set; } = string.Empty;

    public string Model { get; set; } = "gemini-3.8-flash";

    public string? GenerateModel { get; set; } = null;

    public string? FallbackModel { get; set; } = "gemini-3.6-flash";

    public List<string> FallbackModels { get; set; } = ["gemini-3.5-flash-lite"];

    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com";

    public string InteractionsPath { get; set; } = "/v1beta/interactions";

    public int MaxOutputTokens { get; set; } = 4096;

    public string? ThinkingLevel { get; set; } = "low";

    public int PerAttemptTimeoutSeconds { get; set; } = 25;

    public int TotalTimeoutSeconds { get; set; } = 50;

    public int RefineTotalTimeoutSeconds { get; set; } = 45;

    public int DiscussTotalTimeoutSeconds { get; set; } = 40;

    public int MaxRetries { get; set; } = 2;

    public int BaseRetryDelayMs { get; set; } = 500;

    public int ModelCooldownSeconds { get; set; } = 60;

    public int ModelCooldownFailureThreshold { get; set; } = 2;

    public double? Temperature { get; set; } = null;
}
