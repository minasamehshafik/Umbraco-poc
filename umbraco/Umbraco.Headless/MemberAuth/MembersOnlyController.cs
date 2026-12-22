using Microsoft.AspNetCore.Mvc;
using Umbraco.Cms.Core.DeliveryApi;
using Umbraco.Cms.Core.Models;
using Umbraco.Cms.Core.Models.PublishedContent;
using Umbraco.Cms.Core.PublishedCache;
using Umbraco.Cms.Core.Services;
using Umbraco.Extensions;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Public teasers for members-only news. The Delivery API hides protected content from anonymous
/// visitors, so this returns only the teaser fields and never the body.
/// </summary>
[ApiController]
[Route("api/v1/members-only")]
public sealed class MembersOnlyController(
    IPublishedContentCache contentCache,
    IPublicAccessService publicAccessService,
    IApiContentRouteBuilder routeBuilder) : ControllerBase
{
    public sealed record Teaser(
        Guid Id,
        string ContentType,
        string Name,
        string Path,
        string? Title,
        string? Summary,
        string? Author,
        DateTime? PublishDate,
        string? ImageUrl);

    [HttpGet("teasers")]
    public async Task<IActionResult> Teasers([FromQuery] Guid parentId, [FromQuery] string? culture = null)
    {
        IPublishedContent? parent = await contentCache.GetByIdAsync(parentId);
        if (parent is null)
            return NotFound();

        var children = string.IsNullOrWhiteSpace(culture) ? parent.Children() : parent.Children(culture);
        Teaser[] teasers = children
            .Where(child => child.ContentType.Alias == "newsItem")
            .Where(child => publicAccessService.IsProtected(child.Path).Success)
            .Select(child => new Teaser(
                child.Key,
                child.ContentType.Alias,
                child.Name(culture),
                routeBuilder.Build(child, culture)?.Path ?? "",
                child.Value<string>("newsTitle", culture),
                child.Value<string>("newsSummary", culture),
                null,
                child.Value<DateTime?>("publishedDate"),
                ImageUrl(child)))
            .ToArray();

        return Ok(teasers);
    }

    private static string? ImageUrl(IPublishedContent content) => content.Value("featuredImage") switch
    {
        MediaWithCrops single => single.MediaUrl(),
        IEnumerable<MediaWithCrops> many => many.FirstOrDefault()?.MediaUrl(),
        _ => null,
    };
}
