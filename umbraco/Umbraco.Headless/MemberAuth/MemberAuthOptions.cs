using Microsoft.IdentityModel.Tokens;

namespace Umbraco.Headless.MemberAuth;

/// <summary>Settings under <c>MemberAuth</c> for site-visitor (member) JWT authentication.</summary>
public sealed class MemberAuthOptions
{
    public const string Section = "MemberAuth";

    public string Issuer { get; set; } = "umbra";

    public string Audience { get; set; } = "umbra-front";

    /// <summary>Base64 HMAC key, at least 32 bytes. Set per environment, for example MemberAuth__SigningKey.</summary>
    public string SigningKey { get; set; } = "";

    public int AccessTokenMinutes { get; set; } = 15;

    public int RefreshTokenDays { get; set; } = 7;

    /// <summary>Umbraco member type that sign-ups are created as.</summary>
    public string MemberTypeAlias { get; set; } = "Member";

    /// <summary>Member group every sign-up joins. Protect content with this group to make it members-only.</summary>
    public string MemberGroup { get; set; } = "Members";

    /// <summary>
    /// Emails that receive the site Admin role on login or sign-up, so the first Admin can be created
    /// without the backoffice. Leave empty once an Admin exists.
    /// </summary>
    public string[] BootstrapAdmins { get; set; } = [];

    /// <summary>Fails closed: a missing or short key stops startup instead of issuing weak tokens.</summary>
    public SymmetricSecurityKey CreateSigningKey()
    {
        byte[] key;
        try
        {
            key = Convert.FromBase64String(SigningKey);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"{Section}:SigningKey must be base64.");
        }

        if (key.Length < 32)
            throw new InvalidOperationException($"{Section}:SigningKey must be at least 32 bytes.");

        return new SymmetricSecurityKey(key);
    }
}
