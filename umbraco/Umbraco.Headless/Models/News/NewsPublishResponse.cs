namespace Umbraco.Headless.Models.News;

/// <summary>
/// Outcome of a publish attempt, including Umbraco's actual publish result.
/// </summary>
public sealed class NewsPublishResponse
{
    /// <summary>
    /// The <c>PublishResultType</c> reported by Umbraco, e.g. "SuccessPublish" or "FailedPublishContentInvalid".
    /// </summary>
    public required string PublishResult { get; init; }

    /// <summary>
    /// Aliases of properties that failed validation when the result is "FailedPublishContentInvalid".
    /// </summary>
    public IReadOnlyList<string> InvalidProperties { get; init; } = [];

    public NewsResponse? News { get; init; }
}
