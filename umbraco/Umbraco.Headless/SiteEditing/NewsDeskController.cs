using System.ComponentModel.DataAnnotations;
using System.Net;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.IO;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Services;
using Umbraco.Cms.Core.Strings;
using Umbraco.Extensions;
using Umbraco.Headless.Configuration;
using Umbraco.Headless.MemberAuth;
using Umbraco.Headless.Models.News;
using Umbraco.Headless.Services.Interfaces;

namespace Umbraco.Headless.SiteEditing;

/// <summary>
/// Lists news for site writers, lets them save a draft, and lets editors publish, unpublish, or toggle members-only.
/// A writer who publishes is refused. Other document types stay in the backoffice.
/// </summary>
[ApiController]
[Route("api/v1/editor/news")]
[Authorize(Policy = SiteRoles.CanWrite)]
public sealed class NewsDeskController(
    IContentService contentService,
    IMediaService mediaService,
    IPublicAccessService publicAccessService,
    INewsService newsService,
    MediaFileManager mediaFileManager,
    MediaUrlGeneratorCollection mediaUrlGenerators,
    IShortStringHelper shortStringHelper,
    IContentTypeBaseServiceProvider contentTypeBaseServiceProvider,
    IOptions<MemberAuthOptions> memberAuth,
    IOptions<NewsSettings> newsSettings,
    ILogger<NewsDeskController> logger) : ControllerBase
{
    private const long MaxImageBytes = 5 * 1024 * 1024;
    private const string NewsFolderName = "News";

    public sealed record NewsDeskItem(
        Guid Key,
        string Title,
        string? Summary,
        DateTime? PublishedDate,
        bool Published,
        bool MembersOnly,
        bool MembersOnlyInherited);

    public sealed record AccessRequest(bool MembersOnly);

    public sealed class CreateDeskNewsForm
    {
        [Required(AllowEmptyStrings = false)]
        [StringLength(255, MinimumLength = 1)]
        public string Title { get; set; } = string.Empty;

        [Required(AllowEmptyStrings = false)]
        [StringLength(2000, MinimumLength = 1)]
        public string? Summary { get; set; }

        [Required(AllowEmptyStrings = false)]
        public string? Content { get; set; }

        [Required]
        public DateTime? PublishedDate { get; set; }

        [Required]
        public IFormFile? Image { get; set; }
    }

    [HttpGet]
    public IActionResult List()
    {
        if (NewsParent() is not { } parent)
            return Problem(title: "The news container is not configured.");

        NewsDeskItem[] items = contentService
            .GetPagedChildren(parent.Id, 0, 200, out _, null, null, null, false)
            .Where(content => content.ContentType.Alias == "newsItem" && !content.Trashed)
            .Select(ToItem)
            .OrderByDescending(item => item.PublishedDate ?? DateTime.MinValue)
            .ToArray();

        return Ok(items);
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(MaxImageBytes + (512 * 1024))]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxImageBytes + (512 * 1024))]
    public async Task<IActionResult> Create([FromForm] CreateDeskNewsForm form)
    {
        if (string.IsNullOrWhiteSpace(form.Title))
            ModelState.AddModelError(nameof(form.Title), "Title cannot be empty.");
        if (string.IsNullOrWhiteSpace(form.Summary))
            ModelState.AddModelError(nameof(form.Summary), "Summary cannot be empty.");
        if (string.IsNullOrWhiteSpace(form.Content))
            ModelState.AddModelError(nameof(form.Content), "Body cannot be empty.");
        if (form.PublishedDate is null)
            ModelState.AddModelError(nameof(form.PublishedDate), "Published date is required.");
        if (form.Image is not { Length: > 0 })
            ModelState.AddModelError(nameof(form.Image), "A featured image is required.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var stored = await StoreImage(form.Image!, form.Title.Trim());
        if (stored.Error is not null)
            return stored.Error;

        IMedia uploaded = stored.Media!;

        var created = newsService.Create(
            new CreateNewsRequest
            {
                Title = form.Title.Trim(),
                Summary = form.Summary!.Trim(),
                Content = ToMarkup(form.Content),
                PublishedDate = form.PublishedDate,
                FeaturedImageKey = uploaded.Key,
            },
            Constants.Security.SuperUserId);

        if (!created.Success || created.Result is null)
        {
            Recycle(uploaded);
            return CreateProblem(created.Status);
        }

        logger.LogInformation("Site writer {Member} created {Name}", User.FindFirst("email")?.Value, created.Result.Name);

        return Find(created.Result.Id) is { } item
            ? Ok(ToItem(item))
            : Problem(title: "The story was saved, but the desk could not reload it.");
    }

    [Authorize(Policy = SiteRoles.CanPublish)]
    [HttpPost("{key:guid}/publish")]
    public IActionResult Publish(Guid key)
    {
        if (Find(key) is not { } item)
            return NotFound();

        if (MissingRequiredFields(item) is { Count: > 0 } missing)
        {
            return Problem(
                statusCode: StatusCodes.Status400BadRequest,
                title: $"Fill in {JoinFields(missing)} before publishing.");
        }

        var cultures = item.PublishedCultures.ToArray();
        var result = contentService.Publish(item, cultures.Length > 0 ? cultures : ["*"]);
        logger.LogInformation("Site editor {Member} published {Name}", User.FindFirst("email")?.Value, item.Name);
        return result.Success ? Ok(ToItem(item)) : Problem(title: $"Could not publish: {result.Result}");
    }

    [Authorize(Policy = SiteRoles.CanPublish)]
    [HttpPost("{key:guid}/unpublish")]
    public IActionResult Unpublish(Guid key)
    {
        if (Find(key) is not { } item)
            return NotFound();

        var result = contentService.Unpublish(item);
        logger.LogInformation("Site editor {Member} unpublished {Name}", User.FindFirst("email")?.Value, item.Name);
        return result.Success ? Ok(ToItem(item)) : Problem(title: "Could not unpublish the story.");
    }

    [Authorize(Policy = SiteRoles.CanPublish)]
    [HttpPut("{key:guid}/access")]
    public async Task<IActionResult> SetAccess(Guid key, AccessRequest request)
    {
        if (Find(key) is not { } item)
            return NotFound();

        var error = await SetMembersOnly(item, request.MembersOnly);
        return error ?? Ok(ToItem(item));
    }

    private async Task<(IMedia? Media, IActionResult? Error)> StoreImage(IFormFile image, string storyTitle)
    {
        if (image.Length > MaxImageBytes)
        {
            ModelState.AddModelError(nameof(CreateDeskNewsForm.Image), "The featured image must be 5 MB or smaller.");
            return (null, ValidationProblem(ModelState));
        }

        var detected = await DetectImage(image);
        if (detected is null)
        {
            ModelState.AddModelError(nameof(CreateDeskNewsForm.Image), "Use a JPEG, PNG, or WebP image.");
            return (null, ValidationProblem(ModelState));
        }

        IMedia folder = NewsFolder();
        IMedia media = mediaService.CreateMedia(storyTitle, folder, Constants.Conventions.MediaTypes.Image);
        await using (Stream stream = image.OpenReadStream())
        {
            media.SetValue(
                mediaFileManager,
                mediaUrlGenerators,
                shortStringHelper,
                contentTypeBaseServiceProvider,
                Constants.Conventions.Media.File,
                SafeFileName(image.FileName, detected),
                stream);
        }

        if (!mediaService.Save(media).Success)
        {
            Recycle(media);
            return (null, Problem(title: "The featured image could not be saved."));
        }

        return (media, null);
    }

    private static async Task<string?> DetectImage(IFormFile image)
    {
        var header = new byte[12];
        await using Stream stream = image.OpenReadStream();
        var read = await stream.ReadAsync(header);
        if (read >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return ".jpg";

        if (read >= 8
            && header[0] == 0x89 && header[1] == 0x50 && header[2] == 0x4E && header[3] == 0x47
            && header[4] == 0x0D && header[5] == 0x0A && header[6] == 0x1A && header[7] == 0x0A)
            return ".png";

        if (read >= 12
            && header[0] == (byte)'R' && header[1] == (byte)'I' && header[2] == (byte)'F' && header[3] == (byte)'F'
            && header[8] == (byte)'W' && header[9] == (byte)'E' && header[10] == (byte)'B' && header[11] == (byte)'P')
            return ".webp";

        return null;
    }

    private IMedia NewsFolder()
    {
        foreach (IMedia child in mediaService.GetPagedChildren(Constants.System.Root, 0, 200, out _, null, null))
        {
            if (!child.Trashed
                && child.ContentType.Alias == Constants.Conventions.MediaTypes.Folder
                && string.Equals(child.Name, NewsFolderName, StringComparison.OrdinalIgnoreCase))
            {
                return child;
            }
        }

        IMedia folder = mediaService.CreateMedia(NewsFolderName, Constants.System.Root, Constants.Conventions.MediaTypes.Folder);
        mediaService.Save(folder);
        return folder;
    }

    private void Recycle(IMedia? media)
    {
        if (media is null)
            return;

        try
        {
            mediaService.MoveToRecycleBin(media, Constants.Security.SuperUserId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not recycle unused media {MediaKey}", media.Key);
        }
    }

    private IActionResult CreateProblem(NewsOperationStatus status) => status switch
    {
        NewsOperationStatus.ValidationFailed => Problem(statusCode: StatusCodes.Status400BadRequest, title: "Title, summary, body, published date, and featured image are required."),
        NewsOperationStatus.MediaNotFound => Problem(statusCode: StatusCodes.Status400BadRequest, title: "The featured image could not be found."),
        NewsOperationStatus.Cancelled => Problem(statusCode: StatusCodes.Status400BadRequest, title: "The story could not be saved."),
        NewsOperationStatus.InvalidParent => Problem(title: "The news container is not configured."),
        _ => Problem(title: "The story could not be saved."),
    };

    /// <summary>
    /// Writers type plain text. Blank lines become paragraphs so the article page can render the body.
    /// </summary>
    private static string? ToMarkup(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
            return null;

        string[] paragraphs = content
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        return string.Concat(paragraphs.Select(paragraph =>
            $"<p>{WebUtility.HtmlEncode(paragraph).Replace("\n", "<br />", StringComparison.Ordinal)}</p>"));
    }

    private static string SafeFileName(string? original, string extension)
    {
        var name = Path.GetFileNameWithoutExtension(original ?? "image");
        name = string.Concat(name.Where(ch => char.IsLetterOrDigit(ch) || ch is '-' or '_'));
        if (string.IsNullOrWhiteSpace(name))
            name = "image";

        return name + extension;
    }

    private async Task<IActionResult?> SetMembersOnly(IContent item, bool membersOnly)
    {
        var protectedNow = publicAccessService.IsProtected(item).Success;
        if (membersOnly == protectedNow)
            return null;

        if (!membersOnly)
        {
            if (publicAccessService.GetEntryForContent(item)?.ProtectedNodeId != item.Id)
            {
                ModelState.AddModelError(nameof(AccessRequest.MembersOnly), "This story is members-only because its parent is protected. Change that in the backoffice.");
                return ValidationProblem(ModelState);
            }

            var deleted = await publicAccessService.DeleteAsync(item.Key);
            return deleted.Success ? null : Problem(title: "Could not remove members-only protection.");
        }

        IContent? home = contentService.GetRootContent().FirstOrDefault(content => content.ContentType.Alias == "homePage");
        var created = await publicAccessService.CreateAsync(new PublicAccessEntrySlim
        {
            ContentId = item.Key,
            MemberGroupNames = [memberAuth.Value.MemberGroup],
            MemberUserNames = [],
            LoginPageId = home?.Key ?? item.Key,
            ErrorPageId = home?.Key ?? item.Key,
        });
        return created.Success ? null : Problem(title: "Could not make the story members-only.");
    }

    private IContent? NewsParent()
    {
        Guid parentKey = newsSettings.Value.ParentKey;
        return parentKey == Guid.Empty ? null : contentService.GetById(parentKey);
    }

    private IContent? Find(Guid key)
        => contentService.GetById(key) is { Trashed: false, ContentType.Alias: "newsItem" } item ? item : null;

    private static List<string> MissingRequiredFields(IContent item)
    {
        var missing = new List<string>();
        if (string.IsNullOrWhiteSpace(item.GetValue<string>("newsTitle") ?? item.Name))
            missing.Add("a title");
        if (string.IsNullOrWhiteSpace(item.GetValue<string>("newsSummary")))
            missing.Add("a summary");
        if (string.IsNullOrWhiteSpace(item.GetValue<string>("newsContent")))
            missing.Add("a body");
        if (item.GetValue<DateTime?>("publishedDate") is null)
            missing.Add("a published date");
        if (!HasFeaturedImage(item))
            missing.Add("a featured image");
        return missing;
    }

    private static bool HasFeaturedImage(IContent item)
    {
        var raw = item.GetValue("featuredImage")?.ToString();
        if (string.IsNullOrWhiteSpace(raw) || raw is "[]")
            return false;

        return raw.Contains("mediaKey", StringComparison.OrdinalIgnoreCase);
    }

    private static string JoinFields(IReadOnlyList<string> fields) => fields.Count switch
    {
        1 => fields[0],
        2 => $"{fields[0]} and {fields[1]}",
        _ => $"{string.Join(", ", fields.Take(fields.Count - 1))}, and {fields[^1]}",
    };

    private NewsDeskItem ToItem(IContent item)
    {
        var own = publicAccessService.GetEntryForContent(item)?.ProtectedNodeId == item.Id;
        var membersOnly = publicAccessService.IsProtected(item).Success;
        return new NewsDeskItem(
            item.Key,
            item.GetValue<string>("newsTitle") ?? item.Name ?? "Untitled",
            item.GetValue<string>("newsSummary"),
            item.GetValue<DateTime?>("publishedDate"),
            item.Published,
            membersOnly,
            membersOnly && !own);
    }
}
