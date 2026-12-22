using System.ComponentModel.DataAnnotations;

namespace Umbraco.Headless.Models.News;

/// <summary>
/// Request body for updating a NewsItem draft. A <c>null</c> field means "keep the current value".
/// </summary>
public sealed class UpdateNewsRequest
{
    [StringLength(255, MinimumLength = 1)]
    public string? Title { get; init; }

    [StringLength(2000)]
    public string? Summary { get; init; }

    public string? Content { get; init; }

    public DateTime? PublishedDate { get; init; }

    public Guid? FeaturedImageKey { get; init; }

    /// <summary>
    /// Clears the featured image. Cannot be combined with <see cref="FeaturedImageKey"/>.
    /// </summary>
    public bool RemoveFeaturedImage { get; init; }
}
