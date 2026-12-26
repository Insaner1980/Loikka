using Loikka.Core.Models;
using Loikka.Core.Formatting;
using Loikka.Core.Rules;
using Loikka.Core.Data;
using Loikka_App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Loikka_App.Pages;

public sealed partial class AthletesPage : NativePage
{
    public AthletesPage(AppSession session) : base(session, "Athletes", "Urheilijat")
    {
        Command("Lisää urheilija", Symbol.Add, Add, "AddAthlete");
    }

    private void Add() => Open(() => AthleteEditor.Show(Session));
    protected override async Task Load(int request)
    {
        var (athletes, results, medals, disciplines) = await Session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetResultsAsync(),
            await db.GetMedalsAsync(),
            await db.GetDisciplinesAsync()));
        if (!IsCurrent(request))
        {
            return;
        }

        Body.Children.Clear();
        if (athletes.Count == 0)
        {
            Empty("Ei vielä urheilijoita. Lisää ensimmäinen urheilija.");
            return;
        }

        Body.Children.Add(Tiles(Session, athletes, RecordRules.Recalculate(results, athletes, disciplines), medals, false));
    }

    private const double TileSize = 236;

    /// <summary>Square photo tiles side by side, wrapping to the page width.</summary>
    internal static ItemsRepeater Tiles(AppSession session, IEnumerable<Athlete> athletes,
        IEnumerable<Result> results, IEnumerable<Medal> medals, bool compact)
    {
        var byAthlete = results.ToLookup(r => r.AthleteId);
        var prizes = medals.ToLookup(m => m.AthleteId);
        Button Tile(Athlete a)
        {
            var history = byAthlete[a.Id];
            var latest = history.Where(r => r.Type != "training").Max(r => r.Date);
            string name = Ui.Name(a);
            string category = AgeRules.DisplayCategory(a.BirthYear, DateTime.Today.Year, a.Gender);
            var title = Ui.Text(name);
            title.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
            var age = Ui.Text(category, 14);
            title.Foreground = age.Foreground = new SolidColorBrush(Microsoft.UI.Colors.White);
            var picture = Picture(session, a, TileSize);
            picture.Children.Add(Ui.Template<Border>("PhotoScrim"));
            picture.Children.Add(new StackPanel { Padding = new Thickness(14, 0, 14, 12), VerticalAlignment = VerticalAlignment.Bottom, Children = { title, age } });
            string counts = Ui.Join(Ui.Count(history.Count(), "tulos", "tulosta"),
                Ui.Count(history.Count(r => r.IsPersonalBest), "ennätys", "ennätystä"),
                Ui.Count(prizes[a.Id].Count(), "mitali", "mitalia"));
            string when = latest is null ? "Ei vielä kilpailuja" : "Viimeisin kilpailu " + Ui.Date(latest);
            var tile = new StackPanel { Width = TileSize, Children = { picture, Ui.Secondary(counts) } };
            picture.Margin = new Thickness(0, 0, 0, 6);
            if (!compact) tile.Children.Add(Ui.Secondary(when));
            var button = Ui.FlatRow(tile, Ui.Join(name, category, a.ClubName, counts, when),
                (compact ? "DashboardAthlete" : "AthleteRow") + a.Id, () => session.Window.Navigate("Athletes", a.Id));
            button.Margin = new Thickness(0);
            button.Padding = new Thickness(8);
            button.CornerRadius = new CornerRadius(20);
            return button;
        }
        return new ItemsRepeater
        {
            // The hover background reaches past the picture, which stays on the page margin.
            Margin = new Thickness(-8, -8, -8, 0),
            ItemsSource = athletes.Select(Tile).ToList(),
            Layout = compact ? new StackLayout { Orientation = Orientation.Horizontal } : new UniformGridLayout()
        };
    }

    /// <summary>The athlete's photo, or the logo's track curves when there is none.</summary>
    internal static Grid Picture(AppSession session, Athlete athlete, double size)
    {
        var picture = new Grid { Width = size, Height = size, CornerRadius = Ui.PictureCorners, HorizontalAlignment = HorizontalAlignment.Left };
        picture.Children.Add(Ui.Template<Grid>("TrackCurves"));
        if (new NativeFiles(session).ImageUri(athlete.PhotoPath) is { } path)
            picture.Children.Add(new Image
            {
                Source = new BitmapImage(path),
                Stretch = Stretch.UniformToFill,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            });
        return picture;
    }
}

