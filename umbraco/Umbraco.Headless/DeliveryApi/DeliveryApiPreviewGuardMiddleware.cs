namespace Umbraco.Headless.DeliveryApi;

/// <summary>
/// Refuses Delivery API draft preview. The API key is required for published reads, and the same key
/// would also unlock drafts when a client sends Preview: true. Published content is the only surface.
/// </summary>
public sealed class DeliveryApiPreviewGuardMiddleware(RequestDelegate next)
{
    public const string PreviewHeaderName = "Preview";

    public Task InvokeAsync(HttpContext context)
    {
        if (IsPreviewRequested(context))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }

    private static bool IsPreviewRequested(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(PreviewHeaderName, out var values))
            return false;

        var raw = values.ToString().Trim();
        return raw.Equals("true", StringComparison.OrdinalIgnoreCase) || raw == "1";
    }
}
