using System.Text.Json;
using Loikka.Core.Models;
using Loikka.Core.Rules;

namespace Loikka.Core.Data;

public sealed record SkillLimit(double A, double B, double C);

public static class SkillLimits
{
    private sealed record LimitData(
        Dictionary<string, Dictionary<long, SkillLimit>> Legacy,
        Dictionary<string, Dictionary<long, SkillLimit>> Current);

    private static readonly LimitData Data = ReadData();
    private static LimitData ReadData()
    {
        using var stream = typeof(SkillLimits).Assembly.GetManifestResourceStream("Loikka.Core.Data.SkillData.json")!;
        return JsonSerializer.Deserialize<LimitData>(stream, LegacyJson.Options)!;
    }

    public static SkillLimit? ForDiscipline(long disciplineId, int birthYear, int resultYear, string gender = "T")
    {
        var category = AgeRules.SkillCategory(birthYear, resultYear, gender);
        var limits = resultYear >= 2026 ? Data.Current : Data.Legacy;
        return category is null ? null : limits.GetValueOrDefault(category)?.GetValueOrDefault(disciplineId);
    }

    public static string? ForResult(Result result, Athlete athlete, Discipline discipline)
    {
        if (!RecordRules.IsEligible(result, athlete, discipline)) return null;
        int year = RecordRules.Year(result);
        int age = year - athlete.BirthYear;
        if (year >= 2026 && age is >= 8 and <= 13 && discipline.Id is 16 or 19 && !HasOfficialHurdles(result, age, discipline.Id)) return null;
        return CalculateMark(result.Value, discipline.Id, athlete.BirthYear, new DateOnly(year, 1, 1),
            discipline.LowerIsBetter, result.EquipmentWeight, athlete.Gender);
    }

    // A missing height or spacing does not reject the mark.
    private static bool HasOfficialHurdles(Result result, int age, long disciplineId)
    {
        bool validHeight = result.HurdleHeight is not double height || age switch
        {
            <= 9 => height is >= 40 and <= 50,
            <= 11 => SameMeasure(height, 60),
            _ => SameMeasure(height, 76.2)
        };
        double sprintSpacing = age <= 11 ? 6.5 : 7.5;
        double spacing = disciplineId == 19 ? 19 : sprintSpacing;
        return validHeight && (result.HurdleSpacing is not double actual || SameMeasure(actual, spacing));
    }

    public static string? CalculateMark(double value, long disciplineId, int birthYear, DateOnly date,
        bool lowerIsBetter, double? equipmentWeight, string gender = "T")
    {
        var limit = ForDiscipline(disciplineId, birthYear, date.Year, gender);
        if (limit is null || !double.IsFinite(value) || value <= 0) return null;
        var requiredWeight = RequiredWeight(disciplineId, date.Year - birthYear, gender);
        if (requiredWeight is double required && !(equipmentWeight is double weight && SameMeasure(weight, required))) return null;
        if (lowerIsBetter ? value <= limit.A : value >= limit.A) return "A";
        if (lowerIsBetter ? value <= limit.B : value >= limit.B) return "B";
        if (lowerIsBetter ? value <= limit.C : value >= limit.C) return "C";
        return null;
    }

    // Official measures differ by far more than this, so it only absorbs floating point error.
    private static bool SameMeasure(double left, double right) => Math.Abs(left - right) < 0.001;

    // Javelin is stored in grams, other implements in kilograms.
    private static double? RequiredWeight(long disciplineId, int age, string gender)
    {
        bool boy = gender == "P";
        return disciplineId switch
        {
            26 => ShotWeight(age, boy),
            27 => DiscusWeight(age, boy),
            28 => boy && age >= 14 ? 600 : 400,
            29 => HammerWeight(age, boy),
            _ => null
        };
    }

    // From the age of 12 the shot weighs the same as the hammer.
    private static double ShotWeight(int age, bool boy)
    {
        if (age >= 12) return HammerWeight(age, boy);
        return boy && age >= 10 ? 2.5 : 2;
    }

    private static double DiscusWeight(int age, bool boy)
    {
        if (age >= 14) return boy ? 1 : 0.75;
        return boy && age >= 12 ? 0.75 : 0.6;
    }

    private static double HammerWeight(int age, bool boy)
    {
        if (age >= 14) return boy ? 4 : 3;
        return boy && age >= 12 ? 3 : 2.5;
    }
}
