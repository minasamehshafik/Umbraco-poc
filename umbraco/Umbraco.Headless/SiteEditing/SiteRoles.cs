using Umbraco.Headless.MemberAuth;

namespace Umbraco.Headless.SiteEditing;

/// <summary>
/// Member groups that unlock the site desk. Writers can open it. Editors and Admins can change
/// members-only protection and publish. Admins can assign those roles. The API enforces the roles.
/// </summary>
public static class SiteRoles
{
    public const string Writers = "Writers";
    public const string Editors = "Editors";
    public const string Admins = "Admins";

    public static readonly string[] Assignable = [Writers, Editors, Admins];

    public const string CanWrite = "SiteCanWrite";
    public const string CanPublish = "SiteCanPublish";
    public const string CanManageMembers = "SiteCanManageMembers";

    public static IServiceCollection AddSiteEditing(this IServiceCollection services)
    {
        services.AddAuthorization(options =>
        {
            options.AddPolicy(CanWrite, policy => policy
                .AddAuthenticationSchemes(MemberAuthExtensions.Scheme)
                .RequireRole(Writers, Editors, Admins));
            options.AddPolicy(CanPublish, policy => policy
                .AddAuthenticationSchemes(MemberAuthExtensions.Scheme)
                .RequireRole(Editors, Admins));
            options.AddPolicy(CanManageMembers, policy => policy
                .AddAuthenticationSchemes(MemberAuthExtensions.Scheme)
                .RequireRole(Admins));
        });
        return services;
    }
}
