using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using Umbraco.Cms.Core.Security;

namespace Umbraco.Headless.MemberAuth;

/// <summary>Issues the short-lived member access token (HMAC-SHA256 JWT).</summary>
public sealed class MemberTokenService(IOptions<MemberAuthOptions> options)
{
    public const string SessionIdClaim = "sid";
    public const string RoleClaim = "role";

    public (string Token, int ExpiresInSeconds) CreateAccessToken(MemberIdentityUser member, IEnumerable<string> groups, string sessionId)
    {
        var settings = options.Value;
        var now = DateTime.UtcNow;
        var descriptor = new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = now,
            NotBefore = now,
            Expires = now.AddMinutes(settings.AccessTokenMinutes),
            SigningCredentials = new SigningCredentials(settings.CreateSigningKey(), SecurityAlgorithms.HmacSha256),
            Claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = member.Key.ToString(),
                [SessionIdClaim] = sessionId,
                [JwtRegisteredClaimNames.Name] = member.Name ?? "",
                [JwtRegisteredClaimNames.Email] = member.Email ?? "",
                [RoleClaim] = groups.ToArray(),
            },
        };

        return (new JsonWebTokenHandler().CreateToken(descriptor), settings.AccessTokenMinutes * 60);
    }
}
