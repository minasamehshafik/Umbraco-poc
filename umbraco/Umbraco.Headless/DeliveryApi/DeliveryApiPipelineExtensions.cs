namespace Umbraco.Headless.DeliveryApi;

public static class DeliveryApiPipelineExtensions
{
    public const string DeliveryApiPrefix = "/umbraco/delivery/api";

    private const string CorsPolicyName = "DeliveryApi";

    public static IServiceCollection AddDeliveryApiCors(this IServiceCollection services, IConfiguration configuration)
    {
        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        return services.AddCors(options => options.AddPolicy(CorsPolicyName, policy => policy
            .WithOrigins(origins)
            .WithMethods("GET")
            .WithHeaders("Api-Key", "Accept-Language", "Start-Item", "Authorization")));
    }

    /// <summary>
    /// CORS and the preview guard for Delivery API requests. Umbraco authenticates /umbraco/* itself,
    /// so this branch adds no authentication of its own. The member JWT is read later by the access service.
    /// </summary>
    public static IApplicationBuilder UseDeliveryApiPipeline(this IApplicationBuilder app)
        => app.UseWhen(
            context => context.Request.Path.StartsWithSegments(DeliveryApiPrefix),
            branch => branch
                .UseCors(CorsPolicyName)
                .UseMiddleware<DeliveryApiPreviewGuardMiddleware>());
}
