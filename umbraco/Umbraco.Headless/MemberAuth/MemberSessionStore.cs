using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.Options;
using Umbraco.Cms.Core.Services;

namespace Umbraco.Headless.MemberAuth;

/// <summary>
/// Server-side member sessions with rotating refresh tokens. One row per session in Umbraco's key/value table.
/// Only a SHA-256 hash of the current refresh secret is stored. Presenting an older secret for a live session
/// revokes the whole session.
/// </summary>
public sealed class MemberSessionStore(IKeyValueService keyValues, IOptions<MemberAuthOptions> options)
{
    private const string KeyPrefix = "memberauth:session:";

    private sealed record Session(Guid MemberKey, string RefreshHash, long ExpiresAt, string? RevokedReason);

    public abstract record RotationResult;

    public sealed record Rotated(string SessionId, Guid MemberKey, string RefreshToken) : RotationResult;

    public sealed record Rejected(string Reason) : RotationResult;

    /// <summary>Starts a session and returns its id plus the refresh token ("{sessionId}.{secret}").</summary>
    public (string SessionId, string RefreshToken) Create(Guid memberKey)
    {
        var sessionId = Guid.NewGuid().ToString("N");
        var secret = NewSecret();
        var expires = DateTimeOffset.UtcNow.AddDays(options.Value.RefreshTokenDays).ToUnixTimeSeconds();
        keyValues.SetValue(KeyPrefix + sessionId, Serialize(new Session(memberKey, Hash(secret), expires, null)));
        return (sessionId, $"{sessionId}.{secret}");
    }

    /// <summary>Swaps a valid refresh token for a new one. Compare-and-swap, so two racing refreshes cannot both win.</summary>
    public RotationResult Rotate(string refreshToken)
    {
        if (!TryParse(refreshToken, out var sessionId, out var secret))
            return new Rejected("malformed");

        var key = KeyPrefix + sessionId;
        var json = keyValues.GetValue(key);
        if (Deserialize(json) is not { } session || !IsLive(session))
            return new Rejected("no active session");

        if (!CryptographicOperations.FixedTimeEquals(
                Convert.FromBase64String(session.RefreshHash), Convert.FromBase64String(Hash(secret))))
        {
            Revoke(sessionId, "refresh token reuse");
            return new Rejected("refresh token reuse");
        }

        var newSecret = NewSecret();
        var rotated = session with { RefreshHash = Hash(newSecret) };
        return keyValues.TrySetValue(key, json!, Serialize(rotated))
            ? new Rotated(sessionId, session.MemberKey, $"{sessionId}.{newSecret}")
            : new Rejected("concurrent refresh");
    }

    public bool IsActive(string sessionId)
        => Deserialize(keyValues.GetValue(KeyPrefix + sessionId)) is { } session && IsLive(session);

    public void Revoke(string sessionId, string reason)
    {
        var key = KeyPrefix + sessionId;
        if (Deserialize(keyValues.GetValue(key)) is { RevokedReason: null } session)
            keyValues.SetValue(key, Serialize(session with { RevokedReason = reason }));
    }

    /// <summary>The session id part of a refresh token, used by logout.</summary>
    public static string? SessionIdOf(string? refreshToken)
        => refreshToken is not null && TryParse(refreshToken, out var sessionId, out _) ? sessionId : null;

    private static bool IsLive(Session session)
        => session.RevokedReason is null && session.ExpiresAt > DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    private static bool TryParse(string token, out string sessionId, out string secret)
    {
        var parts = token.Split('.', 2);
        sessionId = parts[0];
        secret = parts.Length == 2 ? parts[1] : "";
        return parts.Length == 2 && Guid.TryParseExact(sessionId, "N", out _) && secret.Length > 0;
    }

    private static string NewSecret() => Base64Url(RandomNumberGenerator.GetBytes(32));

    private static string Hash(string secret)
        => Convert.ToBase64String(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret)));

    private static string Base64Url(byte[] bytes)
        => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static string Serialize(Session session) => JsonSerializer.Serialize(session);

    private static Session? Deserialize(string? json) => json is null ? null : JsonSerializer.Deserialize<Session>(json);
}
