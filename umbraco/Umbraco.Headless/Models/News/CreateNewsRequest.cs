using System.ComponentModel.DataAnnotations;

namespace Umbraco.Headless.Models.News;

/// <summary>
/// Request body for creating a NewsItem draft.
/// </summary>
public sealed class CreateNewsRequest
{
    /// <summary>
    /// Stored in <c>newsTitle</c> and also used as the document (node) name. Umbraco node names are limited to 255 characters.
    /// </summary>
    [Required(AllowEmptyStrings = false)]
    [StringLength(255, MinimumLength = 1)]
    public string Title { get; init; } = string.Empty;

    [StringLength(2000)]
    public string? Summary { get; init; }

    /// <summary>
    /// HTML markup for the Rich Text Editor property.
    /// </summary>
    public string? Content { get; init; }

    public DateTime? PublishedDate { get; init; }

    /// <summary>
    /// Key (GUID) of an existing media item to use as the featured image.
    /// </summary>
    public Guid? FeaturedImageKey { get; init; }
}
