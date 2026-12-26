using Loikka.Core.Models;
using Loikka.Core.Data;
using Loikka.Core.Rules;
using Loikka_App.Services;
using Loikka_App.Controls;
using Microsoft.UI.Xaml.Controls;

namespace Loikka_App.Pages;

public sealed partial class StatisticsPage : NativePage
{
    public StatisticsPage(AppSession session) : base(session, "Statistics", "Tilastot")
    {
    }

    protected override async Task Load(int request)
    {
        var (athletes, results, goals, disciplines) = await Session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetResultsAsync(),
            await db.GetGoalsAsync(),
            await db.GetDisciplinesAsync()));
        if (!IsCurrent(request))
        {
            return;
        }

        results = RecordRules.Recalculate(results, athletes, disciplines);
        Body.Children.Clear();
        if (athletes.Count == 0)
        {
            Empty("Lisää urheilija ja tuloksia nähdäksesi tilastot.");
            return;
        }

        var athlete = Ui.Select("Urheilija", Ui.Choices(athletes), null, "StatsAthlete");
        var discipline = Ui.Select("Laji", [], null, "StatsDiscipline");
        var season = Ui.Select("Kausi", [], null, "StatsSeason");
        Body.Children.Add(Ui.Columns((athlete, 1.25), (discipline, 1), (season, .65)));
        var host = new StackPanel
        {
            Spacing = 16
        };
        Body.Children.Add(host);
        var eligible = results.Where(RecordRules.IsValid).ToList();
        bool updating = false;
        void Seasons()
        {
            updating = true;
            var (athleteId, disciplineId) = (Ui.Id(athlete), Ui.Id(discipline));
            Ui.Fill(season, Ui.Choices(eligible.Where(r => r.AthleteId == athleteId && r.DisciplineId == disciplineId).Select(r => r.Date[..4]).Distinct().OrderDescending()), null);
            updating = false;
            Draw();
        }

        void Events()
        {
            updating = true;
            long athleteId = Ui.Id(athlete);
            var ids = eligible.Where(r => r.AthleteId == athleteId).Select(r => r.DisciplineId).ToHashSet();
            Ui.Fill(discipline, Ui.Choices(disciplines.Where(d => ids.Contains(d.Id))), null);
            updating = false;
            Seasons();
        }

        void Draw()
        {
            if (updating)
            {
                return;
            }

            DrawStatistics(host, results, disciplines, goals, athletes.First(a => a.Id == Ui.Id(athlete)), Ui.Id(discipline), Ui.Key(season));
        }

        athlete.SelectionChanged += (_, _) => Events();
        discipline.SelectionChanged += (_, _) =>
        {
            if (!updating)
            {
                Seasons();
            }
        };
        season.SelectionChanged += (_, _) => Draw();
        Events();
    }

    private static string Award(Result r)
    {
        if (r.IsNationalRecord) return "Suomen ennätys";
        if (r.IsPersonalBest) return "Oma ennätys";
        return r.IsSeasonBest ? "Kauden paras" : "";
    }

    internal static NativeChart ProgressChart(IEnumerable<Result> results, Discipline discipline, double? personalBest = null, bool compact = false)
    {
        var points = results.Select(r =>
        {
            var value = Ui.Value(r.Value, discipline);
            var award = Award(r);
            string date = Ui.Date(r.Date);
            return new ChartPoint(compact ? date[..(date.LastIndexOf('.') + 1)] : date, r.Value,
                Ui.Join($"{date}: {value}", award), compact ? value : award);
        }).ToList();
        return new NativeChart(points, discipline.LowerIsBetter, personalBest: personalBest, unit: Ui.Unit(discipline), compact: compact);
    }

    internal static NativeChart SeasonChart(IReadOnlyList<SeasonComparison> seasons, Discipline discipline, bool lower)
    {
        var points = seasons.Select(s => new ChartPoint(s.Year.ToString(), s.BestResult,
            $"{s.Year}: {Ui.Value(s.BestResult, discipline)}")).ToList();
        return new NativeChart(points, lower, bar: true, unit: Ui.Unit(discipline));
    }

    private static void DrawStatistics(StackPanel host, List<Result> results, List<Discipline> disciplines, List<Goal> goals, Athlete athlete, long disciplineId, string season)
    {
        host.Children.Clear();
        var d = disciplines.FirstOrDefault(d => d.Id == disciplineId);
        if (d is null || !int.TryParse(season, out int year))
        {
            host.Children.Add(Ui.Text("Ei tuloksia valitulle urheilijalle."));
            return;
        }

        foreach (var group in StatisticsRules.Series(results, athlete, d, year))
        {
            var label = SeriesLabel(group.First(), d);
            if (label.Length > 0) host.Children.Add(Ui.Section(label));
            DrawSeries(host, group.ToList(), d, athlete, year, goals);
        }
        if (host.Children.Count == 0) host.Children.Add(Ui.Text("Ei vertailukelpoisia tuloksia tällä kaudella."));
    }

    internal static string SeriesLabel(Result result, Discipline discipline)
    {
        var labels = new List<string>();
        if (result.Type == "training") labels.Add("Harjoitukset");
        if (discipline.Category == "throws")
        {
            string unit = discipline.Id == 28 ? "g" : "kg";
            labels.Add(result.EquipmentWeight is double weight ? $"{weight.ToString(Ui.Finnish)} {unit}" : "Paino puuttuu");
        }
        if (discipline.Category == "hurdles")
        {
            labels.Add(result.HurdleHeight is double height ? $"Aidat {height.ToString(Ui.Finnish)} cm" : "Aitakorkeus puuttuu");
            if (result.HurdleSpacing is double spacing) labels.Add($"Aitaväli {spacing.ToString(Ui.Finnish)} m");
        }
        return Ui.Join(labels.ToArray());
    }

    private static void DrawSeries(StackPanel host, List<Result> results, Discipline d, Athlete athlete, int year, List<Goal> goals)
    {
        long athleteId = athlete.Id;
        var stats = StatisticsRules.Season(results, athleteId, d, year);
        string Format(double? value) => value.HasValue ? Ui.Value(value.Value, d) : "–";
        var progress = StatisticsRules.Progress(results, athleteId, d, year);
        string change = AthleteDetailPage.ChangeLabel(d, progress);
        var summary = Ui.Columns((Ui.Metric("Paras", Format(stats.BestResult), "StatsBest"), 1),
            (Ui.Metric("Keskiarvo", Format(stats.AverageResult), "StatsAverage"), 1),
            (Ui.Metric("Kehitys kaudella", change, "StatsChange"), 1.6),
            (Ui.Metric("Kilpailuja", stats.CompetitionCount.ToString(), "StatsCount"), 1));
        host.Children.Add(summary);
        if (stats.Improvement is double improvement)
        {
            var direction = improvement switch { > 0 => "Parannus", < 0 => "Heikennys", _ => "Ei muutosta" };
            var percent = stats.ImprovementPercent is double value
                ? $"{value.ToString("+0.0;-0.0;0.0", Ui.Finnish)} %"
                : "prosenttimuutos ei saatavilla";
            host.Children.Add(Ui.Text($"{direction} edelliseen kalenterikauteen: {Format(Math.Abs(improvement))} ({percent})"));
        }

        var pb = results.FirstOrDefault(r => r.IsPersonalBest)?.Value;
        var chart = ProgressChart(progress.ChartResults, d, pb);
        var lines = new StackPanel { Spacing = 6 };
        if (pb is double record) lines.Children.Add(Ui.Secondary("Katkoviiva näyttää oman ennätyksen " + Format(record)));
        var target = goals.Where(g => g.Status == "active" && g.DisciplineId == d.Id && g.AthleteId == athleteId && g.TargetValue > 0)
            .OrderBy(g => g.TargetDate).FirstOrDefault();
        if (target is not null)
        {
            var showGoal = Ui.Check(lines, "Näytä tavoite " + Format(target.TargetValue));
            showGoal.Checked += (_, _) => chart.Goal(target.TargetValue);
            showGoal.Unchecked += (_, _) => chart.Goal(null);
        }
        var example = results.First(r => RecordRules.Year(r) == year);
        var limits = SkillLimits.ForDiscipline(d.Id, athlete.BirthYear, year, athlete.Gender);
        if (limits is not null && SkillLimits.ForResult(example with { Value = limits.A }, athlete, d) is not null)
        {
            var showMarks = Ui.Check(lines, $"Näytä taitomerkkirajat (A {Format(limits.A)}, B {Format(limits.B)}, C {Format(limits.C)})");
            showMarks.Checked += (_, _) => chart.Limits([limits.A, limits.B, limits.C]);
            showMarks.Unchecked += (_, _) => chart.Limits([]);
        }
        lines.Children.Add(chart);
        host.Children.Add(lines);
        var seasons = new StackPanel { Spacing = 8 };
        seasons.Children.Add(Ui.Section("Kausivertailu"));
        seasons.Children.Add(SeasonChart(StatisticsRules.Comparison(results, athleteId, d), d, d.LowerIsBetter));
        host.Children.Add(seasons);
    }
}
