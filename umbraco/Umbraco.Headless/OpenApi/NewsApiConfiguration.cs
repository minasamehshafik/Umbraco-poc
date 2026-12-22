using Microsoft.Extensions.Options;
using Microsoft.OpenApi;
using Swashbuckle.AspNetCore.SwaggerGen;
using Umbraco.Cms.Api.Management.OpenApi;

namespace Umbraco.Headless.OpenApi;

public static class NewsApiConfiguration
{
    /// <summary>
    /// Name of the OpenAPI document. Controllers opt in with <c>[MapToApi(ApiName)]</c>.
    /// </summary>
    public const string ApiName = "news-api";
}

/// <summary>
/// Adds a separate "News Management API" document to Umbraco's Swagger UI.
/// </summary>
public sealed class ConfigureNewsApiSwaggerGenOptions : IConfigureOptions<SwaggerGenOptions>
{
    public void Configure(SwaggerGenOptions options)
    {
        options.SwaggerDoc(
            NewsApiConfiguration.ApiName,
            new OpenApiInfo
            {
                Title = "News Management API",
                Version = "1.0",
                Description = "Create, update, delete and publish NewsItem documents. Requires a backoffice access token.",
            });

        options.OperationFilter<NewsBackOfficeSecurityRequirementsOperationFilter>();
    }
}

/// <summary>
/// Marks News API operations as requiring the backoffice OAuth token, so Swagger UI's "Authorize" button applies to them.
/// </summary>
public sealed class NewsBackOfficeSecurityRequirementsOperationFilter : BackOfficeSecurityRequirementsOperationFilterBase
{
    protected override string ApiName => NewsApiConfiguration.ApiName;
}
