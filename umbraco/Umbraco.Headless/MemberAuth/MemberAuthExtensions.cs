using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;

namespace Umbraco.Headless.MemberAuth;

public static class MemberAuthExtensions
{
    /// <summary>Authentication scheme for member access tokens. Not the default scheme, so Umbraco's own is untouched.</summary>
    public const string Scheme = "MemberJwt";

    /// <summary>Root of the member API (auth, teasers, desk, and member admin).</summary>
    public const string ApiPrefix = "/api/v1";

    private const string AuthPrefix = ApiPrefix + "/auth";
    private const string CorsPolicyName = "MemberApi";

    public static IServiceCollection AddMemberAuth(this IServiceCollection services, IConfiguration configuration)
    {
        IConfigurationSection section = configuration.GetSection(MemberAuthOptions.Section);
        services.Configure<MemberAuthOptions>(section);
        var settings = section.Get<MemberAuthOptions>() ?? new MemberAuthOptions();
        SymmetricSecurityKey signingKey = settings.CreateSigningKey();

        services.AddSingleton<MemberSessionStore>();
        services.AddSingleton<MemberTokenService>();

        services.AddAuthentication().AddJwtBearer(Scheme, options =>
        {
            options.MapInboundClaims = false;
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidIssuer = settings.Issuer,
                ValidAudience = settings.Audience,
                IssuerSigningKey = signingKey,
                NameClaimType = "name",
                RoleClaimType = MemberTokenService.RoleClaim,
                ClockSkew = TimeSpan.FromSeconds(30),
            };
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    var sessionId = context.Principal?.FindFirst(MemberTokenService.SessionIdClaim)?.Value;
                    var sessions = context.HttpContext.RequestServices.GetRequiredService<MemberSessionStore>();
                    if (sessionId is null || !sessions.IsActive(sessionId))
                        context.Fail("Session is no longer active.");
                    return Task.CompletedTask;
                },
            };
        });

        // A limiter on an Umbraco branch does not see these routes, so the limiter is global and keyed by path.
        services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
                HttpMethods.IsPost(context.Request.Method)
                && context.Request.Path.StartsWithSegments(AuthPrefix)
                && !context.Request.Path.StartsWithSegments(AuthPrefix + "/logout")
                    ? RateLimitPartition.GetFixedWindowLimiter(
                        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) })
                    : RateLimitPartition.GetNoLimiter("unlimited"));
        });

        var origins = configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
        services.AddCors(options => options.AddPolicy(CorsPolicyName, policy => policy
            .WithOrigins(origins)
            .WithMethods("GET", "POST", "PUT", "DELETE")
            .WithHeaders("Content-Type", "Authorization", "Accept-Language")
            .AllowCredentials()));

        return services;
    }

    /// <summary>CORS for the member API, plus the auth rate limiter. Call before Umbraco boots.</summary>
    public static IApplicationBuilder UseMemberAuthPipeline(this IApplicationBuilder app)
        => app
            .UseWhen(context => context.Request.Path.StartsWithSegments(ApiPrefix), branch => branch.UseCors(CorsPolicyName))
            .UseRateLimiter();
}
