using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Infrastructure;

namespace Umbraco.Headless.Controllers.Filters;

/// <summary>
/// Logs unhandled exceptions from the News API and returns a generic 500 ProblemDetails without internal details.
/// </summary>
public sealed class NewsApiExceptionFilter : IExceptionFilter
{
    private readonly ProblemDetailsFactory _problemDetailsFactory;
    private readonly ILogger<NewsApiExceptionFilter> _logger;

    public NewsApiExceptionFilter(ProblemDetailsFactory problemDetailsFactory, ILogger<NewsApiExceptionFilter> logger)
    {
        _problemDetailsFactory = problemDetailsFactory;
        _logger = logger;
    }

    public void OnException(ExceptionContext context)
    {
        HttpRequest request = context.HttpContext.Request;
        _logger.LogError(context.Exception, "Unhandled exception in News API {Method} {Path}", request.Method, request.Path);

        ProblemDetails problem = _problemDetailsFactory.CreateProblemDetails(
            context.HttpContext,
            StatusCodes.Status500InternalServerError,
            title: "An unexpected error occurred.",
            detail: "The request could not be completed. Use the traceId when checking the server logs.");

        context.Result = new ObjectResult(problem) { StatusCode = StatusCodes.Status500InternalServerError };
        context.ExceptionHandled = true;
    }
}
