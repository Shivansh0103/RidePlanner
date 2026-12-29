namespace RidePlanner.Api.Common;

public static class RateLimitPolicies
{
    public const string Login = "LoginRateLimit";
    public const string Register = "RegisterRateLimit";
    public const string ForgotPassword = "ForgotPasswordRateLimit";
    public const string ResetPassword = "ResetPasswordRateLimit";
    public const string ExternalLink = "ExternalLinkRateLimit";
    public const string TokenRefresh = "TokenRefreshRateLimit";
    public const string ExternalOAuth = "ExternalOAuthRateLimit";
    public const string CopilotGenerate = "CopilotGenerateRateLimit";
    public const string CopilotRefine = "CopilotRefineRateLimit";
    public const string CopilotDiscuss = "CopilotDiscussRateLimit";
    public const string PlacePhoto = "PlacePhotoRateLimit";
}
