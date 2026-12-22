using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Models.DeliveryApi;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Tells the Delivery API who the current member is, from the member JWT. Content protected with
/// Restrict Public Access is hidden from queries and refused on a direct request unless the token's
/// groups grant access.
/// </summary>
public sealed class JwtRequestMemberAccessService(IHttpContextAccessor httpContextAccessor, IPublicAccessService publicAccessService)
    : IRequestMemberAccessService
{
    public async Task<ProtectedAccess> MemberAccessAsync()
    {
        ClaimsPrincipal? member = await AuthenticateAsync();
        return member is null || !Guid.TryParse(member.FindFirst("sub")?.Value, out var memberKey)
            ? ProtectedAccess.None
            : new ProtectedAccess(memberKey, Roles(member));
    }

    public async Task<PublicAccessStatus> MemberHasAccessToAsync(IPublishedContent content)
    {
        var protection = publicAccessService.IsProtected(content.Path);
        if (!protection.Success || protection.Result is null)
            return PublicAccessStatus.AccessAccepted;

        ClaimsPrincipal? member = await AuthenticateAsync();
        if (member is null)
            return PublicAccessStatus.NotLoggedIn;

        var roles = Roles(member);
        var username = member.FindFirst("email")?.Value;
        var allowed = protection.Result.Rules.Any(rule =>
            (rule.RuleType == Constants.Conventions.PublicAccess.MemberRoleRuleType && roles.Contains(rule.RuleValue))
            || (rule.RuleType == Constants.Conventions.PublicAccess.MemberUsernameRuleType
                && string.Equals(rule.RuleValue, username, StringComparison.OrdinalIgnoreCase)));

        return allowed ? PublicAccessStatus.AccessAccepted : PublicAccessStatus.AccessDenied;
    }

    private static string[] Roles(ClaimsPrincipal member)
        => member.FindAll(MemberTokenService.RoleClaim).Select(claim => claim.Value).ToArray();

    private async Task<ClaimsPrincipal?> AuthenticateAsync()
    {
        HttpContext? context = httpContextAccessor.HttpContext;
        if (context is null)
            return null;

        AuthenticateResult result = await context.AuthenticateAsync(MemberAuthExtensions.Scheme);
        return result.Succeeded ? result.Principal : null;
    }
}
