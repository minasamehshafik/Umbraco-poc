using Umbraco.Cms.Core;
using Umbraco.Headless.Models.News;

namespace Umbraco.Headless.Services.Interfaces;

/// <summary>
/// Manages NewsItem documents. All methods operate on the draft (saved) version unless stated otherwise.
/// </summary>
/// <remarks>
/// Methods are synchronous because <c>IContentService</c> is synchronous in Umbraco 17.
/// <paramref name="userId"/> is the backoffice user performing the action and is recorded in the audit history.
/// </remarks>
public interface INewsService
{
    Attempt<NewsResponse?, NewsOperationStatus> Create(CreateNewsRequest request, int userId);

    Attempt<NewsResponse?, NewsOperationStatus> Get(Guid id);

    Attempt<NewsResponse?, NewsOperationStatus> Update(Guid id, UpdateNewsRequest request, int userId);

    /// <summary>
    /// Moves the NewsItem to the recycle bin (unpublishing it). It can be restored from the backoffice.
    /// </summary>
    NewsOperationStatus Delete(Guid id, int userId);

    Attempt<NewsPublishResponse?, NewsOperationStatus> Publish(Guid id, int userId);
}
