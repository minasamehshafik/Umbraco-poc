using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Infrastructure.Examine;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Rebuilds DeliveryApiContentIndex once after member authorization is switched on. Entries indexed
/// before that lack protection fields, so the Delivery API would hide every page. Bump the marker
/// if the index schema changes again.
/// </summary>
public sealed class RebuildIndexForMemberAuth(
    IRuntimeState runtimeState,
    IKeyValueService keyValues,
    IIndexRebuilder indexRebuilder,
    ILogger<RebuildIndexForMemberAuth> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private const string Marker = "memberauth:index-rebuilt:v2";

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || keyValues.GetValue(Marker) is not null)
            return;

        logger.LogInformation("Rebuilding {Index} once for member authorization", Constants.UmbracoIndexes.DeliveryApiContentIndexName);
        await indexRebuilder.RebuildIndexAsync(Constants.UmbracoIndexes.DeliveryApiContentIndexName, TimeSpan.Zero);
        keyValues.SetValue(Marker, DateTime.UtcNow.ToString("O"));
    }
}
