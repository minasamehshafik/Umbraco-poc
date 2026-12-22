using System.Globalization;
using OpenIddict.Abstractions;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;

namespace Umbraco.Headless.Composers;

/// <summary>
/// Registers the public OAuth client Umbra-Front uses to sign in with an existing backoffice user.
/// The backoffice UI can only create client-credentials API users, which cannot run an interactive login.
/// </summary>
public sealed class UmbraFrontOAuthComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, RegisterUmbraFrontClientHandler>();
    }
}

public sealed class RegisterUmbraFrontClientHandler : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguration _configuration;
    private readonly ILogger<RegisterUmbraFrontClientHandler> _logger;

    public RegisterUmbraFrontClientHandler(
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration,
        ILogger<RegisterUmbraFrontClientHandler> logger)
    {
        _scopeFactory = scopeFactory;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        try
        {
            await RegisterClientAsync(cancellationToken);
        }
        catch (Exception exception)
        {
            _logger.LogError(exception, "Umbra-Front OAuth client could not be registered.");
        }
    }

    private async Task RegisterClientAsync(CancellationToken cancellationToken)
    {
        var section = _configuration.GetSection("UmbraFront:OAuth");
        var clientId = section["ClientId"];
        if (string.IsNullOrWhiteSpace(clientId))
        {
            clientId = "umbra-front";
        }

        var configuredUris = section.GetSection("RedirectUris").Get<string[]>();
        var redirectValues = configuredUris is { Length: > 0 }
            ? configuredUris
            : ["http://localhost:4200/admin/oauth/callback", "http://localhost:4201/admin/oauth/callback"];

        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = clientId,
            ClientType = OpenIddictConstants.ClientTypes.Public,
            ConsentType = OpenIddictConstants.ConsentTypes.Implicit,
            DisplayName = "Umbra Front",
            Permissions =
            {
                OpenIddictConstants.Permissions.Endpoints.Authorization,
                OpenIddictConstants.Permissions.Endpoints.Token,
                OpenIddictConstants.Permissions.Endpoints.Revocation,
                OpenIddictConstants.Permissions.GrantTypes.AuthorizationCode,
                OpenIddictConstants.Permissions.GrantTypes.RefreshToken,
                OpenIddictConstants.Permissions.ResponseTypes.Code,
                OpenIddictConstants.Permissions.Prefixes.Scope + OpenIddictConstants.Scopes.OfflineAccess,
            },
            Requirements =
            {
                OpenIddictConstants.Requirements.Features.ProofKeyForCodeExchange,
            },
            Settings =
            {
                [OpenIddictConstants.Settings.TokenLifetimes.AccessToken] =
                    TimeSpan.FromHours(1).ToString("c", CultureInfo.InvariantCulture),
                [OpenIddictConstants.Settings.TokenLifetimes.RefreshToken] =
                    TimeSpan.FromHours(8).ToString("c", CultureInfo.InvariantCulture),
            },
        };

        foreach (var value in redirectValues)
        {
            if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
                && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp))
            {
                descriptor.RedirectUris.Add(uri);
            }
            else
            {
                _logger.LogWarning("Skipping invalid Umbra-Front redirect URI {RedirectUri}.", value);
            }
        }

        if (descriptor.RedirectUris.Count == 0)
        {
            _logger.LogError("Umbra-Front OAuth client was not registered because no redirect URI is valid.");
            return;
        }

        await using var scope = _scopeFactory.CreateAsyncScope();
        var applications = scope.ServiceProvider.GetRequiredService<IOpenIddictApplicationManager>();
        var existing = await applications.FindByClientIdAsync(clientId, cancellationToken);
        if (existing is null)
        {
            await applications.CreateAsync(descriptor, cancellationToken);
        }
        else
        {
            await applications.UpdateAsync(existing, descriptor, cancellationToken);
        }

        _logger.LogInformation(
            "Umbra-Front OAuth client {ClientId} is registered for {RedirectUris}.",
            clientId,
            string.Join(", ", descriptor.RedirectUris));
    }
}