internal static class AthleteEditor
{
    public static async Task<bool> Show(AppSession session, Athlete? original = null)
    {
        var form = Ui.Form();
        var files = new NativeFiles(session);
        var athletes = await session.Run(db => db.GetAthletesAsync());
        var first = Ui.Field(form, "Etunimi *", original?.FirstName, "AthleteFirstName");
        var last = Ui.Field(form, "Sukunimi *", original?.LastName, "AthleteLastName");
        var years = Enumerable.Range(2005, DateTime.Today.Year - 2004).Concat(original is null ? [] : new[] { original.BirthYear }).Distinct().OrderDescending();
        var year = Ui.Select(form, "Syntymävuosi *", Ui.Choices(years.Select(y => y.ToString())), (original?.BirthYear ?? DateTime.Today.Year - 10).ToString(), "AthleteBirthYear");
        var club = Ui.Suggest(form, "Seura", original?.ClubName, athletes.Select(a => a.ClubName).OfType<string>(), "AthleteClub");
        Ui.Pair(form, first, last);
        Ui.Pair(form, year, club);
        string? selected = null;
        bool remove = false;
        var picking = Task.CompletedTask;
        var preview = new Image
        {
            Height = 112,
            MaxWidth = 240,
            Stretch = Stretch.Uniform
        };
        if (files.ImageUri(original?.PhotoPath) is { } current)
        {
            preview.Source = new BitmapImage(current);
        }

        preview.Visibility = preview.Source is null ? Visibility.Collapsed : Visibility.Visible;
        form.Children.Add(preview);
        var removeButton = Ui.Button("Poista profiilikuva (tiedosto säilyy)", () =>
        {
            selected = null;
            remove = true;
            preview.Source = null;
            preview.Visibility = Visibility.Collapsed;
        });
        removeButton.Visibility = preview.Visibility;
        removeButton.Click += (_, _) => removeButton.Visibility = Visibility.Collapsed;
        form.Children.Add(Ui.Button("Valitse profiilikuva (aiempi tiedosto säilyy)", () => picking = Pick()));
        form.Children.Add(removeButton);
        async Task Pick()
        {
            try
            {
                // Canceling the picker keeps an earlier selection, which the preview still shows.
                if (await files.PickImage() is { } picked)
                {
                    selected = picked;
                    remove = false;
                    preview.Visibility = removeButton.Visibility = Visibility.Visible;
                    preview.Source = new BitmapImage(new Uri(picked));
                }
            }
            catch (Exception error)
            {
                form.Children.Add(Ui.Text(error.Message));
            }
        }

        return await session.Edit(original is null ? "Lisää urheilija" : "Muokkaa urheilijaa", form, async () =>
        {
            RequireName(first, last);
            // The picker can close just before its result arrives; saving must not drop that photo.
            await picking;
            var changed = original is null ? new Athlete { Gender = "T" } : original with { };
            changed.FirstName = first.Text.Trim();
            changed.LastName = last.Text.Trim();
            changed.BirthYear = (int)Ui.Id(year);
            changed.ClubName = Ui.Optional(club.Text);
            if (remove)
            {
                changed.PhotoPath = null;
            }

            await SaveProfileAsync(session, files, changed, selected);
        });
    }
    private static void RequireName(TextBox first, TextBox last)
    {
        if (!string.IsNullOrWhiteSpace(first.Text) && !string.IsNullOrWhiteSpace(last.Text)) return;
        var missing = string.IsNullOrWhiteSpace(first.Text) ? first : last;
        missing.Focus(FocusState.Programmatic);
        throw new InvalidDataException("Etunimi ja sukunimi ovat pakollisia.");
    }

    private static Task SaveProfileAsync(AppSession session, NativeFiles files, Athlete changed, string? selected) => session.TrackStorage(async () =>
    {
        string? staged = selected is not null ? await files.StageProfile(selected, changed.Id) : null;
        if (staged is not null)
        {
            changed.PhotoPath = staged;
        }

        try
        {
            await session.Run(db => db.SaveAthleteAsync(changed));
        }
        catch
        {
            if (staged is not null)
            {
                files.DiscardProfile(staged);
            }

            throw;
        }
    });

}

