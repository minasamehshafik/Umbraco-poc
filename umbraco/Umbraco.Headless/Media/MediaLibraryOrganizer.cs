using System.Text.Json;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Events;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Notifications;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;

namespace Umbraco.Headless.Media;

/// <summary>
/// Moves the uploaded photos into Site and News folders and gives each file a name that describes the picture.
/// Runs once. Later imports already use those names, so this only rewrites a library that still has the old ones.
/// </summary>
public sealed class MediaLibraryOrganizer(
    IRuntimeState runtimeState,
    IKeyValueService keyValues,
    IContentService contentService,
    IMediaService mediaService,
    IWebHostEnvironment hostEnvironment,
    MediaFileManager mediaFileManager,
    MediaUrlGeneratorCollection mediaUrlGenerators,
    IShortStringHelper shortStringHelper,
    IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
    ILogger<MediaLibraryOrganizer> logger)
    : INotificationAsyncHandler<UmbracoApplicationStartedNotification>
{
    private const string Marker = "media:organize:descriptive-names:v1";
    private const string NewsFolder = "News";
    private const string PreviousNewsFolder = "News photos";
    private const string SiteFolder = "Site";

    private static readonly (string CurrentName, string Folder, string Name, string FileName)[] Renames =
    [
        ("HeroAltImg", SiteFolder, "Typewriter with news sheet", "typewriter-with-news-sheet.jpg"),
        ("The Climate Reality Project Hb6Uwq0I4MI Unsplash", NewsFolder, "Audience taking notes", "audience-taking-notes.jpg"),
        ("News1", NewsFolder, "Offset printing press", "offset-printing-press.jpg"),
        ("River crossing", NewsFolder, "Wooden dock on a calm lake", "wooden-dock-on-calm-lake.jpg"),
        ("Reading room", NewsFolder, "Library reading room", "library-reading-room.jpg"),
        ("Editors desk", NewsFolder, "Editors reviewing a layout", "editors-reviewing-layout.jpg"),
        ("Evening street", NewsFolder, "City avenue with taxis", "city-avenue-with-taxis.jpg"),
    ];

    public Task HandleAsync(UmbracoApplicationStartedNotification notification, CancellationToken cancellationToken)
    {
        if (runtimeState.Level != RuntimeLevel.Run || keyValues.GetValue(Marker) is not null)
            return Task.CompletedTask;

        var failed = false;
        try
        {
            RenameNewsFolder();
            foreach ((string currentName, string folderName, string name, string fileName) in Renames)
            {
                if (!Organize(currentName, folderName, name, fileName))
                    failed = true;
            }

            if (!UpdateHeroAlt())
                failed = true;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not finish organizing the media library");
            return Task.CompletedTask;
        }

        if (!failed)
            keyValues.SetValue(Marker, DateTime.UtcNow.ToString("O"));

        return Task.CompletedTask;
    }

    private void RenameNewsFolder()
    {
        if (FindNamed(NewsFolder) is not null)
            return;

        IMedia? previous = FindNamed(PreviousNewsFolder);
        if (previous is null || previous.ContentType.Alias != Constants.Conventions.MediaTypes.Folder)
            return;

        previous.Name = NewsFolder;
        if (mediaService.Save(previous).Success)
            logger.LogInformation("Renamed media folder {Old} to {Name}", PreviousNewsFolder, NewsFolder);
    }

    /// <summary>Returns false when a save failed and the item should be tried again on the next start.</summary>
    private bool Organize(string currentName, string folderName, string name, string fileName)
    {
        try
        {
            return OrganizeCore(currentName, folderName, name, fileName);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not organize media {Name}", name);
            return false;
        }
    }

    private bool OrganizeCore(string currentName, string folderName, string name, string fileName)
    {
        IMedia? media = FindNamed(currentName) ?? FindNamed(name);
        if (media is null || media.ContentType.Alias != Constants.Conventions.MediaTypes.Image)
            return true;

        IMedia folder = EnsureFolder(folderName);
        var src = ReadSrc(media);
        var fileAlreadyNamed = src is not null
            && src.EndsWith("/" + fileName, StringComparison.OrdinalIgnoreCase);

        if (!fileAlreadyNamed && !ReplaceFile(media, src, fileName))
            return false;

        if (!string.Equals(media.Name, name, StringComparison.Ordinal))
            media.Name = name;

        if (!mediaService.Save(media).Success)
        {
            logger.LogWarning("Could not save renamed media {Name}", name);
            return false;
        }

        if (media.ParentId != folder.Id && !mediaService.Move(media, folder.Id).Success)
        {
            logger.LogWarning("Could not move {Name} into {Folder}", name, folderName);
            return false;
        }

        logger.LogInformation("Organized media {Name} as {File}", name, fileName);
        return true;
    }

    private bool ReplaceFile(IMedia media, string? src, string fileName)
    {
        if (string.IsNullOrWhiteSpace(src))
        {
            logger.LogWarning("Media {Name} has no file to rename", media.Name);
            return false;
        }

        var physical = ToPhysical(src);
        if (!System.IO.File.Exists(physical))
        {
            logger.LogWarning("Media file {Path} is missing", physical);
            return false;
        }

        // Copy first. Umbraco deletes the previous file while storing the new name, and that delete
        // fails when this method still has the source open.
        using var copy = new MemoryStream();
        using (FileStream stream = System.IO.File.OpenRead(physical))
            stream.CopyTo(copy);

        copy.Position = 0;
        media.SetValue(
            mediaFileManager,
            mediaUrlGenerators,
            shortStringHelper,
            contentTypeBaseServiceProvider,
            Constants.Conventions.Media.File,
            fileName,
            copy);

        DeleteReplacedFile(src, ReadSrc(media));
        return true;
    }

    private IMedia EnsureFolder(string name)
    {
        IMedia? existing = FindNamed(name);
        if (existing is not null && existing.ContentType.Alias == Constants.Conventions.MediaTypes.Folder)
            return existing;

        IMedia folder = mediaService.CreateMedia(name, Constants.System.Root, Constants.Conventions.MediaTypes.Folder);
        mediaService.Save(folder);
        logger.LogInformation("Created media folder {Name}", name);
        return folder;
    }

    private bool UpdateHeroAlt()
    {
        const string previous = "Hero Img";
        const string alt = "Typewriter with a sheet of paper that reads News";

        IContent? home = contentService.GetRootContent()
            .FirstOrDefault(content => content.ContentType.Alias == "homePage" && !content.Trashed);
        if (home is null)
            return true;

        var sections = home.GetValue<string>("sections");
        if (string.IsNullOrWhiteSpace(sections) || !sections.Contains(previous, StringComparison.Ordinal))
            return true;

        home.SetValue("sections", sections.Replace(previous, alt, StringComparison.Ordinal));
        if (!contentService.Save(home).Success)
        {
            logger.LogWarning("Could not save the homepage image description");
            return false;
        }

        if (home.Published)
        {
            var published = contentService.Publish(home, ["*"]);
            logger.LogInformation("Updated the homepage image description: {Result}", published.Result);
        }

        return true;
    }

    private IMedia? FindNamed(string name) => Walk(Constants.System.Root, name);

    private IMedia? Walk(int parentId, string name)
    {
        foreach (IMedia child in mediaService.GetPagedChildren(parentId, 0, 200, out _, null, null))
        {
            if (child.Trashed)
                continue;

            if (string.Equals(child.Name, name, StringComparison.OrdinalIgnoreCase))
                return child;

            if (child.ContentType.Alias == Constants.Conventions.MediaTypes.Folder)
            {
                IMedia? nested = Walk(child.Id, name);
                if (nested is not null)
                    return nested;
            }
        }

        return null;
    }

    private static string? ReadSrc(IMedia media)
    {
        var json = media.GetValue<string>(Constants.Conventions.Media.File);
        if (string.IsNullOrWhiteSpace(json))
            return null;

        try
        {
            using JsonDocument document = JsonDocument.Parse(json);
            return document.RootElement.TryGetProperty("src", out JsonElement src) ? src.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private void DeleteReplacedFile(string oldSrc, string? newSrc)
    {
        if (string.IsNullOrWhiteSpace(newSrc) || string.Equals(oldSrc, newSrc, StringComparison.OrdinalIgnoreCase))
            return;

        var oldPath = ToPhysical(oldSrc);
        var newPath = ToPhysical(newSrc);
        if (System.IO.File.Exists(oldPath) && !string.Equals(oldPath, newPath, StringComparison.OrdinalIgnoreCase))
            System.IO.File.Delete(oldPath);

        var oldDirectory = Path.GetDirectoryName(oldPath);
        var newDirectory = Path.GetDirectoryName(newPath);
        if (oldDirectory is null
            || string.Equals(oldDirectory, newDirectory, StringComparison.OrdinalIgnoreCase)
            || !Directory.Exists(oldDirectory)
            || Directory.EnumerateFileSystemEntries(oldDirectory).Any())
        {
            return;
        }

        Directory.Delete(oldDirectory);
    }

    private string ToPhysical(string src)
    {
        var relative = src.TrimStart('/').Replace('/', Path.DirectorySeparatorChar);
        return Path.Combine(hostEnvironment.WebRootPath, relative);
    }
}
