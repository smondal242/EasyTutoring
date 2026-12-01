using EasyTutoring.Core.Rules;

namespace EasyTutoring.Core.Tests;

public class ClassCatalogRulesTests
{
    [Theory]
    [InlineData(0, "Kindergarten")]
    [InlineData(1, "Year 1")]
    [InlineData(6, "Year 6")]
    [InlineData(12, "Year 12")]
    public void Year_labels_read_the_way_families_say_them(int year, string label) => Assert.Equal(label, YearRules.Label(year));

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(12, true)]
    [InlineData(13, false)]
    public void Only_kindergarten_to_year_12_exist(int year, bool valid) => Assert.Equal(valid, YearRules.IsValid(year));

    [Fact]
    public void There_are_thirteen_year_levels() => Assert.Equal(Enumerable.Range(0, 13), YearRules.All);

    [Theory]
    [InlineData("Maths", "Maths")]
    [InlineData("maths", "Maths")]
    [InlineData("Math", "Maths")]
    [InlineData(" mathematics ", "Maths")]
    [InlineData("ENGLISH", "English")]
    [InlineData("Chinese", "Chinese")]            // not a default: kept as typed
    [InlineData("  Piano  ", "Piano")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Common_spellings_fold_onto_one_subject(string? raw, string expected) => Assert.Equal(expected, SubjectRules.Canonical(raw));

    [Fact]
    public void Default_subjects_do_not_repeat_themselves()
        => Assert.Equal(SubjectRules.Defaults.Count, SubjectRules.Defaults.Select(d => d.ToLowerInvariant()).Distinct().Count());
}
