using EasyTutoring.Core.Rules;

namespace EasyTutoring.Core.Tests;

public class SlugRulesTests
{
    [Theory]
    [InlineData("sunrise")]
    [InlineData("sunrise-tutoring")]
    [InlineData("young-minds-2")]
    [InlineData("abc")]
    public void Accepts_ordinary_slugs(string slug) => Assert.Null(SlugRules.Validate(slug));

    [Theory]
    [InlineData("ab")]                       // too short
    [InlineData("-abc")]                     // leading hyphen (not a valid subdomain label)
    [InlineData("abc-")]                     // trailing hyphen
    [InlineData("a--b")]                     // double hyphen
    [InlineData("Sunrise")]                  // not normalised: callers lowercase first
    [InlineData("sun rise")]
    [InlineData("sun_rise")]
    [InlineData("sunrise.com")]              // dots would look like file names and sub-subdomains
    [InlineData("a/b")]
    public void Rejects_slugs_that_would_not_work_as_a_path_or_subdomain(string slug) => Assert.NotNull(SlugRules.Validate(slug));

    [Fact]
    public void Rejects_names_the_app_uses_itself()
    {
        foreach (var reserved in new[] { "login", "platform", "api", "admin", "assets", "health", "www" })
            Assert.NotNull(SlugRules.Validate(reserved));
    }

    [Fact]
    public void Rejects_slugs_longer_than_40_characters() => Assert.NotNull(SlugRules.Validate(new string('a', 41)));

    [Theory]
    [InlineData("Young Minds Academy", "young-minds-academy")]
    [InlineData("  Sunrise Tutoring (Chatswood) ", "sunrise-tutoring-chatswood")]
    [InlineData("Café Étude & Co.", "cafe-etude-co")]
    public void Suggests_a_slug_from_a_centre_name(string name, string expected) => Assert.Equal(expected, SlugRules.FromName(name));

    [Fact]
    public void Suggested_slug_is_never_longer_than_the_limit_or_edged_with_hyphens()
    {
        var slug = SlugRules.FromName(new string('a', 39) + " bbbb");
        Assert.True(slug.Length <= SlugRules.MaxLength);
        Assert.False(slug.EndsWith('-'));
    }

    [Fact]
    public void Normalise_trims_and_lowercases() => Assert.Equal("young-minds", SlugRules.Normalise("  Young-Minds "));
}
