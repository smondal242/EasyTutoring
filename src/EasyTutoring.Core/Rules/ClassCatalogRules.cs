namespace EasyTutoring.Core.Rules;

/// <summary>
/// The one place that decides which year levels exist and which subjects a new centre starts with.
/// A class teaches exactly one year level (Kindergarten = 0, then Year 1 to Year 12), so a class always reads "Year 6 Maths".
/// </summary>
public static class YearRules
{
    public const int Kindergarten = 0;
    public const int Min = 0;
    public const int Max = 12;

    public static bool IsValid(int year) => year is >= Min and <= Max;

    /// <summary>"Kindergarten" or "Year 6".</summary>
    public static string Label(int year) => year == Kindergarten ? "Kindergarten" : $"Year {year}";

    public static IEnumerable<int> All => Enumerable.Range(Min, Max - Min + 1);
}

public static class SubjectRules
{
    public const int MaxNameLength = 60;

    /// <summary>The subjects every new centre starts with. The owner can add, rename and archive them.</summary>
    public static readonly IReadOnlyList<string> Defaults =
        ["Maths", "English", "Science", "Reading", "Writing", "Coding", "Test preparation"];

    /// <summary>
    /// Maps the common spellings of a default subject onto it ("Math", "Mathematics" and "maths" are all "Maths"), so existing
    /// free-text subjects land on one entry. Anything else is kept as typed (trimmed). The migration that introduced the subject
    /// list does the same mapping in SQL: keep the two in step.
    /// </summary>
    public static string Canonical(string? raw)
    {
        var name = (raw ?? "").Trim();
        if (name.Length == 0) return "";
        foreach (var d in Defaults)
            if (string.Equals(d, name, StringComparison.OrdinalIgnoreCase)) return d;
        return name.ToLowerInvariant() is "math" or "mathematics" or "mathematic" ? "Maths" : name;
    }
}
