using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;
using Umbraco.Headless.Configuration;

namespace Umbraco.Headless.Media;

/// <summary>
/// Imports the site and news photos into Site and News folders once, then gives each
/// news story its own image when several stories still share a single file.
/// </summary>
public sealed class NewsImageSeed(
    IRuntimeState runtimeState,
    IKeyValueService keyValues,
    IContentService contentService,
    IMediaService mediaService,
    IWebHostEnvironment hostEnvironment,
    MediaFileManager mediaFileManager,
    MediaUrlGeneratorCollection mediaUrlGenerators,
    IShortStringHelper shortStringHelper,
    IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
    IJsonSerializer jsonSerializer,
    IOptions<NewsSettings> newsSettings,
    ILogger<NewsImageSeed> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private const string Marker = "media:seed:news-images:v1";

    /// <summary>Folder, media name, and path under SeedMedia.</summary>
    private static readonly (string Folder, string Name, string RelativePath)[] Catalog =
    [
        ("Site", "Typewriter with news sheet", "site/typewriter-with-news-sheet.jpg"),
        ("News", "Audience taking notes", "news/audience-taking-notes.jpg"),
        ("News", "Offset printing press", "news/offset-printing-press.jpg"),
        ("News", "Wooden dock on a calm lake", "news/wooden-dock-on-calm-lake.jpg"),
        ("News", "Library reading room", "news/library-reading-room.jpg"),
        ("News", "Editors reviewing a layout", "news/editors-reviewing-layout.jpg"),
        ("News", "City avenue with taxis", "news/city-avenue-with-taxis.jpg"),
    ];

    /// <summary>Story name to the photo that should illustrate it.</summary>
    private static readonly Dictionary<string, string> Preferred = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Business News"] = "Audience taking notes",
        ["River ferry"] = "Wooden dock on a calm lake",
        ["Reading room"] = "Library reading room",
        ["Workshop notes"] = "Editors reviewing a layout",
    };

    public Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || keyValues.GetValue(Marker) is not null)
            return Task.CompletedTask;

        var directory = Path.Combine(hostEnvironment.ContentRootPath, "SeedMedia");
        if (!Directory.Exists(directory))
        {
            logger.LogWarning("News image seed folder {Directory} was not found", directory);
            return Task.CompletedTask;
        }

        Dictionary<string, IMedia> images = EnsureImages(directory);
        if (images.Count == 0)
            return Task.CompletedTask;

        Guid parentKey = newsSettings.Value.ParentKey;
        if (parentKey == Guid.Empty || contentService.GetById(parentKey) is not { } parent)
            return Task.CompletedTask;

        List<IContent> stories = contentService
            .GetPagedChildren(parent.Id, 0, 200, out _, null, null, null, false)
            .Where(content => content.ContentType.Alias == "newsItem" && !content.Trashed)
            .OrderBy(content => content.CreateDate)
            .ToList();

        if (stories.Count == 0)
            return Task.CompletedTask;

        var used = new HashSet<Guid>();
        foreach (IContent story in stories)
        {
            IMedia? wanted = ChooseImage(story, images, used);
            if (wanted is null)
                continue;

            Guid? current = ReadMediaKey(story);
            used.Add(wanted.Key);
            if (current == wanted.Key)
                continue;

            story.SetValue("featuredImage", SerializeMediaPicker(wanted));
            if (!contentService.Save(story).Success)
            {
                logger.LogWarning("Could not save a featured image on {Name}", story.Name);
                continue;
            }

            if (!story.Published)
                continue;

            var published = contentService.Publish(story, ["*"]);
            logger.LogInformation("Set featured image on {Name} to {Image}: {Result}", story.Name, wanted.Name, published.Result);
        }

        keyValues.SetValue(Marker, DateTime.UtcNow.ToString("O"));
        return Task.CompletedTask;
    }

    /// <summary>
    /// Returns the image to write, or null when the story should keep the picture it already has.
    /// A null return still records that picture as taken, so the next story does not reuse it.
    /// </summary>
    private IMedia? ChooseImage(IContent story, Dictionary<string, IMedia> images, HashSet<Guid> used)
    {
        if (Preferred.TryGetValue(story.Name ?? "", out var preferredName)
            && images.TryGetValue(preferredName, out IMedia? preferred)
            && !used.Contains(preferred.Key))
        {
            return preferred;
        }

        Guid? current = ReadMediaKey(story);
        if (current is { } existing && used.Add(existing))
            return null;

        return images.Values.FirstOrDefault(image => !used.Contains(image.Key));
    }

    private IMedia EnsureFolder(string name)
    {
        IMedia? existing = FindChild(Constants.System.Root, name);
        if (existing is not null)
            return existing;

        IMedia folder = mediaService.CreateMedia(name, Constants.System.Root, Constants.Conventions.MediaTypes.Folder);
        mediaService.Save(folder);
        logger.LogInformation("Created media folder {Name}", name);
        return folder;
    }

    private Dictionary<string, IMedia> EnsureImages(string directory)
    {
        var images = new Dictionary<string, IMedia>(StringComparer.OrdinalIgnoreCase);
        var folders = new Dictionary<string, IMedia>(StringComparer.OrdinalIgnoreCase);
        foreach ((string folderName, string name, string relativePath) in Catalog)
        {
            if (!folders.TryGetValue(folderName, out IMedia? folder))
            {
                folder = EnsureFolder(folderName);
                folders[folderName] = folder;
            }

            IMedia? media = FindChild(folder.Id, name);
            if (media is null)
            {
                var path = Path.Combine(directory, relativePath.Replace('/', Path.DirectorySeparatorChar));
                if (!System.IO.File.Exists(path))
                {
                    logger.LogWarning("Seed image {File} is missing", relativePath);
                    continue;
                }

                media = mediaService.CreateMedia(name, folder, Constants.Conventions.MediaTypes.Image);
                using (FileStream stream = System.IO.File.OpenRead(path))
                {
                    media.SetValue(
                        mediaFileManager,
                        mediaUrlGenerators,
                        shortStringHelper,
                        contentTypeBaseServiceProvider,
                        Constants.Conventions.Media.File,
                        Path.GetFileName(relativePath),
                        stream);
                }

                if (!mediaService.Save(media).Success)
                {
                    logger.LogWarning("Could not save media {Name}", name);
                    continue;
                }

                logger.LogInformation("Added media {Name}", name);
            }

            images[name] = media;
        }

        return images;
    }

    private IMedia? FindChild(int parentId, string name)
    {
        foreach (IMedia child in mediaService.GetPagedChildren(parentId, 0, 200, out _, null, null))
        {
            if (!child.Trashed && string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
                return child;
        }

        return null;
    }

    private Guid? ReadMediaKey(IContent content)
    {
        var json = content.GetValue<string>("featuredImage");
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            return jsonSerializer.Deserialize<MediaPickerItem[]>(json)?.FirstOrDefault()?.MediaKey;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException)
        {
            logger.LogWarning(ex, "Could not read the featured image on {Name}", content.Name);
            return null;
        }
    }

    private string SerializeMediaPicker(IMedia media)
    {
        MediaPickerItem[] value = [new MediaPickerItem(Guid.NewGuid(), media.Key, media.ContentType.Alias)];
        return jsonSerializer.Serialize(value);
    }

    private sealed record MediaPickerItem(
        [property: JsonPropertyName("key")] Guid Key,
        [property: JsonPropertyName("mediaKey")] Guid MediaKey,
        [property: JsonPropertyName("mediaTypeAlias")] string MediaTypeAlias)
    {
        [JsonPropertyName("crops")]
        public object[] Crops { get; init; } = [];

        [JsonPropertyName("focalPoint")]
        public object? FocalPoint { get; init; }
    }
}
