namespace Umbraco.Headless.Models.News;

/// <summary>
/// Management view of a NewsItem, read from the latest saved (draft) version.
/// </summary>
public sealed class NewsResponse
{
    public required Guid Id { get; init; }

    public required string Name { get; init; }

    public string? Title { get; init; }

    public string? Summary { get; init; }

    public string? Content { get; init; }

    public DateTime? PublishedDate { get; init; }

    public Guid? FeaturedImageKey { get; init; }

    /// <summary>
    /// True when a published version exists and is visible through the Content Delivery API.
    /// </summary>
    public required bool IsPublished { get; init; }

    /// <summary>
    /// True when the draft contains changes that have not been published yet.
    /// </summary>
    public required bool HasUnpublishedChanges { get; init; }

    public required DateTime CreateDate { get; init; }

    public required DateTime UpdateDate { get; init; }
}
