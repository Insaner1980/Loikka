using Loikka.Core.Models;
using Loikka.Core.Rules;
using Loikka_App.Services;
using Loikka_App.Controls;
using Microsoft.UI.Xaml.Controls;

namespace Loikka_App.Pages;

internal sealed record GoalRow(long Id, string Person, string Event, string Target, string Subtitle, Goal Source, double Progress)
    : DisplayRow(Id, Ui.Join(Person, Event, Target), Subtitle, Source);

public sealed partial class GoalsPage : NativePage
{
    internal const string ActiveKey = "active";
    internal const string AchievedKey = "achieved";
    private const string AbandonedKey = "abandoned";
    public GoalsPage(AppSession session) : base(session, "Goals", "Tavoitteet")
    {
        Command("Lisää tavoite", Symbol.Add, Add, "AddGoal");
        DeleteCommands("Poista tavoitteet?", count => $"Poistetaan {count} valittua tavoitetta.",
            (db, ids) => db.DeleteGoalsAsync(ids));
    }

    private void Add() => Open(() => GoalEditor.Show(Session));
    protected override async Task Load(int request)
    {
        var (goals, results, athletes, disciplines) = await Session.Run(async db => (
            await db.GetGoalsAsync(),
            await db.GetResultsAsync(),
            await db.GetAthletesAsync(),
            await db.GetDisciplinesAsync()));
        if (!IsCurrent(request))
        {
            return;
        }

        Body.Children.Clear();
        var filter = Ui.Select("Urheilija", Ui.Choices(athletes, "Kaikki urheilijat"), "", "GoalAthleteFilter");
        var status = Ui.Select("Tila", new[] { new Choice(ActiveKey, "Aktiiviset"), new Choice(AchievedKey, "Saavutetut"), new Choice("all", "Kaikki") }, "all", "GoalStatusFilter");
        var filters = Ui.Columns((filter, 1), (status, 1));
        filters.MaxWidth = 680;
        filter.MinWidth = status.MinWidth = 200;
        filters.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;
        Body.Children.Add(filters);
        var host = new StackPanel
        {
            Spacing = 8
        };
        Body.Children.Add(host);
        var rows = Rows(goals, athletes, results, disciplines).ToList();
        void Draw()
        {
            var athleteId = Ui.Id(filter);
            var filtered = rows.Where(r => athleteId == 0 || r.Source.AthleteId == athleteId).ToLookup(r => r.Source.Status);
            host.Children.Clear();
            ListView? active = null, achieved = null, abandoned = null;
            if (Ui.Key(status) != AchievedKey)
            {
                host.Children.Add(Ui.Section("Aktiiviset tavoitteet"));
                active = Ui.List(filtered[ActiveKey], "GoalRow");
                if (active.Items.Count == 0)
                {
                    host.Children.Add(Ui.Secondary("Ei aktiivisia tavoitteita."));
                }

                host.Children.Add(active);
            }

            if (Ui.Key(status) != ActiveKey)
            {
                achieved = Ui.List(filtered[AchievedKey], "AchievedGoal");
                AddAchievedGoals(host, achieved, Ui.Key(status));
            }

            if (Ui.Key(status) == "all")
            {
                abandoned = Ui.List(filtered[AbandonedKey], "AbandonedGoal");
                if (abandoned.Items.Count > 0)
                {
                    host.Children.Add(Ui.Expander($"Hylätyt tavoitteet ({abandoned.Items.Count})", abandoned));
                }
            }
            SelectionCommands(active, achieved, abandoned);
        }

        filter.SelectionChanged += (_, _) => Draw();
        status.SelectionChanged += (_, _) => Draw();
        Draw();
    }

