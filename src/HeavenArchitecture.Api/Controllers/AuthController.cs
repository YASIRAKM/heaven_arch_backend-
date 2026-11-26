using System.Security.Claims;
using HeavenArchitecture.Api.Security;
using HeavenArchitecture.Application.Common;
using HeavenArchitecture.Application.Features.Auth;
using HeavenArchitecture.Domain.Exceptions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace HeavenArchitecture.Api.Controllers;

[ApiController]
[Route("api/v1/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly GoogleAuthSettings _google;

    public AuthController(AuthService auth, GoogleAuthSettings google)
    {
        _auth = auth;
        _google = google;
    }

    /// <summary>Creates a business and its owner account, returning tokens.</summary>
    [HttpPost("register")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status201Created)]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
        => StatusCode(StatusCodes.Status201Created, ApiResponse.Ok(await _auth.RegisterAsync(request, ct)));

    [HttpPost("login")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _auth.LoginAsync(request, ct)));

    /// <summary>Rotates the refresh token and returns a new access token.</summary>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(ApiResponse<AuthResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _auth.RefreshAsync(request, ct)));

    /// <summary>Revokes the given refresh token, or all of the caller's tokens when none is supplied.</summary>
    [HttpPost("logout")]
    [Authorize]
    public async Task<IActionResult> Logout(LogoutRequest? request, CancellationToken ct)
    {
        await _auth.LogoutAsync(request ?? new LogoutRequest(null), ct);
        return NoContent();
    }

    [HttpGet("me")]
    [Authorize]
    [ProducesResponseType(typeof(ApiResponse<MeResponse>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Me(CancellationToken ct) => Ok(ApiResponse.Ok(await _auth.MeAsync(ct)));

    /// <summary>Issues tokens for another business the caller belongs to.</summary>
    [HttpPost("switch-business")]
    [Authorize]
    public async Task<IActionResult> SwitchBusiness(SwitchBusinessRequest request, CancellationToken ct)
        => Ok(ApiResponse.Ok(await _auth.SwitchBusinessAsync(request, ct)));

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request, CancellationToken ct)
    {
        await _auth.ChangePasswordAsync(request, ct);
        return NoContent();
    }

    /// <summary>Always returns 202 so account existence is not revealed. The reset code is delivered out of band.</summary>
    [HttpPost("forgot-password")]
    [AllowAnonymous]
    [EnableRateLimiting("password")]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordRequest request, CancellationToken ct)
    {
        await _auth.ForgotPasswordAsync(request, ct);
        return Accepted(ApiResponse.Ok(new { message = "If the account exists, a reset code has been sent." }));
    }

    [HttpPost("reset-password")]
    [AllowAnonymous]
    [EnableRateLimiting("password")]
    public async Task<IActionResult> ResetPassword(ResetPasswordRequest request, CancellationToken ct)
    {
        await _auth.ResetPasswordAsync(request, ct);
        return NoContent();
    }

    // ---------- Google OAuth ----------

    /// <summary>
    /// Starts Google sign-in (browser redirect). Optional returnUrl must be listed in Authentication:Google:AllowedReturnUrls;
    /// tokens are then delivered in the URL fragment, otherwise /complete returns them as JSON.
    /// Returns 400 GOOGLE_NOT_CONFIGURED until ClientId/ClientSecret are set.
    /// </summary>
    [HttpGet("google/start")]
    [AllowAnonymous]
    [EnableRateLimiting("auth")]
    public IActionResult GoogleStart([FromQuery] string? returnUrl, [FromQuery] string? deviceId)
    {
        EnsureGoogle();
        if (!string.IsNullOrEmpty(returnUrl) && !_google.AllowedReturnUrls.Contains(returnUrl, StringComparer.OrdinalIgnoreCase))
            throw new ValidationException("returnUrl", "This returnUrl is not allowed.");
        var complete = Url.Action(nameof(GoogleComplete), new { returnUrl, deviceId }) ?? "/api/v1/auth/google/complete";
        return Challenge(new AuthenticationProperties { RedirectUri = complete }, "Google");
    }

    /// <summary>
    /// Google redirects to /api/v1/auth/google/callback (handled by the authentication middleware, which validates state),
    /// then here. Exchanges the verified Google identity for WorkLedger tokens. Only existing members can sign in.
    /// </summary>
    [HttpGet("google/complete")]
    [AllowAnonymous]
    [ApiExplorerSettings(IgnoreApi = false)]
    public async Task<IActionResult> GoogleComplete([FromQuery] string? returnUrl, [FromQuery] string? deviceId, CancellationToken ct)
    {
        EnsureGoogle();
        var result = await HttpContext.AuthenticateAsync(GoogleAuthSettings.ExternalScheme);
        if (!result.Succeeded || result.Principal is null) throw new UnauthenticatedException("Google sign-in did not complete. Start again.");
        await HttpContext.SignOutAsync(GoogleAuthSettings.ExternalScheme);

        var p = result.Principal;
        var subject = p.FindFirstValue(ClaimTypes.NameIdentifier) ?? throw new UnauthenticatedException("Google did not return an account id.");
        var email = p.FindFirstValue(ClaimTypes.Email) ?? throw new UnauthenticatedException("Google did not return an email address.");
        // The Google handler only issues an email claim for the account's verified primary address.
        var tokens = await _auth.ExternalLoginAsync("Google", subject, email, emailVerified: true, p.FindFirstValue(ClaimTypes.Name), deviceId, ct);

        if (!string.IsNullOrEmpty(returnUrl) && _google.AllowedReturnUrls.Contains(returnUrl, StringComparer.OrdinalIgnoreCase))
            return Redirect($"{returnUrl}#accessToken={Uri.EscapeDataString(tokens.AccessToken)}&refreshToken={Uri.EscapeDataString(tokens.RefreshToken)}&expiresIn={tokens.ExpiresInSeconds}");
        return Ok(ApiResponse.Ok(tokens));
    }

    private void EnsureGoogle()
    {
        if (!_google.IsConfigured) throw new GoogleNotConfiguredException();
    }
}

/// <summary>Raised when Google sign-in is requested but no OAuth client is configured.</summary>
public sealed class GoogleNotConfiguredException : DomainException
{
    public GoogleNotConfiguredException()
        : base("GOOGLE_NOT_CONFIGURED", "Google sign-in is not configured. Set Authentication:Google:ClientId and ClientSecret.") { }
}