public sealed partial class AthleteDetailPage : NativePage
{
    private const string ProgressTitle = "Kehitys";
    private readonly long athleteId;
    private long? initialDiscipline;
    public AthleteDetailPage(AppSession session, long id, long? disciplineId) : base(session, "AthleteDetail", "Urheilija")
    {
        athleteId = id;
        initialDiscipline = disciplineId;
        SizeChanged += (_, e) =>
        {
            if (Commands.Content is Grid header) header.MaxWidth = Math.Max(240, e.NewSize.Width - 275);
        };
        Command("Muokkaa", Symbol.Edit, () => Open(async () =>
            await AthleteEditor.Show(Session, await Session.Run(db => db.GetAthleteAsync(id)) ?? throw new InvalidDataException("Urheilijaa ei löydy."))), "EditAthlete", secondary: true);
        Command("Lisää tulos", Symbol.Add, Add, "AddAthleteResult");
        Command("Poista urheilija", Symbol.Delete, () => _ = Act(async () =>
        {
            if (await Session.Confirm("Poista urheilija?", "Urheilija sekä hänen tuloksensa, tavoitteensa, osallistumistietonsa ja mitalinsa poistetaan. Myös urheilijan ja hänen tulostensa kuvaliitteet poistuvat galleriasta. Kuvatiedostot säilyvät tietokoneella."))
            {
                await Session.Run(db => db.DeleteAthleteAsync(id));
                Session.Window.Navigate("Athletes");
            }
        }), "DeleteAthlete", secondary: true);
    }

