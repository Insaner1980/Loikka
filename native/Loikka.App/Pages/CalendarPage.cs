using Loikka.Core.Models;
using Loikka_App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;

namespace Loikka_App.Pages;

public sealed partial class CalendarPage : NativePage
{
    public CalendarPage(AppSession session) : base(session, "Calendar", "Kalenteri")
    {
        Command("Lisää kilpailu", Symbol.Add, Add, "AddCompetition");
        DeleteCommands("Poista kilpailut?", count => $"Poistetaan {count} kilpailua osallistujineen. Kilpailujen kuvaliitteet poistuvat galleriasta, mutta kuvatiedostot säilyvät tietokoneella. Mitalit säilyvät historiassa.",
            (db, ids) => db.DeleteCompetitionsAsync(ids));
    }

    private void Add() => Open(() => CompetitionEditor.Show(Session));
    protected override async Task Load(int request)
    {
        var (competitions, participants, athletes, disciplines) = await Session.Run(async db => (
            await db.GetCompetitionsAsync(),
            (await db.GetParticipantsAsync()).ToLookup(p => p.CompetitionId),
            (await db.GetAthletesAsync()).ToDictionary(a => a.Id),
            (await db.GetDisciplinesAsync()).ToDictionary(d => d.Id)));
        if (!IsCurrent(request))
        {
            return;
        }

        Body.Children.Clear();
        var calendar = new CalendarView
        {
            Language = "fi-FI",
            FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday,
            SelectionMode = CalendarViewSelectionMode.Single,
            HorizontalAlignment = HorizontalAlignment.Left
        };
        calendar.CalendarViewDayItemChanging += (_, args) =>
        {
            string date = args.Item.Date.ToString("yyyy-MM-dd");
            int count = competitions.Count(c => string.CompareOrdinal(c.Date, date) <= 0 && string.CompareOrdinal(c.EndDate ?? c.Date, date) >= 0);
            args.Item.SetDensityColors(Enumerable.Repeat(((Microsoft.UI.Xaml.Media.SolidColorBrush)Ui.Accent).Color, Math.Min(10, count)));
        };
        var pane = new StackPanel { Spacing = 12 };
        var upcoming = Ui.Check(pane, "Näytä tulevat kilpailut", true);
        var host = new StackPanel
        {
            Spacing = 12
        };
        pane.Children.Add(host);
        Body.Children.Add(Ui.PairPanels(calendar, pane, 640, leftWeight: 0));
        void Draw()
        {
            string today = DateTime.Today.ToString("yyyy-MM-dd");
            string selectedDate = calendar.SelectedDates.FirstOrDefault(DateTimeOffset.Now).ToString("yyyy-MM-dd");
            var selected = competitions.Where(c => upcoming.IsChecked == true ? string.CompareOrdinal(c.Date, today) >= 0 : string.CompareOrdinal(c.Date, selectedDate) <= 0 && string.CompareOrdinal(c.EndDate ?? c.Date, selectedDate) >= 0).OrderBy(c => c.Date).ToList();
            host.Children.Clear();
            host.Children.Add(Ui.Section(upcoming.IsChecked == true ? "Tulevat kilpailut" : Ui.Date(selectedDate)));
            var list = Ui.List(Rows(selected, participants, athletes, disciplines), "CompetitionRow",
                row => Open(() => CompetitionEditor.Show(Session, (Competition)row.Data)));
            if (selected.Count == 0)
            {
                host.Children.Add(Ui.Text("Ei kilpailuja valittuna päivänä tai ajanjaksona."));
            }

            SelectionCommands(list);
            host.Children.Add(list);
        }

        calendar.SelectedDatesChanged += (_, _) =>
        {
            if (upcoming.IsChecked == true) upcoming.IsChecked = false;
            else Draw();
        };
        upcoming.Checked += (_, _) => Draw();
        upcoming.Unchecked += (_, _) => Draw();
        Draw();
    }

