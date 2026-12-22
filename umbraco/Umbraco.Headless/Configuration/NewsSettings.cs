namespace Umbraco.Headless.Configuration;

/// <summary>
/// Settings for the News management API, bound from the "News" configuration section.
/// </summary>
public sealed class NewsSettings
{
    public const string SectionName = "News";

    /// <summary>
    /// The key (GUID) of the "News" container node that new NewsItem documents are created under.
    /// </summary>
    public Guid ParentKey { get; set; }
}
