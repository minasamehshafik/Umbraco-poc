using Asp.Versioning;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Api.Common.Attributes;
using Umbraco.Cms.Api.Management.Controllers;
using Umbraco.Cms.Api.Management.Routing;
using Umbraco.Cms.Core.Actions;
using Umbraco.Cms.Core.Security;
using Umbraco.Cms.Core.Security.Authorization;
using Umbraco.Cms.Web.Common.Authorization;
using Umbraco.Extensions;
using Umbraco.Headless.Configuration;
using Umbraco.Headless.Controllers.Filters;
using Umbraco.Headless.Models.News;
using Umbraco.Headless.OpenApi;
using Umbraco.Headless.Services.Interfaces;

namespace Umbraco.Headless.Controllers;

/// <summary>
/// Content management endpoints for NewsItem documents, served under /umbraco/management/api/v1/news.
/// </summary>
/// <remarks>
/// <see cref="ManagementApiControllerBase"/> requires a valid backoffice bearer token (401 otherwise).
/// The Content section is required for every action, and each action also checks the user's document permission.
/// Published news is read publicly through the Content Delivery API, not through this controller.
/// </remarks>
[ApiVersion("1.0")]
[VersionedApiBackOfficeRoute("news")]
[ApiExplorerSettings(GroupName = "News")]
[MapToApi(NewsApiConfiguration.ApiName)]
[Authorize(Policy = AuthorizationPolicies.SectionAccessContent)]
[ServiceFilter(typeof(NewsApiExceptionFilter))]
public sealed class NewsController : ManagementApiControllerBase
{
    private readonly INewsService _newsService;
    private readonly IAuthorizationService _authorizationService;
    private readonly IBackOfficeSecurityAccessor _backOfficeSecurityAccessor;
    private readonly IOptionsMonitor<NewsSettings> _newsSettings;

    public NewsController(
        INewsService newsService,
        IAuthorizationService authorizationService,
        IBackOfficeSecurityAccessor backOfficeSecurityAccessor,
        IOptionsMonitor<NewsSettings> newsSettings)
    {
        _newsService = newsService;
        _authorizationService = authorizationService;
        _backOfficeSecurityAccessor = backOfficeSecurityAccessor;
        _newsSettings = newsSettings;
    }

    [HttpPost]
    [ProducesResponseType<NewsResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Create(CreateNewsRequest request)
    {
        // "Create" permission is checked on the parent the item is created under.
        Guid parentKey = _newsSettings.CurrentValue.ParentKey;
        if (parentKey != Guid.Empty && !await IsAuthorizedAsync(ActionNew.ActionLetter, parentKey))
        {
            return Forbidden();
        }

        if (CurrentUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = _newsService.Create(request, userId);
        return result.Success
            ? CreatedAtAction(nameof(GetById), new { id = result.Result!.Id }, result.Result)
            : StatusResult(result.Status);
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType<NewsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id)
    {
        if (!await IsAuthorizedAsync(ActionBrowse.ActionLetter, id))
        {
            return Forbidden();
        }

        var result = _newsService.Get(id);
        return result.Success ? Ok(result.Result) : StatusResult(result.Status);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType<NewsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Update(Guid id, UpdateNewsRequest request)
    {
        if (!await IsAuthorizedAsync(ActionUpdate.ActionLetter, id))
        {
            return Forbidden();
        }

        if (CurrentUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = _newsService.Update(id, request, userId);
        return result.Success ? Ok(result.Result) : StatusResult(result.Status);
    }

    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id)
    {
        if (!await IsAuthorizedAsync(ActionDelete.ActionLetter, id))
        {
            return Forbidden();
        }

        if (CurrentUserId() is not { } userId)
        {
            return Unauthorized();
        }

        NewsOperationStatus status = _newsService.Delete(id, userId);
        return status == NewsOperationStatus.Success ? NoContent() : StatusResult(status);
    }

    [HttpPost("{id:guid}/publish")]
    [ProducesResponseType<NewsPublishResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Publish(Guid id)
    {
        if (!await IsAuthorizedAsync(ActionPublish.ActionLetter, id))
        {
            return Forbidden();
        }

        if (CurrentUserId() is not { } userId)
        {
            return Unauthorized();
        }

        var result = _newsService.Publish(id, userId);
        if (result.Success)
        {
            return Ok(result.Result);
        }

        if (result.Status != NewsOperationStatus.PublishFailed || result.Result is null)
        {
            return StatusResult(result.Status);
        }

        // Invalid property values are a client problem; anything else (e.g. parent not published) is a state conflict.
        bool contentInvalid = result.Result.InvalidProperties.Count > 0
            || result.Result.PublishResult == nameof(Umbraco.Cms.Core.Services.PublishResultType.FailedPublishContentInvalid);

        return NewsProblem(
            contentInvalid ? StatusCodes.Status400BadRequest : StatusCodes.Status409Conflict,
            "The news item could not be published.",
            contentInvalid
                ? "One or more properties are invalid."
                : "Umbraco rejected the publish. Make sure the News container is published.",
            new Dictionary<string, object?>
            {
                ["publishResult"] = result.Result.PublishResult,
                ["invalidProperties"] = result.Result.InvalidProperties,
            });
    }

    private async Task<bool> IsAuthorizedAsync(string permission, Guid contentKey)
    {
        var authorization = await _authorizationService.AuthorizeResourceAsync(
            User,
            ContentPermissionResource.WithKeys(permission, contentKey),
            AuthorizationPolicies.ContentPermissionByResource);
        return authorization.Succeeded;
    }

    private int? CurrentUserId() => _backOfficeSecurityAccessor.BackOfficeSecurity?.CurrentUser?.Id;

    private IActionResult StatusResult(NewsOperationStatus status) => status switch
    {
        NewsOperationStatus.NotFound => NewsProblem(StatusCodes.Status404NotFound, "News item not found.", "No NewsItem exists with the given id."),
        NewsOperationStatus.ValidationFailed => NewsProblem(StatusCodes.Status400BadRequest, "Invalid request.", "Title, summary, body, published date, and featured image are required. FeaturedImageKey cannot be combined with RemoveFeaturedImage."),
        NewsOperationStatus.MediaNotFound => NewsProblem(StatusCodes.Status400BadRequest, "Featured image not found.", "FeaturedImageKey does not match an existing media item."),
        NewsOperationStatus.Cancelled => NewsProblem(StatusCodes.Status400BadRequest, "Operation cancelled.", "The operation was cancelled by a notification handler."),
        NewsOperationStatus.InvalidParent => NewsProblem(StatusCodes.Status500InternalServerError, "News container is not configured.", "The server's News:ParentKey setting is missing or does not point to a News document."),
        _ => NewsProblem(StatusCodes.Status500InternalServerError, "The operation failed.", "The news item could not be saved."),
    };

    private ObjectResult NewsProblem(int statusCode, string title, string detail, IDictionary<string, object?>? extensions = null)
    {
        ProblemDetails problem = ProblemDetailsFactory.CreateProblemDetails(HttpContext, statusCode, title, detail: detail);
        if (extensions is not null)
        {
            foreach ((string key, object? value) in extensions)
            {
                problem.Extensions[key] = value;
            }
        }

        return new ObjectResult(problem) { StatusCode = statusCode };
    }
}