    private static IEnumerable<DisplayRow> Rows(IEnumerable<Competition> competitions, ILookup<long, CompetitionParticipant> participants,
        Dictionary<long, Athlete> athletes, Dictionary<long, Discipline> disciplines)
    {
        foreach (var c in competitions)
        {
            int days = DateOnly.TryParse(c.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day.DayNumber - DateOnly.FromDateTime(DateTime.Today).DayNumber : 0;
            string urgency = days < 0 ? "Mennyt kilpailu" : Ui.DaysLeft(days);
            var names = participants[c.Id].Select(p =>
            {
                var planned = string.Join(", ", (p.DisciplinesPlanned ?? []).Select(id => disciplines.GetValueOrDefault(id)?.Name ?? id.ToString()));
                string name = Ui.Name(athletes.GetValueOrDefault(p.AthleteId));
                return planned.Length == 0 ? name : $"{name}: {planned}";
            });
            var dates = Ui.Date(c.Date) + (c.EndDate is null ? "" : " – " + Ui.Date(c.EndDate));
            var details = new[] { Ui.Join(dates, c.Location), Ui.Join(Ui.Level(c.Level, c.CustomLevelName), urgency),
                string.Join("\n", names), c.Address, c.Notes };
            yield return new DisplayRow(c.Id, c.Name, string.Join("\n", details.Where(x => !string.IsNullOrWhiteSpace(x))), c);
        }
    }
}

internal static class CompetitionEditor
{
    public static async Task<bool> Show(AppSession session, Competition? original = null)
    {
        var (athletes, disciplines, participants) = await session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetDisciplinesAsync(),
            original is null ? new List<CompetitionParticipant>() : await db.GetParticipantsAsync(original.Id)));
        var form = Ui.Form();
        var name = Ui.Field(form, "Kilpailun nimi *", original?.Name, "CompetitionName");
        var start = Ui.DateInput(form, "Alkupäivä *", original?.Date ?? DateTime.Today.ToString("yyyy-MM-dd"), "CompetitionDate");
        var end = Ui.DateInput(form, "Loppupäivä (valinnainen)", original?.EndDate, "CompetitionEndDate");
        form.Children.Add(Ui.Button("Tyhjennä loppupäivä", () => end.Date = null));
        var location = Ui.Field(form, "Paikkakunta", original?.Location, "CompetitionLocation");
        var address = Ui.Field(form, "Osoite", original?.Address, "CompetitionAddress");
        var level = Ui.Select(form, "Taso", Ui.Levels, original?.Level, "CompetitionLevel");
        var custom = Ui.Field(form, "Muun kilpailutason nimi", original?.CustomLevelName, "CompetitionCustomLevel");
        Ui.Pair(form, start, end);
        Ui.Pair(form, location, address);
        Ui.CustomLevel(level, custom);
        var notes = Ui.Field(form, "Muistiinpanot", original?.Notes, "CompetitionNotes", true);
        form.Children.Add(Ui.Text("Osallistujat ja suunnitellut lajit", 20));
        var rows = new List<(Athlete Athlete, CheckBox Included, ListView Events)>();
        foreach (var athlete in athletes)
        {
            var existing = participants.FirstOrDefault(p => p.AthleteId == athlete.Id);
            var included = Ui.Check(form, Ui.Name(athlete), existing is not null);
            var showAll = Ui.Check(form, "Näytä kaikki lajit");
            AutomationProperties.SetAutomationId(included, "CompetitionParticipant" + athlete.Id);
            AutomationProperties.SetAutomationId(showAll, "CompetitionShowAll" + athlete.Id);
            var events = ParticipantEvents(athlete, existing?.DisciplinesPlanned ?? [], showAll, start, disciplines);
            form.Children.Add(events);
            rows.Add((athlete, included, events));
        }

        return await session.Edit(original is null ? "Lisää kilpailu" : "Muokkaa kilpailua", form, async () =>
        {
            if (string.IsNullOrWhiteSpace(name.Text))
            {
                throw new InvalidDataException("Anna kilpailun nimi.");
            }

            string date = Ui.Iso(start);
            string? endDate = Ui.Optional(Ui.Iso(end, false));
            if (endDate is not null && string.CompareOrdinal(endDate, date) < 0)
            {
                throw new InvalidDataException("Loppupäivä ei voi olla ennen alkupäivää.");
            }

            var changed = original is null ? new Competition() : original with
            {
            };
            changed.Name = name.Text.Trim();
            changed.Date = date;
            changed.EndDate = endDate;
            changed.Location = Ui.Optional(location.Text);
            changed.Address = Ui.Optional(address.Text);
            changed.Level = Ui.Optional(Ui.Key(level));
            changed.CustomLevelName = Ui.Optional(custom.Text);
            changed.Notes = Ui.Optional(notes.Text);
            var selected = rows.Where(r => r.Included.IsChecked == true).Select(r => new CompetitionParticipant { AthleteId = r.Athlete.Id, DisciplinesPlanned = r.Events.SelectedItems.OfType<Choice>().Select(c => long.Parse(c.Key)).ToList() }).ToList();
            await session.Run(db => db.SaveCompetitionAsync(changed, selected));
        }, original is null ? null : () => Delete(session, original.Id));
    }

    private static async Task<bool> Delete(AppSession session, long id)
    {
        if (await session.Confirm("Poista kilpailu?", "Kilpailu ja sen osallistujat poistetaan. Kilpailun kuvaliitteet poistuvat galleriasta, mutta kuvatiedostot säilyvät tietokoneella. Mitalihistoria säilytetään."))
        {
            await session.Run(db => db.DeleteCompetitionsAsync([id]));
            return true;
        }
        return false;
    }

    /// <summary>Planned disciplines of one athlete. Selected ones stay in the list when its filter changes.</summary>
    private static ListView ParticipantEvents(Athlete athlete, List<long> planned, CheckBox showAll, CalendarDatePicker start, List<Discipline> disciplines)
    {
        var events = new ListView
        {
            SelectionMode = ListViewSelectionMode.Multiple,
            MaxHeight = 180,
            DisplayMemberPath = "Label"
        };
        AutomationProperties.SetAutomationId(events, "CompetitionEvents" + athlete.Id);
        void Fill(HashSet<long> retained)
        {
            var allowed = Ui.AllowedDisciplines(athlete, start);
            var choices = Ui.Choices(disciplines.Where(d => showAll.IsChecked == true || allowed.Contains(d.Id) || retained.Contains(d.Id)))
                .Concat(retained.Where(id => disciplines.All(d => d.Id != id)).Select(id => new Choice(id.ToString(), "Tuntematon laji #" + id))).ToList();
            events.ItemsSource = choices;
            foreach (var choice in choices.Where(c => retained.Contains(long.Parse(c.Key))))
            {
                events.SelectedItems.Add(choice);
            }
        }
        void Refill() => Fill(events.SelectedItems.OfType<Choice>().Select(c => long.Parse(c.Key)).ToHashSet());
        showAll.Checked += (_, _) => Refill();
        showAll.Unchecked += (_, _) => Refill();
        start.DateChanged += (_, _) => Refill();
        Fill([.. planned]);
        return events;
    }
}
