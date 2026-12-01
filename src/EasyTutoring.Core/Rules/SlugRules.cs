using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace EasyTutoring.Core.Rules;

/// <summary>
/// What a centre's web address (slug) may be. Today it is a path (localhost:5173/sunrise); later a subdomain
/// (sunrise.easytutoring.com.au), so the rules are the stricter of the two: a valid DNS label, and never a name the
/// app itself uses as a top-level route or file.
/// </summary>
public static partial class SlugRules
{
    public const int MinLength = 3;
    public const int MaxLength = 40;

    /// <summary>Names that would collide with routes, static files or common subdomains.</summary>
    public static readonly IReadOnlySet<string> Reserved = new HashSet<string>(StringComparer.Ordinal)
    {
        "login", "logout", "platform", "api", "admin", "assets", "health", "openapi", "auth", "www", "app",
        "support", "help", "status", "signup", "register", "settings", "account", "static", "icons",
        "centre", "centres", "mail", "docs", "blog", "billing", "dashboard", "root", "easytutoring",
    };

    [GeneratedRegex("^[a-z0-9]+(-[a-z0-9]+)*$")]
    private static partial Regex Allowed();

    public static string Normalise(string? slug) => (slug ?? "").Trim().ToLowerInvariant();

    /// <summary>Null when the (already normalised) slug is acceptable, otherwise a message to show the user.</summary>
    public static string? Validate(string slug)
    {
        if (slug.Length < MinLength || slug.Length > MaxLength || !Allowed().IsMatch(slug))
            return $"Use {MinLength} to {MaxLength} lowercase letters, numbers or single hyphens, for example sunrise-tutoring.";
        if (Reserved.Contains(slug))
            return "That web address is reserved. Please choose another.";
        return null;
    }

    /// <summary>A suggested slug for a centre name: "Young Minds Academy" becomes "young-minds-academy".</summary>
    public static string FromName(string name)
    {
        var decomposed = name.Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder();
        foreach (var ch in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(ch) == UnicodeCategory.NonSpacingMark) continue;
            var c = char.ToLowerInvariant(ch);
            sb.Append(c is >= 'a' and <= 'z' or >= '0' and <= '9' ? c : '-');
        }
        var slug = Regex.Replace(sb.ToString(), "-{2,}", "-").Trim('-');
        if (slug.Length > MaxLength) slug = slug[..MaxLength].Trim('-');
        return slug;
    }
}
