using Loikka.Core.Models;

namespace Loikka.Core.Rules;

public sealed record SeasonStatistics(double? BestResult, double? AverageResult, int CompetitionCount, double? ImprovementPercent, double? Improvement);
public sealed record SeasonComparison(int Year, double BestResult);
public sealed record ProgressStatistics(Result? AllTimeBest, Result? SeasonBest, double Improvement, double Average, int Count, IReadOnlyList<Result> ChartResults);
public static class StatisticsRules
{
    public static IEnumerable<IGrouping<(bool Training, double? Weight, double? Height, double? Spacing), Result>>
        Series(IEnumerable<Result> results, Athlete athlete, Discipline discipline, int? year)
    {
        // Keep the entire history of each series for its all-time best and year-to-year comparison.
        return results.Where(r => r.AthleteId == athlete.Id && r.DisciplineId == discipline.Id &&
                (r.Type == "training" ? RecordRules.IsValid(r) && r.Value > 0 && double.IsFinite(r.Value) :
                    RecordRules.IsEligible(r, athlete, discipline)))
            .GroupBy(r =>
            {
                var equipment = RecordRules.Equipment(r, discipline);
                return (Training: r.Type == "training", equipment.Weight, equipment.Height, equipment.Spacing);
            })
            .Where(group => year is null || group.Any(r => RecordRules.Year(r) == year))
            .OrderBy(group => group.Key.Training).ThenBy(group => group.Key.Weight)
            .ThenBy(group => group.Key.Height).ThenBy(group => group.Key.Spacing);
    }

    public static double Best(IEnumerable<Result> rows, bool lower) => lower ? rows.Min(x => x.Value) : rows.Max(x => x.Value);
    public static SeasonStatistics Season(IEnumerable<Result> results, long athleteId, Discipline discipline, int year)
    {
        var valid = results.Where(x => x.AthleteId == athleteId && x.DisciplineId == discipline.Id && RecordRules.IsValid(x)).ToArray();
        var season = valid.Where(x => RecordRules.Year(x) == year).ToArray();
        if (season.Length == 0)
        {
            return new(null, null, 0, null, null);
        }

        var best = Best(season, discipline.LowerIsBetter);
        var previous = valid.Where(x => RecordRules.Year(x) == year - 1).ToArray();
        double? improvement = null;
        double? improvementPercent = null;
        if (previous.Length > 0)
        {
            var before = Best(previous, discipline.LowerIsBetter);
            var change = discipline.LowerIsBetter ? before - best : best - before;
            if (double.IsFinite(change))
            {
                improvement = change;
            }

            if (before != 0)
            {
                var percent = change / Math.Abs(before) * 100;
                if (double.IsFinite(percent))
                {
                    improvementPercent = percent;
                }
            }
        }

        return new(best, season.Average(x => x.Value), season.Count(x => x.Type == "competition"), improvementPercent, improvement);
    }

    public static ProgressStatistics Progress(IEnumerable<Result> results, long athleteId, Discipline discipline, int? year = null)
    {
        // Progress-tab eligibility includes empty legacy status, unlike the main statistics query.
        var disciplineResults = results.Where(x => x.AthleteId == athleteId && x.DisciplineId == discipline.Id &&
            x.Status is null or "" or "valid").ToArray();
        var valid = disciplineResults.Where(x => x.Value > 0);
        var lower = discipline.Unit == "time";
        var allTimeBest = disciplineResults.Where(x => x.Value != 0).MinBy(x => lower ? x.Value : -x.Value);
        var period = valid.Where(x => year is null || RecordRules.Year(x) == year).OrderBy(x => x.Date, StringComparer.Ordinal).ThenBy(x => x.Id).ToArray();
        var best = period.MinBy(x => lower ? x.Value : -x.Value);
        double improvement = 0;
        if (period.Length >= 2)
            improvement = lower ? period[0].Value - period[^1].Value : period[^1].Value - period[0].Value;
        return new(allTimeBest, best, improvement, period.Length == 0 ? 0 : period.Average(x => x.Value), period.Length, period);
    }

    public static IReadOnlyList<SeasonComparison> Comparison(IEnumerable<Result> results, long athleteId, Discipline discipline) => results.Where(x => x.AthleteId == athleteId && x.DisciplineId == discipline.Id && RecordRules.IsValid(x)).GroupBy(RecordRules.Year).Where(x => x.Key != 0).OrderBy(x => x.Key).TakeLast(4).Select(x => new SeasonComparison(x.Key, Best(x, discipline.LowerIsBetter))).ToArray();
    public static IReadOnlyList<SeasonComparison> ProgressComparison(IEnumerable<Result> results, long athleteId, Discipline discipline) => results.Where(x => x.AthleteId == athleteId && x.DisciplineId == discipline.Id).GroupBy(RecordRules.Year).Where(x => x.Key != 0).OrderByDescending(x => x.Key).Take(4).Select(x => new { Year = x.Key, Rows = x.Where(r => r.Value > 0 && r.Status is null or "" or "valid").ToArray() }).Where(x => x.Rows.Length > 0).OrderBy(x => x.Year).Select(x => new SeasonComparison(x.Year, Best(x.Rows, discipline.Unit == "time"))).ToArray();
}
