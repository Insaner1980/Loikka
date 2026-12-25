using Loikka.Core.Rules;
using Loikka_App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Loikka_App.Pages;

public sealed partial class DashboardPage : NativePage
{
    private readonly AppBarButton add;
    private bool firstAthlete;

    public DashboardPage(AppSession session) : base(session, "Dashboard", "Lähtöviiva")
    {
        add = Command("Lisää tulos", Symbol.Add, Add, "DashboardAdd");
        add.IsEnabled = false;
    }

    private void Add()
    {
        if (add.IsEnabled) Open(() => firstAthlete ? AthleteEditor.Show(Session) : ResultEditor.Show(Session));
    }

    protected override async Task Load(int request)
    {
        var (athletes, results, competitions, disciplines, medals, goals) = await Session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetResultsAsync(),
            await db.GetCompetitionsAsync(),
            await db.GetDisciplinesAsync(),
            await db.GetMedalsAsync(),
            await db.GetGoalsAsync()));
        if (!IsCurrent(request)) return;

        Body.Children.Clear();
        firstAthlete = athletes.Count == 0;
        add.Label = firstAthlete ? "Lisää ensimmäinen urheilija" : "Lisää tulos";
        add.IsEnabled = true;
        if (firstAthlete && competitions.Count == 0)
        {
            var welcome = new StackPanel { Spacing = 16, MaxWidth = 560, HorizontalAlignment = HorizontalAlignment.Left };
            welcome.Children.Add(new Border { Height = 240, CornerRadius = Ui.PictureCorners, Child = Ui.Template<Grid>("TrackCurves") });
            welcome.Children.Add(Ui.Text("Tervetuloa Loikkaan!", 24));
            welcome.Children.Add(Ui.Text("Aloita lisäämällä urheilija. Sen jälkeen voit kirjata tuloksia ja seurata ennätyksiä."));
            welcome.Children.Add(Ui.Button("Tuo aiemmat tiedot asetuksista", () => Session.Window.Navigate("Settings")));
            Body.Children.Add(welcome);
            return;
        }

        results = RecordRules.Recalculate(results, athletes, disciplines);
        var tiles = AthletesPage.Tiles(Session, athletes.Take(2), results, medals, true);
        var recent = Section("Viimeisimmät tulokset", "Results");
        ResultsPage.Recent(recent, ResultsPage.Rows(results, athletes, disciplines).Take(4), "DashboardResult",
            row => Session.Window.Navigate("Athletes", row.Source.AthleteId, row.Source.DisciplineId), true);

        var today = DateOnly.FromDateTime(DateTime.Today);
        var upcoming = competitions.Where(c => string.CompareOrdinal(c.Date, today.ToString("yyyy-MM-dd")) >= 0)
            .OrderBy(c => c.Date).Take(2).ToList();
        var calendar = Section("Tulevat kilpailut", "Calendar", upcoming.Count == 0 ? "+ Lisää kilpailu" : null);
        var targets = Section("Tavoitteet", "Goals", athletes.Count > 0 && !goals.Any(g => g.Status == GoalsPage.ActiveKey) ? "+ Lisää tavoite" : null);
        foreach (var c in upcoming)
        {
            if (!DateOnly.TryParse(c.Date, Ui.Finnish, out var date)) continue;
            var day = Ui.DateMark(date);
            var when = Ui.DaysLeft(date.DayNumber - today.DayNumber);
            var detail = Ui.Lines(c.Name, c.Location, when);
            Ui.AddRow(calendar, Ui.Columns((day, 0), (detail, 1)), $"{c.Name}, {Ui.Date(c.Date)}, {c.Location}, {when}",
                "DashboardCompetition" + c.Id, () => Open(() => CompetitionEditor.Show(Session, c)));
        }
        foreach (var goal in GoalsPage.Rows(goals.Where(g => g.Status == GoalsPage.ActiveKey), athletes, results, disciplines).Take(2))
        {
            var row = Ui.Template<Grid>("GoalTemplate");
            row.DataContext = goal;
            var button = Ui.FlatRow(row, goal.ToString(), "DashboardGoal" + goal.Id, () => Session.Window.Navigate("Goals"));
            button.Padding = new Thickness(8, 0, 8, 0);
            targets.Children.Add(button);
        }

        Body.Children.Add(Ui.PairPanels(tiles, Finish(calendar, "Ei tulevia kilpailuja."), leftWeight: 0));
        if (athletes.Count > 2)
            Body.Children.Add(Ui.Link("Näytä kaikki urheilijat", () => Session.Window.Navigate("Athletes")));
        Body.Children.Add(recent);
        Body.Children.Add(Finish(targets, "Ei aktiivisia tavoitteita."));
        Body.Children.Add(Ui.Section("Yhteensä"));
        Body.Children.Add(Ui.Metrics((athletes.Count, "urheilija", "urheilijaa"), (results.Count, "tulos", "tulosta"),
            (results.Count(r => r.IsPersonalBest), "ennätys", "ennätystä"), (medals.Count, "mitali", "mitalia")));
    }

    private StackPanel Section(string title, string page, string? action = null)
    {
        var link = Ui.Link(action ?? "Näytä kaikki", () =>
        {
            if (action is null) Session.Window.Navigate(page);
            else Open(() => page == "Calendar" ? CompetitionEditor.Show(Session) : GoalEditor.Show(Session));
        });
        AutomationProperties.SetName(link, action ?? "Näytä kaikki: " + title);
        return new StackPanel { Children = { Ui.Section(title, link) } };
    }

    private static StackPanel Finish(StackPanel stack, string message)
    {
        if (stack.Children.Count == 1) stack.Children.Add(Ui.Secondary(message));
        return stack;
    }
}
