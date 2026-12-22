using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.PropertyEditors;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Serialization;
using Umbraco.Cms.Core.Services;
using Umbraco.Headless.Configuration;
using Umbraco.Headless.Models.News;
using Umbraco.Headless.Services.Interfaces;

namespace Umbraco.Headless.Services;

public sealed class NewsService : INewsService
{
    private readonly IContentService _contentService;
    private readonly IMediaService _mediaService;
    private readonly IJsonSerializer _jsonSerializer;
    private readonly IHtmlSanitizer _htmlSanitizer;
    private readonly IOptionsMonitor<NewsSettings> _newsSettings;
    private readonly ILogger<NewsService> _logger;

    public NewsService(
        IContentService contentService,
        IMediaService mediaService,
        IJsonSerializer jsonSerializer,
        IHtmlSanitizer htmlSanitizer,
        IOptionsMonitor<NewsSettings> newsSettings,
        ILogger<NewsService> logger)
    {
        _contentService = contentService;
        _mediaService = mediaService;
        _jsonSerializer = jsonSerializer;
        _htmlSanitizer = htmlSanitizer;
        _newsSettings = newsSettings;
        _logger = logger;
    }

    public Attempt<NewsResponse?, NewsOperationStatus> Create(CreateNewsRequest request, int userId)
    {
        if (string.IsNullOrWhiteSpace(request.Title)
            || string.IsNullOrWhiteSpace(request.Summary)
            || string.IsNullOrWhiteSpace(request.Content)
            || request.PublishedDate is null
            || request.FeaturedImageKey is null)
        {
            return Fail(NewsOperationStatus.ValidationFailed);
        }

        IContent? parent = GetNewsContainer();
        if (parent is null)
        {
            return Fail(NewsOperationStatus.InvalidParent);
        }

        IMedia? featuredImage = null;
        if (request.FeaturedImageKey is { } mediaKey)
        {
            featuredImage = _mediaService.GetById(mediaKey);
            if (featuredImage is null || featuredImage.Trashed)
            {
                return Fail(NewsOperationStatus.MediaNotFound);
            }
        }

        string title = request.Title.Trim();

        // Passing the already loaded parent avoids a second lookup inside IContentService.Create.
        IContent content = _contentService.Create(title, parent, NewsAliases.NewsItem, userId);

        content.SetValue(NewsAliases.Title, title);
        content.SetValue(NewsAliases.Summary, request.Summary);
        content.SetValue(NewsAliases.Content, SerializeRichText(request.Content));
        content.SetValue(NewsAliases.PublishedDate, request.PublishedDate);
        content.SetValue(NewsAliases.FeaturedImage, SerializeMediaPicker(featuredImage));

        return Save(content, userId);
    }

    public Attempt<NewsResponse?, NewsOperationStatus> Get(Guid id)
    {
        IContent? content = GetNewsItem(id);
        return content is null
            ? Fail(NewsOperationStatus.NotFound)
            : Attempt.SucceedWithStatus<NewsResponse?, NewsOperationStatus>(NewsOperationStatus.Success, Map(content));
    }

    public Attempt<NewsResponse?, NewsOperationStatus> Update(Guid id, UpdateNewsRequest request, int userId)
    {
        if (request.Title is not null && string.IsNullOrWhiteSpace(request.Title))
        {
            return Fail(NewsOperationStatus.ValidationFailed);
        }

        if (request.RemoveFeaturedImage && request.FeaturedImageKey is not null)
        {
            return Fail(NewsOperationStatus.ValidationFailed);
        }

        IContent? content = GetNewsItem(id);
        if (content is null)
        {
            return Fail(NewsOperationStatus.NotFound);
        }

        if (request.FeaturedImageKey is { } mediaKey)
        {
            IMedia? featuredImage = _mediaService.GetById(mediaKey);
            if (featuredImage is null || featuredImage.Trashed)
            {
                return Fail(NewsOperationStatus.MediaNotFound);
            }

            content.SetValue(NewsAliases.FeaturedImage, SerializeMediaPicker(featuredImage));
        }
        else if (request.RemoveFeaturedImage)
        {
            content.SetValue(NewsAliases.FeaturedImage, null);
        }

        if (request.Title is not null)
        {
            string title = request.Title.Trim();
            content.Name = title;
            content.SetValue(NewsAliases.Title, title);
        }

        if (request.Summary is not null)
        {
            content.SetValue(NewsAliases.Summary, request.Summary);
        }

        if (request.Content is not null)
        {
            content.SetValue(NewsAliases.Content, SerializeRichText(request.Content));
        }

        if (request.PublishedDate is not null)
        {
            content.SetValue(NewsAliases.PublishedDate, request.PublishedDate);
        }

        return Save(content, userId);
    }

    public NewsOperationStatus Delete(Guid id, int userId)
    {
        IContent? content = GetNewsItem(id);
        if (content is null)
        {
            return NewsOperationStatus.NotFound;
        }

        OperationResult result = _contentService.MoveToRecycleBin(content, userId);
        return ToStatus(result.Result);
    }

