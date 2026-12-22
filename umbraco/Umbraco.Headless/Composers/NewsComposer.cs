using Umbraco.Cms.Core.Composing;
using Umbraco.Cms.Core.DependencyInjection;
using Umbraco.Headless.Configuration;
using Umbraco.Headless.Controllers.Filters;
using Umbraco.Headless.OpenApi;
using Umbraco.Headless.Services;
using Umbraco.Headless.Services.Interfaces;

namespace Umbraco.Headless.Composers;

/// <summary>
/// Registers the News management API. Picked up automatically by <c>.AddComposers()</c> in Program.cs.
/// </summary>
public sealed class NewsComposer : IComposer
{
    public void Compose(IUmbracoBuilder builder)
    {
        // Not validated on start: a missing key must not stop the backoffice, which is where the key is looked up.
        // NewsService reports a missing or invalid key when a NewsItem is created.
        builder.Services
            .AddOptions<NewsSettings>()
            .Bind(builder.Config.GetSection(NewsSettings.SectionName));

        builder.Services.AddScoped<INewsService, NewsService>();
        builder.Services.AddScoped<NewsApiExceptionFilter>();

        builder.Services.ConfigureOptions<ConfigureNewsApiSwaggerGenOptions>();
    }
}
