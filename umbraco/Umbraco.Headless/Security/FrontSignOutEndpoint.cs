using Microsoft.AspNetCore.Authentication;
using Umbraco.Cms.Core;

namespace Umbraco.Headless.Security;

/// <summary>
/// Clears the backoffice cookie and returns to the Angular app.
/// Umbraco only allows its own host on the OpenIddict sign-out redirect, so this route does the hand-off.
/// </summary>
public static class FrontSignOutEndpoint
{
    public static void MapFrontSignOut(this WebApplication app)
    {
        app.MapGet("/umbraco/front-sign-out", async (
            string? returnUrl,
            HttpContext httpContext,
            IConfiguration configuration) =>
        {
            if (!IsAllowedReturnUrl(returnUrl, configuration))
            {
                return Results.BadRequest();
            }

            await httpContext.SignOutAsync(Constants.Security.BackOfficeAuthenticationType);
            return Results.Redirect(returnUrl!);
        }).AllowAnonymous();
    }

    /// <summary>
    /// Only the public home page and the sign-in continuation page on a configured front-end origin.
    /// </summary>
    private static bool IsAllowedReturnUrl(string? returnUrl, IConfiguration configuration)
    {
        if (!Uri.TryCreate(returnUrl, UriKind.Absolute, out Uri? uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment))
        {
            return false;
        }

        if (uri.AbsolutePath is not ("/" or "/admin/oauth/continue"))
        {
            return false;
        }

        string[]? redirectUris = configuration.GetSection("UmbraFront:OAuth:RedirectUris").Get<string[]>();
        if (redirectUris is not { Length: > 0 })
        {
            redirectUris = ["http://localhost:4200/admin/oauth/callback", "http://localhost:4201/admin/oauth/callback"];
        }

        string authority = uri.GetLeftPart(UriPartial.Authority);
        foreach (string value in redirectUris)
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out Uri? allowed)
                && string.Equals(allowed.GetLeftPart(UriPartial.Authority), authority, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