    public Attempt<NewsPublishResponse?, NewsOperationStatus> Publish(Guid id, int userId)
    {
        IContent? content = GetNewsItem(id);
        if (content is null)
        {
            return Attempt.FailWithStatus<NewsPublishResponse?, NewsOperationStatus>(NewsOperationStatus.NotFound, null);
        }

        // NewsItem is culture invariant, so "*" publishes the single invariant version.
        PublishResult result = _contentService.Publish(content, ["*"], userId);

        var response = new NewsPublishResponse
        {
            PublishResult = result.Result.ToString(),
            InvalidProperties = result.InvalidProperties?.Select(p => p.Alias).ToArray() ?? [],
            News = Map(result.Content ?? content),
        };

        if (result.Success)
        {
            return Attempt.SucceedWithStatus<NewsPublishResponse?, NewsOperationStatus>(NewsOperationStatus.Success, response);
        }

        _logger.LogWarning("Publishing NewsItem {NewsKey} failed with {PublishResult}", id, result.Result);

        NewsOperationStatus status = result.Result == PublishResultType.FailedPublishCancelledByEvent
            ? NewsOperationStatus.Cancelled
            : NewsOperationStatus.PublishFailed;
        return Attempt.FailWithStatus<NewsPublishResponse?, NewsOperationStatus>(status, response);
    }

    private IContent? GetNewsContainer()
    {
        Guid parentKey = _newsSettings.CurrentValue.ParentKey;
        if (parentKey == Guid.Empty)
        {
            _logger.LogWarning("{Section}:{Setting} is not configured", NewsSettings.SectionName, nameof(NewsSettings.ParentKey));
            return null;
        }

        IContent? parent = _contentService.GetById(parentKey);
        if (parent is null || parent.Trashed || parent.ContentType.Alias != NewsAliases.NewsContainer)
        {
            _logger.LogWarning("Configured News parent {ParentKey} does not exist or is not a '{Alias}' document", parentKey, NewsAliases.NewsContainer);
            return null;
        }

        return parent;
    }

    /// <summary>
    /// Loads a document and only returns it if it is a non-trashed NewsItem, so this API cannot touch other content.
    /// </summary>
    private IContent? GetNewsItem(Guid id)
    {
        IContent? content = _contentService.GetById(id);
        return content is { Trashed: false } && content.ContentType.Alias == NewsAliases.NewsItem
            ? content
            : null;
    }

    private Attempt<NewsResponse?, NewsOperationStatus> Save(IContent content, int userId)
    {
        OperationResult result = _contentService.Save(content, userId);
        NewsOperationStatus status = ToStatus(result.Result);

        return status == NewsOperationStatus.Success
            ? Attempt.SucceedWithStatus<NewsResponse?, NewsOperationStatus>(status, Map(content))
            : Fail(status);
    }

    private static NewsOperationStatus ToStatus(OperationResultType? result) => result switch
    {
        OperationResultType.Success => NewsOperationStatus.Success,
        OperationResultType.FailedCancelledByEvent => NewsOperationStatus.Cancelled,
        _ => NewsOperationStatus.SaveFailed,
    };

    private static Attempt<NewsResponse?, NewsOperationStatus> Fail(NewsOperationStatus status)
        => Attempt.FailWithStatus<NewsResponse?, NewsOperationStatus>(status, null);

    /// <summary>
    /// IContentService.Save stores raw values and bypasses the property editor's backoffice pipeline,
    /// so markup is sanitized here and stored in the same JSON shape the Rich Text Editor uses.
    /// </summary>
    private string? SerializeRichText(string? markup)
    {
        if (string.IsNullOrWhiteSpace(markup))
        {
            return null;
        }

        var value = new RichTextEditorValue { Markup = _htmlSanitizer.Sanitize(markup), Blocks = null };
        return RichTextPropertyEditorHelper.SerializeRichTextEditorValue(value, _jsonSerializer);
    }

    private string? SerializeMediaPicker(IMedia? media)
    {
        if (media is null)
        {
            return null;
        }

        MediaPickerItem[] value = [new MediaPickerItem(Guid.NewGuid(), media.Key, media.ContentType.Alias)];
        return _jsonSerializer.Serialize(value);
    }

    private Guid? DeserializeMediaPickerKey(object? value)
    {
        if (value is not string json || string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return _jsonSerializer.Deserialize<MediaPickerItem[]>(json)?.FirstOrDefault()?.MediaKey;
        }
        catch (Exception ex) when (ex is System.Text.Json.JsonException or NotSupportedException)
        {
            _logger.LogWarning(ex, "Could not parse the {Alias} value", NewsAliases.FeaturedImage);
            return null;
        }
    }

    private NewsResponse Map(IContent content)
    {
        string? markup = RichTextPropertyEditorHelper.TryParseRichTextEditorValue(
            content.GetValue(NewsAliases.Content), _jsonSerializer, _logger, out RichTextEditorValue? richText)
            ? richText?.Markup
            : null;

        return new NewsResponse
        {
            Id = content.Key,
            Name = content.Name ?? string.Empty,
            Title = content.GetValue<string>(NewsAliases.Title),
            Summary = content.GetValue<string>(NewsAliases.Summary),
            Content = markup,
            PublishedDate = content.GetValue<DateTime?>(NewsAliases.PublishedDate),
            FeaturedImageKey = DeserializeMediaPickerKey(content.GetValue(NewsAliases.FeaturedImage)),
            IsPublished = content.Published,
            HasUnpublishedChanges = content.Edited,
            CreateDate = content.CreateDate,
            UpdateDate = content.UpdateDate,
        };
    }

    /// <summary>
    /// One entry in the Media Picker (v3) stored value. Umbraco's own DTO for this is internal.
    /// </summary>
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
