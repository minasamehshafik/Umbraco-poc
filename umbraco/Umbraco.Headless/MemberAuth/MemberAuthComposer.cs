using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;
using Umbraco.Headless.Configuration;
using Umbraco.Headless.Media;
using Umbraco.Headless.SiteEditing;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Wires member auth into Umbraco. Client credentials must be enabled with no client id, so protected
/// content stays in the Delivery API index, while that unused endpoint cannot issue tokens.
/// </summary>
public sealed class MemberAuthComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        builder.Services.AddUnique<IRequestMemberAccessService, JwtRequestMemberAccessService>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, EnsureMemberGroup>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, NewsMembersOnlySeed>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, NewsImageSeed>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, MediaLibraryOrganizer>();
        builder.AddNotificationAsyncHandler<UmbracoApplicationStartedNotification, RebuildIndexForMemberAuth>();
    }
}

/// <summary>Creates Members, Writers, Editors, and Admins. uSync does not sync member groups.</summary>
public sealed class EnsureMemberGroup(
    IRuntimeState runtimeState,
    IMemberGroupService memberGroupService,
    IOptions<MemberAuthOptions> options,
    ILogger<EnsureMemberGroup> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run)
            return;

        foreach (var name in new[] { options.Value.MemberGroup }.Concat(SiteRoles.Assignable))
        {
            if (await memberGroupService.GetByNameAsync(name) is not null)
                continue;

            var created = await memberGroupService.CreateAsync(new MemberGroup { Name = name });
            logger.LogInformation("Created member group {Name}: {Status}", name, created.Status);
        }
    }
}

/// <summary>
/// Protects up to two published news items for the Members group, once per database, and always leaves
/// at least one story public. A marker stops a later editor change from being overwritten.
/// </summary>
public sealed class NewsMembersOnlySeed(
    IRuntimeState runtimeState,
    IKeyValueService keyValues,
    IContentService contentService,
    IPublicAccessService publicAccessService,
    IOptions<MemberAuthOptions> memberAuth,
    IOptions<NewsSettings> newsSettings,
    IJsonSerializer jsonSerializer,
    ILogger<NewsMembersOnlySeed> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private const string Marker = "memberauth:seed:news-protection:v2";

    public async Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || keyValues.GetValue(Marker) is not null)
            return;

        Guid parentKey = newsSettings.Value.ParentKey;
        if (parentKey == Guid.Empty || contentService.GetById(parentKey) is not { } parent)
            return;

        IContent? home = contentService.GetRootContent().FirstOrDefault(content => content.ContentType.Alias == "homePage");
        if (home is null)
            return;

        EnsureDemoStories(parent);

        List<IContent> stories = contentService
            .GetPagedChildren(parent.Id, 0, 200, out _, null, null, null, false)
            .Where(content => content.ContentType.Alias == "newsItem" && !content.Trashed && content.Published)
            .OrderBy(content => content.CreateDate)
            .ToList();

        if (stories.Count < 2)
            return;

        var group = memberAuth.Value.MemberGroup;
        foreach (IContent story in stories.Take(Math.Min(2, stories.Count - 1)))
        {
            if (publicAccessService.IsProtected(story).Success)
                continue;

            var result = await publicAccessService.CreateAsync(new PublicAccessEntrySlim
            {
                ContentId = story.Key,
                MemberGroupNames = [group],
                MemberUserNames = [],
                LoginPageId = home.Key,
                ErrorPageId = home.Key,
            });
            logger.LogInformation("Made {Name} members-only: {Status}", story.Name, result.Status);
        }

        keyValues.SetValue(Marker, DateTime.UtcNow.ToString("O"));
    }

    /// <summary>
    /// The site shipped with a single story, which cannot show both a public card and a locked card.
    /// Add a few published siblings once, copying the existing image so the cards are not empty.
    /// </summary>
    private void EnsureDemoStories(IContent parent)
    {
        var existing = contentService
            .GetPagedChildren(parent.Id, 0, 200, out _, null, null, null, false)
            .Where(content => content.ContentType.Alias == "newsItem" && !content.Trashed)
            .ToList();

        var image = existing.Select(content => content.GetValue<string>("featuredImage")).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value));
        (string Name, string Title, string Summary, string Body)[] drafts =
        [
            ("River ferry", "The evening ferry is running again", "A short note on the restored river crossing and what riders should expect this week.", "The evening ferry is back on the water. Riders can board from the north jetty, and the last crossing leaves at dusk."),
            ("Workshop notes", "What the editors changed in the model", "A plain account of the fields editors asked for, and the ones that stayed in the backoffice.", "The news model stayed small on purpose: a title, a summary, a date, one image, and the body. Members-only is a separate access rule, not a field."),
            ("Reading room", "A quieter hour for members", "Members get the longer piece. Everyone else can still see the title.", "This story is published for members. The listing may show its title, and the body stays behind the member sign-in."),
        ];

        foreach (var draft in drafts)
        {
            IContent? item = existing.FirstOrDefault(content => string.Equals(content.Name, draft.Name, StringComparison.OrdinalIgnoreCase));
            var created = item is null;
            if (created && existing.Count >= 4)
                continue;

            item ??= contentService.Create(draft.Name, parent, "newsItem");
            item.SetValue("newsTitle", draft.Title);
            item.SetValue("newsSummary", draft.Summary);
            item.SetValue("newsContent", RichTextPropertyEditorHelper.SerializeRichTextEditorValue(
                new RichTextEditorValue { Markup = $"<p>{draft.Body}</p>", Blocks = null },
                jsonSerializer));
            item.SetValue("publishedDate", DateTime.Today.AddDays(-existing.Count));
            if (image is not null && created)
                item.SetValue("featuredImage", image);

            if (!contentService.Save(item).Success)
                continue;

            var published = contentService.Publish(item, ["*"]);
            logger.LogInformation("Published demo story {Name}: {Result}", item.Name, published.Result);
            if (created)
                existing.Add(item);
        }
    }
}
