using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;
using Umbraco.Headless.SiteEditing;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Member sign-up, login, token refresh, logout, and profile. Accounts are Umbraco members, so the
/// backoffice Members section can approve, lock, and group them.
/// </summary>
[ApiController]
[Route("api/v1/auth")]
public sealed class MemberAuthController(
    IMemberManager memberManager,
    IMemberService memberService,
    MemberSessionStore sessions,
    MemberTokenService tokens,
    IOptions<MemberAuthOptions> options) : ControllerBase
{
    private const string RefreshCookie = "poc_refresh";

    public sealed record RegisterRequest(
        [Required, StringLength(100, MinimumLength = 2)] string Name,
        [Required, EmailAddress, StringLength(256)] string Email,
        [Required] string Password);

    public sealed record LoginRequest([Required, EmailAddress] string Email, [Required] string Password);

    public sealed record UpdateProfileRequest([Required, StringLength(100, MinimumLength = 2)] string Name);

    public sealed record ChangePasswordRequest([Required] string CurrentPassword, [Required] string NewPassword);

    public sealed record MemberDto(Guid Key, string Name, string Email, string[] Groups);

    public sealed record AuthResponse(string AccessToken, int ExpiresIn, MemberDto Member);

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var email = request.Email.Trim();
        if (await memberManager.FindByEmailAsync(email) is not null)
            return Problem(statusCode: StatusCodes.Status409Conflict, title: "An account with this email already exists.");

        var member = MemberIdentityUser.CreateNew(
            email, email, options.Value.MemberTypeAlias, isApproved: true, request.Name.Trim());
        IdentityResult created = await memberManager.CreateAsync(member, request.Password);
        if (!created.Succeeded)
            return IdentityProblem(created, nameof(request.Password));

        await memberManager.AddToRolesAsync(member, [options.Value.MemberGroup]);
        return await SignInAsync(member);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        MemberIdentityUser? member = await memberManager.FindByEmailAsync(request.Email.Trim());
        if (member is null || !member.IsApproved)
            return InvalidCredentials();

        if (await memberManager.IsLockedOutAsync(member))
            return Problem(statusCode: StatusCodes.Status423Locked, title: "Too many failed attempts. Try again later.");

        if (!await memberManager.CheckPasswordAsync(member, request.Password))
        {
            await memberManager.AccessFailedAsync(member);
            return InvalidCredentials();
        }

        await memberManager.ResetAccessFailedCountAsync(member);
        member.LastLoginDate = DateTime.Now;
        await memberManager.UpdateAsync(member);
        return await SignInAsync(member);
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh()
    {
        if (!Request.Cookies.TryGetValue(RefreshCookie, out var refreshToken)
            || sessions.Rotate(refreshToken) is not MemberSessionStore.Rotated rotated
            || await FindByKeyAsync(rotated.MemberKey) is not { IsApproved: true } member)
        {
            Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
            return Unauthorized();
        }

        SetRefreshCookie(rotated.RefreshToken);
        return Ok(await CreateResponseAsync(member, rotated.SessionId));
    }

    [HttpPost("logout")]
    public IActionResult Logout()
    {
        if (MemberSessionStore.SessionIdOf(Request.Cookies[RefreshCookie]) is { } sessionId)
            sessions.Revoke(sessionId, "logout");

        Response.Cookies.Delete(RefreshCookie, CookieOptions(DateTimeOffset.UnixEpoch));
        return NoContent();
    }

    [Authorize(AuthenticationSchemes = MemberAuthExtensions.Scheme)]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
        => await CurrentMemberAsync() is { } member ? Ok(await ToDtoAsync(member)) : Unauthorized();

    [Authorize(AuthenticationSchemes = MemberAuthExtensions.Scheme)]
    [HttpPut("me")]
    public async Task<IActionResult> UpdateProfile(UpdateProfileRequest request)
    {
        if (await CurrentMemberAsync() is not { } member)
            return Unauthorized();

        member.Name = request.Name.Trim();
        IdentityResult updated = await memberManager.UpdateAsync(member);
        return updated.Succeeded ? Ok(await ToDtoAsync(member)) : IdentityProblem(updated, nameof(request.Name));
    }

    [Authorize(AuthenticationSchemes = MemberAuthExtensions.Scheme)]
    [HttpPost("me/password")]
    public async Task<IActionResult> ChangePassword(ChangePasswordRequest request)
    {
        if (await CurrentMemberAsync() is not { } member)
            return Unauthorized();

        IdentityResult changed = await memberManager.ChangePasswordAsync(member, request.CurrentPassword, request.NewPassword);
        return changed.Succeeded ? NoContent() : IdentityProblem(changed, nameof(request.NewPassword));
    }

    private async Task<IActionResult> SignInAsync(MemberIdentityUser member)
    {
        if (options.Value.BootstrapAdmins.Contains(member.Email, StringComparer.OrdinalIgnoreCase)
            && !(await memberManager.GetRolesAsync(member)).Contains(SiteRoles.Admins))
            await memberManager.AddToRolesAsync(member, [SiteRoles.Admins]);

        var (sessionId, refreshToken) = sessions.Create(member.Key);
        SetRefreshCookie(refreshToken);
        return Ok(await CreateResponseAsync(member, sessionId));
    }

    private async Task<AuthResponse> CreateResponseAsync(MemberIdentityUser member, string sessionId)
    {
        MemberDto dto = await ToDtoAsync(member);
        var (token, expiresIn) = tokens.CreateAccessToken(member, dto.Groups, sessionId);
        return new AuthResponse(token, expiresIn, dto);
    }

    private async Task<MemberDto> ToDtoAsync(MemberIdentityUser member)
        => new(member.Key, member.Name ?? "", member.Email ?? "", (await memberManager.GetRolesAsync(member)).ToArray());

    private Task<MemberIdentityUser?> CurrentMemberAsync()
        => Guid.TryParse(User.FindFirst("sub")?.Value, out var key) ? FindByKeyAsync(key) : Task.FromResult<MemberIdentityUser?>(null);

    private async Task<MemberIdentityUser?> FindByKeyAsync(Guid key)
        => (await memberService.GetByKeysAsync([key])).FirstOrDefault() is { } member
            ? await memberManager.FindByNameAsync(member.Username)
            : null;

    private void SetRefreshCookie(string refreshToken)
        => Response.Cookies.Append(
            RefreshCookie, refreshToken, CookieOptions(DateTimeOffset.UtcNow.AddDays(options.Value.RefreshTokenDays)));

    private static CookieOptions CookieOptions(DateTimeOffset expires) => new()
    {
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = "/api/v1/auth",
        Expires = expires,
    };

    private ObjectResult InvalidCredentials()
        => Problem(statusCode: StatusCodes.Status401Unauthorized, title: "Email or password is incorrect.");

    private ActionResult IdentityProblem(IdentityResult result, string field)
    {
        foreach (IdentityError error in result.Errors)
            ModelState.AddModelError(field, error.Description);
        return ValidationProblem(ModelState);
    }
}
