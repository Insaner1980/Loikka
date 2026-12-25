using Loikka.Core.Models;
using System.Globalization;
namespace Loikka.Core.Rules;

public static class RecordRules
{
    public static bool MeasuresWind(string name) => name is
        "40m" or "60m" or "100m" or "150m" or "200m" or "60m aj" or "80m aj" or "100m aj" or "110m aj" or "200m aj" or
        "40 m" or "60 m" or "100 m" or "150 m" or "200 m" or "60 m aidat" or "80 m aidat" or
        "100 m aidat" or "110 m aidat" or "200 m aidat" or "Pituus" or "Kolmiloikka";

    public static bool IsWindAssisted(double? wind, string disciplineName, int birthYear, int resultYear) =>
        (resultYear >= 2027 || resultYear - birthYear >= 14) && wind > 2 && MeasuresWind(disciplineName);

    public static bool IsValid(Result result) => result.Status is null or "valid";

    public static string? MedalType(Result result) => result.Type != "competition" || !IsValid(result) ? null :
        result.Placement switch { 1 => "gold", 2 => "silver", 3 => "bronze", _ => null };

    public static int Year(Result result) =>
        DateOnly.TryParseExact(result.Date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date.Year : 0;

    public static bool IsEligible(Result result, Athlete athlete, Discipline discipline)
    {
        int year = Year(result);
        if (!IsValid(result) || result.Type == "training" || result.Value <= 0 ||
            !double.IsFinite(result.Value) || year == 0 || year < athlete.BirthYear) return false;
        if (result.CompetitionLevel == "hallikisat" || !MeasuresWind(discipline.Name)) return true;
        if (year >= 2027 && year - athlete.BirthYear is 12 or 13 && result.Wind is null) return false;
        return !IsWindAssisted(result.Wind, discipline.Name, athlete.BirthYear, year);
    }

    public static (double? Weight, double? Height, double? Spacing) Equipment(Result result, Discipline discipline) =>
        discipline.Category switch
        {
            "throws" => (result.EquipmentWeight, null, null),
            "hurdles" => (null, result.HurdleHeight, result.HurdleSpacing),
            _ => default
        };

    public static List<Result> Recalculate(IEnumerable<Result> results, IEnumerable<Athlete> athletes, IEnumerable<Discipline> disciplines)
    {
        var athleteById = athletes.ToDictionary(x => x.Id);
        var disciplineById = disciplines.ToDictionary(x => x.Id);
        var output = results.Select(x => x with { }).ToList();
        // Unknown legacy relationships retain their existing flags for a separate migration report.
        var known = output.Where(x => athleteById.ContainsKey(x.AthleteId) && disciplineById.ContainsKey(x.DisciplineId));
        var groups = known.GroupBy(x => (x.AthleteId, x.DisciplineId, Equipment(x, disciplineById[x.DisciplineId])));
        foreach (var group in groups)
        {
            var discipline = disciplineById[group.Key.DisciplineId];
            foreach (var result in group) { result.IsPersonalBest = false; result.IsSeasonBest = false; }
            var eligible = group.Where(x => IsEligible(x, athleteById[x.AthleteId], discipline));
            var ordered = eligible.OrderBy(x => discipline.LowerIsBetter ? x.Value : -x.Value)
                .ThenBy(x => x.Date, StringComparer.Ordinal).ThenBy(x => x.Id).ToArray();
            if (ordered.Length == 0) continue;
            ordered[0].IsPersonalBest = true;
            foreach (var season in ordered.GroupBy(Year)) season.First().IsSeasonBest = true;
        }
        return output;
    }
}
