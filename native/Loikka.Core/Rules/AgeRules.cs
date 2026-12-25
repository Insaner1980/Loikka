namespace Loikka.Core.Rules;

public static class AgeRules
{
    public static string DisplayCategory(int birthYear, int year, string gender = "T")
    {
        int age = year - birthYear;
        if (age < 0) return "–";
        if (age < 3) return $"{age}v";
        return DisciplineCategory(birthYear, year, gender);
    }

    public static string DisciplineCategory(int birthYear, int year, string gender = "T")
    {
        int age = year - birthYear;
        if (age <= 15) return $"{gender}{Math.Max(3, age)}";
        var adult = gender == "P" ? "M" : "N";
        return age switch
        {
            <= 17 => adult + "17",
            <= 19 => adult + "19",
            <= 22 => adult + "22",
            _ => adult
        };
    }

    public static string? SkillCategory(int birthYear, int year, string gender = "T")
    {
        int age = year - birthYear;
        if (year < 2014 || age < (year < 2025 ? 9 : 8) || age > (year < 2026 ? 15 : 13))
            return null;
        return $"{gender}{age}";
    }
}