    private void Add() => Open(() => ResultEditor.Show(Session, athleteId: athleteId));
    protected override async Task Load(int request)
    {
        var (athlete, results, disciplines, medals, goals) = await Session.Run(async db => (
            await db.GetAthleteAsync(athleteId),
            await db.GetResultsAsync(athleteId),
            await db.GetDisciplinesAsync(),
            await db.GetMedalsAsync(athleteId),
            await db.GetGoalsAsync(athleteId)));
        if (!IsCurrent(request))
        {
            return;
        }

        Body.Children.Clear();
        if (athlete is null)
        {
            Empty("Urheilijaa ei löydy.");
            return;
        }

        results = RecordRules.Recalculate(results, [athlete], disciplines);
        var related = results.ToDictionary(r => r.Id);
        medals = medals.Select(m => WithResultDetails(m, related, disciplines)).ToList();
        var data = new AthleteData(athlete, results, disciplines, medals, goals, related);
        ShowHeader(data.Name);
        Body.Children.Add(Profile(data));
        var filters = Filters(data);
        Body.Children.Add(filters.Tabs);
        Body.Children.Add(filters.Row);
        var host = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };
        Body.Children.Add(host);
        bool updating = false;
        void Draw()
        {
            if (!updating) DrawTab(data, filters, host);
        }
        filters.Tabs.SelectionChanged += (_, _) => Draw();
        filters.Event.SelectionChanged += (_, _) =>
        {
            updating = true;
            Ui.Fill(filters.Season, Seasons(results, medals, filters.SelectedEvent), filters.SelectedSeason);
            updating = false;
            Draw();
        };
        filters.Season.SelectionChanged += (_, _) => Draw();
        filters.Competition.SelectionChanged += (_, _) => Draw();
        Draw();
        initialDiscipline = null;
    }

    private sealed record AthleteData(Athlete Athlete, List<Result> Results, List<Discipline> Disciplines, List<Medal> Medals,
        List<Goal> Goals, Dictionary<long, Result> Related)
    {
        public string Name => Ui.Name(Athlete);
    }

    private sealed record DetailFilters(ComboBox Event, ComboBox Season, ComboBox Competition, Pivot Tabs, Grid Row)
    {
        public long SelectedEvent => Ui.Id(Event);
        public string SelectedSeason => Ui.Key(Season);
        public void ShowResults(long disciplineId)
        {
            Ui.Pick(Event, disciplineId.ToString());
            Tabs.SelectedIndex = 2;
        }
    }

    private static Medal WithResultDetails(Medal medal, Dictionary<long, Result> related, List<Discipline> disciplines)
    {
        if (medal.ResultId is not long id || !related.TryGetValue(id, out var result)) return medal;
        long disciplineId = medal.DisciplineId ?? result.DisciplineId;
        return medal with
        {
            DisciplineId = disciplineId,
            DisciplineName = medal.DisciplineName ?? disciplines.FirstOrDefault(d => d.Id == disciplineId)?.Name,
            Location = medal.Location ?? result.Location
        };
    }

    private void ShowHeader(string name)
    {
        var heading = Ui.PageTitle(name);
        heading.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetAutomationId(heading, "PageAthleteDetail");
        AutomationProperties.SetHeadingLevel(heading, Microsoft.UI.Xaml.Automation.Peers.AutomationHeadingLevel.Level1);
        var back = Ui.Button("Takaisin", () => Session.Window.Navigate("Athletes"), "BackToAthletes");
        back.Content = new SymbolIcon(Symbol.Back);
        back.Background = null;
        back.BorderThickness = new Thickness(0);
        AutomationProperties.SetName(back, "Takaisin urheilijoihin");
        var header = Ui.Columns((back, 0), (heading, 1));
        header.MaxWidth = Math.Max(240, ActualWidth - 275);
        Commands.Content = header;
    }

    private Grid Profile(AthleteData data)
    {
        var athlete = data.Athlete;
        FrameworkElement picture = AthletesPage.Picture(Session, athlete, 176);
        if (!string.IsNullOrWhiteSpace(athlete.PhotoPath))
        {
            var photoButton = new Button { Content = picture, Padding = new Thickness(0), Background = null, BorderThickness = new Thickness(0), CornerRadius = Ui.PictureCorners };
            AutomationProperties.SetName(photoButton, "Näytä urheilijan profiilikuva");
            photoButton.Click += (_, _) => Session.Window.ShowViewer([new Photo { Id = 0, FilePath = athlete.PhotoPath, OriginalName = data.Name }], 0, () => { });
            picture = photoButton;
        }

        var prizes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 20 };
        foreach (var (type, plural) in new[] { ("gold", "kultaa"), ("silver", "hopeaa"), ("bronze", "pronssia") })
            if (data.Medals.Count(m => m.Type == type) is > 0 and var number)
                prizes.Children.Add(Ui.Medal(type, Ui.Count(number, Ui.MedalName(type).ToLower(Ui.Finnish), plural)));
        var facts = new StackPanel { Spacing = 14, VerticalAlignment = VerticalAlignment.Center };
        facts.Children.Add(Ui.Text(Ui.Join(AgeRules.DisplayCategory(athlete.BirthYear, DateTime.Today.Year, athlete.Gender), athlete.ClubName)));
        if (prizes.Children.Count > 0) facts.Children.Add(prizes);
        var metrics = Ui.Metrics((data.Results.Select(r => r.DisciplineId).Distinct().Count(), "laji", "lajia"), (data.Results.Count, "tulos", "tulosta"),
            (data.Results.Count(r => r.IsPersonalBest), "oma ennätys", "omaa ennätystä"));
        metrics.ColumnSpacing = 40;
        metrics.HorizontalAlignment = HorizontalAlignment.Left;
        facts.Children.Add(metrics);
        var profile = Ui.Columns((picture, 0), (facts, 1));
        profile.ColumnSpacing = 28;
        return profile;
    }

    private DetailFilters Filters(AthleteData data)
    {
        var (results, medals) = (data.Results, data.Medals);
        var ids = results.Select(r => (long?)r.DisciplineId).Concat(medals.Select(m => m.DisciplineId)).ToHashSet();
        var eventFilter = Ui.Select("Laji", Ui.Choices(data.Disciplines.Where(d => ids.Contains(d.Id)), "Kaikki lajit"), initialDiscipline?.ToString(), "AthleteDiscipline");
        var year = Ui.Select("Kausi", Seasons(results, medals, 0), "", "AthleteSeason");
        var competitionFilter = Ui.Select("Kilpailu", Ui.Choices(medals.Select(m => m.CompetitionName).Distinct().Order(), "Kaikki kilpailut"), "", "AthleteMedalCompetition");
        competitionFilter.Visibility = Visibility.Collapsed;
        var row = Ui.Columns((eventFilter, 1), (year, 1), (competitionFilter, 1));
        eventFilter.MinWidth = year.MinWidth = 200;
        row.MaxWidth = 680;
        row.HorizontalAlignment = HorizontalAlignment.Left;
        var tabs = new Pivot();
        foreach (var tabName in new[] { "Yhteenveto", "Ennätykset", "Tulokset", "Mitalit", ProgressTitle, "Tavoitteet" })
        {
            tabs.Items.Add(new PivotItem { Header = tabName });
        }

        tabs.SelectedIndex = initialDiscipline.HasValue ? 2 : 0;
        return new(eventFilter, year, competitionFilter, tabs, row);
    }

    private void DrawTab(AthleteData data, DetailFilters filters, ContentControl host)
    {
        int tab = filters.Tabs.SelectedIndex;
        if (tab < 0) return;
        filters.Row.ColumnDefinitions[2].Width = tab == 3 ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        filters.Row.Visibility = tab is 0 or 5 ? Visibility.Collapsed : Visibility.Visible;
        filters.Competition.Visibility = tab == 3 ? Visibility.Visible : Visibility.Collapsed;
        var panel = new StackPanel
        {
            Spacing = 12
        };
        switch (tab)
        {
            case 0:
                Overview(panel, data.Athlete, data.Results, data.Disciplines, filters.Tabs, () =>
                {
                    filters.Event.SelectedIndex = 0;
                    filters.Season.SelectedIndex = 0;
                });
                break;
            case 1:
                DrawRecords(panel, data, filters);
                break;
            case 2:
                DrawResults(panel, data, filters);
                break;
            case 3:
                DrawMedals(panel, data, filters);
                break;
            case 4:
                DrawProgress(panel, filters.SelectedEvent, filters.SelectedSeason, data.Athlete, data.Results, data.Disciplines);
                break;
            case 5:
                panel.Children.Add(Ui.Button("Lisää tavoite", () => Open(() => GoalEditor.Show(Session, athleteId))));
                panel.Children.Add(Ui.List(GoalsPage.Rows(data.Goals, [data.Athlete], data.Results, data.Disciplines), "DetailGoal"));
                break;
        }

        host.Content = panel;
    }

    private static List<Result> Filtered(AthleteData data, DetailFilters filters)
    {
        long selected = filters.SelectedEvent;
        string season = filters.SelectedSeason;
        return data.Results.Where(r => MatchesPeriod(r, selected, season)).ToList();
    }

    private void DrawResults(StackPanel panel, AthleteData data, DetailFilters filters)
    {
        var filtered = Filtered(data, filters);
        if (filtered.Count == 0)
        {
            panel.Children.Add(Ui.Text("Ei tuloksia valituilla suodattimilla."));
            return;
        }

        var rows = new StackPanel();
        ResultsPage.Recent(rows, ResultsPage.Rows(filtered, [data.Athlete], data.Disciplines), "DetailResult", EditResult, false);
        panel.Children.Add(rows);
    }

    private void EditResult(ResultRow row) => Open(() => ResultEditor.Show(Session, row.Source));

    private void Overview(StackPanel panel, Athlete athlete, List<Result> results, List<Discipline> disciplines, Pivot tabs, Action clearFilters)
    {
        void OpenTab(int index)
        {
            clearFilters();
            tabs.SelectedIndex = index;
        }
        var bests = ResultsPage.Rows(results.Where(r => r.IsPersonalBest), [athlete], disciplines)
            .OrderBy(r => r.Source.DisciplineId).ToList();
        var records = new StackPanel();
        records.Children.Add(Ui.Section("Omat ennätykset", bests.Count > 4 ? Ui.Link("Näytä kaikki", () => OpenTab(1)) : null));
        if (bests.Count == 0) records.Children.Add(Ui.Secondary("Ei vielä ennätyksiä."));
        foreach (var row in bests.Take(4))
        {
            var d = disciplines.First(x => x.Id == row.Source.DisciplineId);
            var score = Ui.Figure(row.Score);
            score.VerticalAlignment = VerticalAlignment.Center;
            var cells = Ui.Columns((Ui.Lines(Ui.Join(row.Event, StatisticsPage.SeriesLabel(row.Source, d)), row.Day), 1), (score, 0));
            Ui.AddRow(records, cells, row.Title, "OverviewBest" + row.Id, () => OpenTab(1));
        }

        var progress = new StackPanel { Spacing = 5 };
        var grouped = results.ToLookup(r => r.DisciplineId);
        var options = disciplines.Where(d => grouped.Contains(d.Id))
            .SelectMany(d => StatisticsRules.Series(grouped[d.Id], athlete, d, null).Select(group =>
            {
                int year = group.Max(RecordRules.Year);
                return (Event: d, Label: Ui.Join(d.Name, StatisticsPage.SeriesLabel(group.First(), d)), Year: year, Group: group);
            })).OrderByDescending(o => o.Group.Where(r => RecordRules.Year(r) == o.Year).Skip(1).Any()).ThenBy(o => o.Event.Id).ToList();
        if (options.Count == 0)
        {
            progress.Children.Add(Ui.Section(ProgressTitle));
            progress.Children.Add(Ui.Secondary("Ei vielä vertailukelpoisia tuloksia."));
        }
        else
        {
            var select = Ui.Select(null, options.Select((o, i) => new Choice(i.ToString(), o.Label)), "0", "OverviewDiscipline");
            AutomationProperties.SetName(select, "Kehityksen laji");
            select.MinWidth = 180;
            progress.Children.Add(Ui.Section(ProgressTitle, select));
            var chart = new StackPanel { Spacing = 3 };
            progress.Children.Add(chart);
            void UpdateChart()
            {
                if (select.SelectedIndex < 0) return;
                var (d, _, year, group) = options[select.SelectedIndex];
                var stats = StatisticsRules.Progress(group, athlete.Id, d, year);
                chart.Children.Clear();
                chart.Children.Add(Ui.Text(ChangeLabel(d, stats), 18));
                chart.Children.Add(Ui.Secondary($"Kausi {year}"));
                chart.Children.Add(StatisticsPage.ProgressChart(stats.ChartResults, d, compact: true));
            }
            select.SelectionChanged += (_, _) => UpdateChart();
            UpdateChart();
        }
        panel.Children.Add(Ui.PairPanels(records, progress));
        var recent = new StackPanel();
        recent.Children.Add(Ui.Section("Viimeisimmät tulokset", Ui.Link("Näytä kaikki", () => OpenTab(2))));
        ResultsPage.Recent(recent, ResultsPage.Rows(results, [athlete], disciplines).Take(3), "OverviewResult", EditResult, false);
        panel.Children.Add(recent);
    }

    private static Grid RecordCells(bool seasonal, FrameworkElement name, FrameworkElement date, FrameworkElement mark,
        FrameworkElement best, FrameworkElement record)
    {
        best.HorizontalAlignment = record.HorizontalAlignment = HorizontalAlignment.Right;
        foreach (var cell in new[] { name, date, mark, best, record }) cell.VerticalAlignment = VerticalAlignment.Center;
        return seasonal
            ? Ui.Columns((name, 1.5), (date, 1), (mark, 1.5), (best, 1), (record, 1))
            : Ui.Columns((name, 1.5), (date, 1), (mark, 1.5), (record, 1));
    }

    private static void DrawRecords(StackPanel panel, AthleteData data, DetailFilters filters)
    {
        bool seasonal = filters.SelectedSeason.Length > 0;
        var table = new StackPanel();
        if (seasonal) panel.Children.Add(Ui.Secondary("Päivä ja taitomerkki koskevat valitun kauden parasta tulosta."));
        var header = RecordCells(seasonal, Ui.Secondary("Laji"), Ui.Secondary("Päivä"), Ui.Secondary("Taitomerkki"), Ui.Secondary("Kauden paras"), Ui.Secondary("Oma ennätys"));
        header.Margin = new Thickness(0, 4, 0, 8);
        table.Children.Add(header);
        table.Children.Add(Ui.Divider());
        var byId = data.Disciplines.ToDictionary(d => d.Id);
        var records = data.Results.Where(r => r.IsPersonalBest && byId.ContainsKey(r.DisciplineId))
            .ToDictionary(r => (r.DisciplineId, RecordRules.Equipment(r, byId[r.DisciplineId])));
        foreach (var best in Filtered(data, filters).Where(r => (seasonal ? r.IsSeasonBest : r.IsPersonalBest) && byId.ContainsKey(r.DisciplineId))
                     .OrderBy(r => r.DisciplineId).ThenBy(r => r.EquipmentWeight).ThenBy(r => r.HurdleHeight))
        {
            var d = byId[best.DisciplineId];
            AddRecordRow(table, best, records[(d.Id, RecordRules.Equipment(best, d))], d, data.Athlete, filters);
        }
        if (table.Children.Count == 2) panel.Children.Add(Ui.Text("Ei ennätyksiä tällä kaudella."));
        else panel.Children.Add(table);
    }

    private static void AddRecordRow(StackPanel table, Result best, Result personalBest, Discipline d, Athlete athlete, DetailFilters filters)
    {
        bool seasonal = filters.SelectedSeason.Length > 0;
        var name = Ui.Join(d.Name, StatisticsPage.SeriesLabel(best, d));
        var mark = SkillLimits.ForResult(best, athlete, d);
        var (badge, distance) = SkillBadge(best, mark, athlete, d);
        var date = Ui.Date(best.Date);
        var record = Ui.Value(personalBest.Value, d);
        var score = seasonal ? Ui.Value(best.Value, d) : "";
        Ui.AddRow(table, RecordCells(seasonal, Ui.Lines(name), Ui.Secondary(date), distance.Length == 0 ? Ui.Secondary(badge) : Ui.Lines(badge, distance),
            Ui.Figure(score), Ui.Figure(record)),
            Ui.Join(name, "Oma ennätys " + record, seasonal ? "Kauden paras " + score : null, date, "Taitomerkki " + badge, distance),
            "RecordRow" + best.Id, () => filters.ShowResults(d.Id));
    }

    private static (string Badge, string Distance) SkillBadge(Result best, string? mark, Athlete athlete, Discipline d)
    {
        var limits = SkillLimits.ForDiscipline(d.Id, athlete.BirthYear, RecordRules.Year(best), athlete.Gender);
        if (limits is null || SkillLimits.ForResult(best with { Value = limits.A }, athlete, d) is null) return (mark ?? "Ei sovellu", "");
        if (mark == "A") return (mark, "");
        var (level, limit) = mark switch { "B" => ("A", limits.A), "C" => ("B", limits.B), _ => ("C", limits.C) };
        return (mark ?? "Ei merkkiä", $"{level}-rajaan {ResultFormatter.Change(d, best.Value - limit)}");
    }

    private static void DrawMedals(StackPanel panel, AthleteData data, DetailFilters filters)
    {
        long selected = filters.SelectedEvent;
        string season = filters.SelectedSeason, competition = Ui.Key(filters.Competition);
        var groups = data.Medals.Where(m => (selected == 0 || m.DisciplineId == selected) &&
            (season == "" || m.Date.StartsWith(season)) && (competition == "" || m.CompetitionName == competition))
            .OrderByDescending(m => m.Date).GroupBy(m => m.Date[..4]);
        foreach (var group in groups)
        {
            var rows = new StackPanel();
            rows.Children.Add(Ui.Section(group.Key));
            foreach (var m in group) AddMedalRow(rows, m, data, filters);
            panel.Children.Add(rows);
        }
        if (panel.Children.Count == 0) panel.Children.Add(Ui.Secondary("Ei mitaleita valituilla suodattimilla."));
    }

    private static void AddMedalRow(StackPanel rows, Medal m, AthleteData data, DetailFilters filters)
    {
        var result = m.ResultId.HasValue ? data.Related.GetValueOrDefault(m.ResultId.Value) : null;
        var d = data.Disciplines.FirstOrDefault(d => d.Id == result?.DisciplineId);
        var score = result is not null && d is not null && RecordRules.IsValid(result) ? Ui.Value(result.Value, d) : "";
        var venue = m.CompetitionName == "Tuntematon kilpailu" ? m.Location : Ui.Join(m.CompetitionName, m.Location);
        var value = Ui.Figure(score);
        value.HorizontalAlignment = HorizontalAlignment.Right;
        value.VerticalAlignment = VerticalAlignment.Center;
        var cells = Ui.Columns((Ui.Medal(m.Type), .8), (Ui.Lines(m.DisciplineName ?? "–", Ui.Date(m.Date)), 1.4),
            (Place(venue), 2), (value, 1));
        if (m.DisciplineId is not long id)
        {
            cells.Margin = new Thickness(0, 10, 0, 10);
            rows.Children.Add(cells);
            rows.Children.Add(Ui.Divider());
            return;
        }
        Ui.AddRow(rows, cells, Ui.Join(Ui.MedalName(m.Type), m.DisciplineName, score, venue, Ui.Date(m.Date)), "Medal" + m.Id, () => filters.ShowResults(id));
    }

    private static TextBlock Place(string? venue)
    {
        var place = Ui.Secondary(venue ?? "–");
        place.VerticalAlignment = VerticalAlignment.Center;
        return place;
    }

    private void DrawProgress(StackPanel panel, long selected, string season, Athlete athlete, List<Result> results, List<Discipline> disciplines)
    {
        if (selected == 0)
        {
            panel.Children.Add(Ui.Text("Valitse laji nähdäksesi kehityksen."));
            return;
        }

        var discipline = disciplines.First(d => d.Id == selected);
        foreach (var group in StatisticsRules.Series(results, athlete, discipline, int.TryParse(season, out int y) ? y : null))
        {
            DrawDisciplineProgress(panel, season, group.ToList(), discipline);
        }
        if (panel.Children.Count == 0) panel.Children.Add(Ui.Text("Ei vertailukelpoisia tuloksia tällä kaudella."));
    }

    private static IEnumerable<Choice> Seasons(List<Result> results, List<Medal> medals, long disciplineId) =>
        Ui.Choices(results.Where(r => disciplineId == 0 || r.DisciplineId == disciplineId).Select(r => r.Date[..4])
            .Concat(medals.Where(m => disciplineId == 0 || m.DisciplineId == disciplineId).Select(m => m.Date[..4])).Distinct().OrderDescending(), "Kaikki kaudet");

    internal static string ChangeLabel(Discipline discipline, ProgressStatistics stats)
    {
        if (stats.Count < 2) return "Yksi tulos";
        var change = stats.Improvement;
        if (change == 0) return "Ei muutosta";
        var (better, worse) = discipline.Unit == "time" ? ("nopeampi", "hitaampi") : ("parannusta", "heikompi");
        return $"{ResultFormatter.Change(discipline, change)} {(change > 0 ? better : worse)}";
    }

    private static bool MatchesPeriod(Result result, long disciplineId, string season) => (disciplineId == 0 || result.DisciplineId == disciplineId) && (season == "" || result.Date.StartsWith(season));

    private void DrawDisciplineProgress(StackPanel panel, string season, List<Result> results, Discipline discipline)
    {
        var stats = StatisticsRules.Progress(results, athleteId, discipline, int.TryParse(season, out int y) ? y : null);
        double change = discipline.Unit == "time" ? -stats.Improvement : stats.Improvement;
        string changeValue = ResultFormatter.Change(discipline, change);
        string direction = stats.Improvement switch { > 0 => "parantunut", < 0 => "heikentynyt", _ => "ei muutosta" };
        string sign = change switch { > 0 => "+", < 0 => "-", _ => "" };
        string improvement = stats.Count < 2 ? "–" : $"{sign}{changeValue} ({direction})";
        string label = StatisticsPage.SeriesLabel(results[0], discipline);
        panel.Children.Add(Ui.Section(Ui.Join(discipline.Name, label)));
        var best = stats.AllTimeBest is null ? "–" : Ui.Value(stats.AllTimeBest.Value, discipline);
        var periodBest = stats.SeasonBest is null ? "–" : Ui.Value(stats.SeasonBest.Value, discipline);
        var summary = Ui.Columns((Ui.Metric("Oma paras", best), 1),
            (Ui.Metric("Keskiarvo", Ui.Value(stats.Average, discipline), "ProgressAverage"), 1),
            (Ui.Metric(ProgressTitle, improvement, "ProgressChange"), 1.8),
            (Ui.Metric("Tuloksia", stats.Count.ToString(), "ProgressCount"), .75));
        panel.Children.Add(summary);
        if (season.Length > 0) panel.Children.Add(Ui.Secondary($"Kauden paras {periodBest}"));
        panel.Children.Add(StatisticsPage.ProgressChart(stats.ChartResults, discipline, stats.AllTimeBest?.Value));
        var comparison = StatisticsRules.ProgressComparison(results, athleteId, discipline);
        if (comparison.Count > 1)
        {
            panel.Children.Add(Ui.Section("Kausien vertailu"));
            panel.Children.Add(StatisticsPage.SeasonChart(comparison, discipline, discipline.Unit == "time"));
        }
    }
}
