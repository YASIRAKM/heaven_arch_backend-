namespace HeavenArchitecture.Api.Security;

/// <summary>
/// Google sign-in settings (Authentication:Google). Leave ClientId/ClientSecret empty to keep Google sign-in disabled;
/// the endpoints then return 400 GOOGLE_NOT_CONFIGURED. Store the secret in user-secrets or the environment.
/// </summary>
public sealed class GoogleAuthSettings
{
    public const string SectionName = "Authentication:Google";
    public const string ExternalScheme = "External";

    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    /// <summary>Client URLs allowed as returnUrl after sign-in (tokens are appended in the URL fragment). Empty = JSON response only.</summary>
    public string[] AllowedReturnUrls { get; set; } = Array.Empty<string>();

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ClientId) && !string.IsNullOrWhiteSpace(ClientSecret);
}