    internal static IEnumerable<GoalRow> Rows(IEnumerable<Goal> goals, IReadOnlyList<Athlete> athletes, IReadOnlyList<Result> results, IReadOnlyList<Discipline> disciplines)
    {
        var people = athletes.ToDictionary(a => a.Id);
        var events = disciplines.ToDictionary(d => d.Id);
        var best = results.Where(RecordRules.IsValid).GroupBy(r => (r.AthleteId, r.DisciplineId))
            .Where(g => events.ContainsKey(g.Key.DisciplineId))
            .ToDictionary(g => g.Key, g => (double?)StatisticsRules.Best(g, events[g.Key.DisciplineId].LowerIsBetter));
        return goals.Where(g => events.ContainsKey(g.DisciplineId))
            .Select(g => Row(g, people.GetValueOrDefault(g.AthleteId), events[g.DisciplineId], best.GetValueOrDefault((g.AthleteId, g.DisciplineId))))
            .OrderByDescending(r => r.Progress);
    }

    private static GoalRow Row(Goal g, Athlete? a, Discipline d, double? best)
    {
        double progress = GoalRules.Progress(g, best);
        double? remaining = GoalRules.Remaining(g, best);
        var deadline = string.IsNullOrWhiteSpace(g.TargetDate) ? null : "Tavoitepäivä " + Ui.Date(g.TargetDate);
        var state = g.Status switch
        {
            AchievedKey => "Saavutettu " + Ui.Date(g.AchievedAt),
            AbandonedKey => "Hylätty",
            _ => progress.ToString("0", Ui.Finnish) + " %"
        };
        var current = best.HasValue ? "Paras " + Ui.Value(best.Value, d) : "Ei tuloksia";
        return new GoalRow(g.Id, Ui.Name(a), d.Name, Ui.Value(g.TargetValue, d),
            Ui.Join(state, current,
                remaining.HasValue && g.Status == ActiveKey ? "Jäljellä " + Ui.Value(remaining.Value, d) : null,
                deadline), g, progress);
    }

    private static void AddAchievedGoals(StackPanel host, ListView achieved, string status)
    {
        if (status == AchievedKey)
        {
            host.Children.Add(Ui.Section("Saavutetut tavoitteet"));
            if (achieved.Items.Count == 0)
            {
                host.Children.Add(Ui.Text("Ei saavutettuja tavoitteita."));
            }

            host.Children.Add(achieved);
        }
        else
        {
            host.Children.Add(Ui.Expander($"Saavutetut tavoitteet ({achieved.Items.Count})", achieved));
        }
    }

}

internal static class GoalEditor
{
    public static async Task<bool> Show(AppSession session, long? athleteId = null)
    {
        var (athletes, disciplines) = await session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetDisciplinesAsync()));
        if (athletes.Count == 0)
        {
            throw new InvalidDataException("Lisää ensin urheilija.");
        }

        var form = Ui.Form();
        var athlete = Ui.Select(form, "Urheilija *", Ui.Choices(athletes), athleteId?.ToString(), "GoalAthlete");
        var discipline = Ui.Select(form, "Laji *", Ui.Choices(disciplines), null, "GoalDiscipline");
        var input = new ResultInput(disciplines.First(d => d.Id == Ui.Id(discipline)));
        form.Children.Add(input);
        discipline.SelectionChanged += (_, _) => input.Configure(disciplines.First(d => d.Id == Ui.Id(discipline)));
        var deadline = Ui.DateInput(form, "Tavoitepäivä (valinnainen)", null, "GoalDeadline");
        form.Children.Add(Ui.Button("Tyhjennä tavoitepäivä", () => deadline.Date = null));
        Goal? savedGoal = null;
        var saved = await session.Edit("Lisää tavoite", form, async () =>
        {
            double value = input.Value ?? 0;
            if (value <= 0)
            {
                throw new InvalidDataException("Anna positiivinen tavoite.");
            }

            var goal = new Goal
            {
                AthleteId = Ui.Id(athlete),
                DisciplineId = Ui.Id(discipline),
                TargetValue = value,
                TargetDate = Ui.Optional(Ui.Iso(deadline, false)),
                Status = GoalsPage.ActiveKey
            };
            savedGoal = await session.Run(db => db.SaveGoalAsync(goal));
        });
        if (savedGoal?.Status == GoalsPage.AchievedKey)
        {
            await session.Celebrations.ShowNew();
        }
        return saved;
    }
}
