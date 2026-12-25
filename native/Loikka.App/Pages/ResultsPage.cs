using Loikka.Core.Models;
using Loikka.Core.Rules;
using Loikka.Core.Data;
using Loikka.Core.Formatting;
using Loikka_App.Services;
using Loikka_App.Controls;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;

namespace Loikka_App.Pages;

internal sealed record ResultRow(Result Source, string Person, string Event, string Score, string Day, string Marks, string Details, string Breakdown)
    : DisplayRow(Source.Id, Ui.Join(Person, Event, Score, Day, Awards(Source, Marks)), Details, Source)
{
    public string Venue => VenueOf(Source);
    internal static string VenueOf(Result r)
    {
        if (r.Type == "training") return "Harjoitus";
        return r.CompetitionName is null or "" or "Tuntematon kilpailu" ? Ui.Optional(r.Location ?? "") ?? "–" : r.CompetitionName;
    }
    internal static string Awards(Result r, string marks) => Ui.Join(r.IsPersonalBest ? PersonalBest : null, marks);
    public string Medal => MedalType is null ? "" : Ui.MedalName(MedalType);
    public string? MedalType => RecordRules.MedalType(Source);
    public Microsoft.UI.Xaml.Media.Brush? MedalBrush => MedalType is null ? null : Ui.MedalBrush(MedalType);
    public Visibility MedalVisibility => Show(MedalType is not null);
    public Visibility MarksVisibility => Show(Marks.Length > 0);
    public Visibility Star => Show(Source.IsPersonalBest);
    public Visibility ScoreVisibility => Show(RecordRules.IsValid(Source));
    public Visibility StatusVisibility => Show(!RecordRules.IsValid(Source));
    internal const string PersonalBest = "Oma ennätys";
    private static Visibility Show(bool visible) => visible ? Visibility.Visible : Visibility.Collapsed;
    public Visibility BreakdownVisibility => Show(Breakdown.Length > 0);
}

public sealed partial class ResultsPage : NativePage
{
    private readonly TextBlock caption = Ui.Secondary("");
    public ResultsPage(AppSession session) : base(session, "Results", "Tulokset")
    {
        Commands.Content = null;
        var title = Ui.Columns((Heading, 0), (caption, 1));
        caption.VerticalAlignment = VerticalAlignment.Center;
        Commands.Content = title;
        Command("Lisää tulos", Symbol.Add, Add, "AddResult");
        DeleteCommands("Poista tulokset?", count => $"Poistetaan {count} tulosta sekä mahdolliset moniottelun osatulokset. Kuvaliitteet poistuvat galleriasta, mutta kuvatiedostot säilyvät tietokoneella. Mitalit säilyvät historiassa.",
            (db, ids) => db.DeleteResultsAsync(ids), "DeleteSelectedResults");
        KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Escape)
            {
                ClearSelection();
            }
        };
    }

    private void Add() => Open(() => ResultEditor.Show(Session));
    protected override async Task Load(int request)
    {
        var (results, athletes, disciplines) = await Session.Run(async db => (
            await db.GetResultsAsync(),
            await db.GetAthletesAsync(),
            await db.GetDisciplinesAsync()));
        if (!IsCurrent(request))
        {
            return;
        }

        results = RecordRules.Recalculate(results, athletes, disciplines);
        Body.Children.Clear();
        _ = new ResultsTable(this, results, athletes, disciplines);
    }

    /// <summary>Filters, sortable headings and paging for the results that the page has loaded.</summary>
    private sealed class ResultsTable
    {
        private const int PageSize = 7;
        private static readonly string[] Labels = ["Päivä", "Urheilija", "Laji", "Tulos", "Kilpailu tai paikka", "Saavutus"];
        private static readonly int[] ColumnOrder = [2, 1, 4, 0, 5, 3];
        private static readonly double[] ColumnWidths = ((Grid)Ui.Template<Grid>("ResultTemplate").FindName("ResultCells"))
            .ColumnDefinitions.Select(column => column.Width.Value).ToArray();
        private readonly ResultsPage owner;
        private readonly List<Result> results;
        private readonly Dictionary<long, Discipline> byDiscipline;
        private readonly List<Discipline> disciplines;
        private readonly Dictionary<long, Athlete> byId;
        private readonly ComboBox athlete;
        private readonly ComboBox discipline;
        private readonly ComboBox type;
        private readonly ComboBox season;
        private readonly ComboBox age;
        private readonly ComboBox[] boxes;
        private readonly Button reset = new() { Content = "Tyhjennä suodattimet", VerticalAlignment = VerticalAlignment.Bottom };
        private readonly Button more = new() { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly Grid additional;
        private readonly Button[] headerButtons;
        private readonly StackPanel table = new();
        private readonly TextBlock range = Ui.Secondary("");
        private readonly Button previous = PageButton("\uE76B", "PreviousResults", "Edellinen sivu");
        private readonly Button next = PageButton("\uE76C", "NextResults", "Seuraava sivu");
        private readonly HyperlinkButton toggle = new();
        private readonly Grid footer;
        private List<Result> orderedRows = [];
        private int page;
        private int sort;
        private bool descending = true;
        private bool all;
        private bool resetting;

        public ResultsTable(ResultsPage owner, List<Result> results, List<Athlete> athletes, List<Discipline> disciplines)
        {
            this.owner = owner;
            this.results = results;
            byDiscipline = disciplines.ToDictionary(d => d.Id);
            this.disciplines = disciplines;
            byId = athletes.ToDictionary(a => a.Id);
            athlete = Ui.Select("Urheilija", Ui.Choices(athletes, "Kaikki urheilijat"), "", "ResultAthleteFilter");
            discipline = Ui.Select("Laji", Ui.Choices(disciplines, "Kaikki lajit"), "", "ResultDisciplineFilter");
            type = Ui.Select("Tyyppi", [new("", "Kaikki tulokset"), new("competition", "Kilpailu"), new("training", "Harjoitus")], "", "ResultTypeFilter");
            season = Ui.Select("Kausi", Ui.Choices(results.Select(r => r.Date[..4]).Distinct().OrderDescending(), "Kaikki kaudet"), "", "ResultSeasonFilter");
            age = Ui.Select("Ikäsarja", Ui.Choices(results.Select(Category).Distinct(), "Kaikki ikäsarjat"), "", "ResultAgeFilter");
            boxes = [athlete, discipline, type, season, age];
            AutomationProperties.SetAutomationId(reset, "ClearResultFilters");
            AutomationProperties.SetAutomationId(more, "MoreResultFilters");
            AutomationProperties.SetAutomationId(toggle, "ToggleAllResults");
            additional = Ui.Columns((type, 1), (age, 1), (reset, 0));
            additional.Visibility = Visibility.Collapsed;
            owner.Body.Children.Add(Ui.Columns((athlete, 1.15), (discipline, 1.1), (season, .85), (more, 0)));
            owner.Body.Children.Add(additional);
            headerButtons = Labels.Select((label, index) => HeaderButton(label, index)).ToArray();
            var headings = Ui.Columns(ColumnOrder.Select((index, i) => ((FrameworkElement)headerButtons[index], ColumnWidths[i])).ToArray());
            headings.Margin = new Thickness(0, 0, 0, 4);
            range.VerticalAlignment = VerticalAlignment.Center;
            footer = Ui.Columns((range, 1), (toggle, 0), (previous, 0), (next, 0));
            footer.Margin = new Thickness(0, 12, 0, 0);
            owner.Body.Children.Add(new StackPanel { Children = { headings, Ui.Divider(), table, footer } });
            previous.Click += (_, _) => ShowPage(page - 1);
            next.Click += (_, _) => ShowPage(page + 1);
            toggle.Click += (_, _) => { all = !all; ShowPage(0); };
            more.Click += (_, _) =>
            {
                additional.Visibility = additional.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
                FilterLabel();
            };
            reset.Click += (_, _) => ResetFilters();
            foreach (var box in boxes) box.SelectionChanged += (_, _) => FilterChanged();
            RebuildRows();
        }

        private static Button PageButton(string glyph, string id, string label)
        {
            var button = new Button { Content = new FontIcon { Glyph = glyph, FontSize = 14 } };
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, label);
            return button;
        }

        private Button HeaderButton(string label, int index)
        {
            var button = new Button { Content = label, Background = null, BorderThickness = new Thickness(0), Padding = new Thickness(0, 3, 0, 3) };
            AutomationProperties.SetAutomationId(button, "SortResults" + index);
            if (index == 3) button.HorizontalAlignment = HorizontalAlignment.Right;
            button.Click += (_, _) =>
            {
                descending = sort == index ? !descending : index == 0;
                sort = index;
                RebuildRows();
            };
            return button;
        }

        private void ShowPage(int index)
        {
            page = index;
            Draw();
        }

        private void FilterChanged()
        {
            if (!resetting) RebuildRows();
        }

        private void ResetFilters()
        {
            resetting = true;
            foreach (var box in boxes) box.SelectedIndex = 0;
            resetting = false;
            RebuildRows();
        }

        private string Category(Result r) => byId.TryGetValue(r.AthleteId, out var a)
            ? AgeRules.DisplayCategory(a.BirthYear, RecordRules.Year(r), a.Gender) : "–";

        private void FilterLabel()
        {
            int hidden = new[] { type, age }.Count(c => Ui.Key(c) != "");
            string closed = hidden > 0 ? $"Lisää suodattimia ({hidden})" : "Lisää suodattimia";
            more.Content = additional.Visibility == Visibility.Visible ? "Vähemmän suodattimia" : closed;
            reset.IsEnabled = boxes.Any(c => Ui.Key(c) != "");
        }

        private void SortLabels()
        {
            string arrow = descending ? " ↓" : " ↑";
            for (int i = 0; i < Labels.Length; i++)
            {
                var text = Ui.Secondary(Labels[i] + (i == sort ? arrow : ""));
                if (i == sort) text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                headerButtons[i].Content = text;
            }
        }

        private IEnumerable<Result> Filtered()
        {
            var (athleteId, disciplineId) = (Ui.Id(athlete), Ui.Id(discipline));
            var (kind, year, category) = (Ui.Key(type), Ui.Key(season), Ui.Key(age));
            return results.Where(r => (athleteId == 0 || r.AthleteId == athleteId) && (disciplineId == 0 || r.DisciplineId == disciplineId) &&
                (kind == "" || r.Type == kind) && (year == "" || r.Date.StartsWith(year)) &&
                (category == "" || Category(r) == category));
        }

        private IComparable SortKey(Result r) => sort switch
        {
            1 => Ui.Name(byId.GetValueOrDefault(r.AthleteId)),
            2 => byDiscipline.GetValueOrDefault(r.DisciplineId)?.Name ?? r.DisciplineId.ToString(),
            3 => r.Value,
            4 => ResultRow.VenueOf(r),
            5 => ResultRow.Awards(r, Marks(r, byId.GetValueOrDefault(r.AthleteId), byDiscipline.GetValueOrDefault(r.DisciplineId))),
            _ => r.Date
        };

        private void RebuildRows()
        {
            var filtered = Filtered();
            var ordered = descending ? filtered.OrderByDescending(SortKey) : filtered.OrderBy(SortKey);
            if (sort != 0) ordered = ordered.ThenByDescending(r => r.Date);
            orderedRows = ordered.ThenByDescending(r => r.Id).ToList();
            owner.caption.Text = Ui.Count(orderedRows.Count, "tulos", "tulosta");
            FilterLabel();
            SortLabels();
            ShowPage(0);
        }

        private void Draw()
        {
            int count = orderedRows.Count;
            page = Math.Clamp(page, 0, Math.Max(0, (count - 1) / PageSize));
            int start = page * PageSize;
            var rows = all ? orderedRows : orderedRows.Skip(start).Take(PageSize);
            table.Children.Clear();
            if (count == 0) table.Children.Add(Ui.Text("Ei tuloksia valituilla suodattimilla."));
            var items = rows.Select(r => Row(r, byId.GetValueOrDefault(r.AthleteId), byDiscipline.GetValueOrDefault(r.DisciplineId), disciplines));
            var list = Ui.List(items, "ResultRow", owner.EditRow);
            owner.SelectionCommands(list);
            table.Children.Add(list);
            range.Text = $"{start + 1}–{start + list.Items.Count} / {owner.caption.Text}";
            previous.IsEnabled = page > 0;
            next.IsEnabled = start + PageSize < count;
            previous.Visibility = next.Visibility = all ? Visibility.Collapsed : Visibility.Visible;
            footer.Visibility = count > PageSize ? Visibility.Visible : Visibility.Collapsed;
            toggle.Content = all ? "Näytä sivuittain" : "Näytä kaikki";
        }
    }

    private void EditRow(DisplayRow row) => Open(() => ResultEditor.Show(Session, (Result)row.Data));

    internal static void Recent(StackPanel panel, IEnumerable<ResultRow> rows, string prefix, Action<ResultRow> open, bool showPerson)
    {
        var items = rows.ToList();
        if (items.Count == 0) { panel.Children.Add(Ui.Secondary("Ei vielä tuloksia.")); return; }
        foreach (var row in items)
        {
            var marks = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (row.MedalType is not null) marks.Children.Add(Ui.Medal(row.MedalType));
            if (row.Marks.Length > 0)
            {
                var text = Ui.Text(row.Marks, 14);
                text.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                marks.Children.Add(text);
            }
            var cells = Ui.Columns((Ui.Lines(row.Event, showPerson ? row.Person : row.Day), 1.5),
                (Lines(row.Venue, showPerson ? row.Day : null), 1.6), (marks, 1.2), (Score(row), 1.3));
            Ui.AddRow(panel, cells, row.ToString(), prefix + row.Id, () => open(row));
        }
        static StackPanel Lines(string venue, string? day)
        {
            var lines = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { Ui.Text(venue, 14) } };
            if (day is not null) lines.Children.Add(Ui.Secondary(day));
            return lines;
        }
    }

    /// <summary>Result at the right edge, with the personal best pill before it.</summary>
    internal static FrameworkElement Score(ResultRow row)
    {
        if (row.ScoreVisibility == Visibility.Collapsed)
        {
            var status = Ui.Secondary(row.Score);
            status.HorizontalAlignment = HorizontalAlignment.Right;
            status.VerticalAlignment = VerticalAlignment.Center;
            return status;
        }
        var score = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (row.Source.IsPersonalBest) score.Children.Add(Ui.Template<Border>("RecordMark"));
        score.Children.Add(Ui.Figure(row.Score));
        return score;
    }

    internal static IEnumerable<ResultRow> Rows(IEnumerable<Result> results, IReadOnlyList<Athlete> athletes, IReadOnlyList<Discipline> disciplines)
    {
        var people = athletes.ToDictionary(a => a.Id);
        var events = disciplines.ToDictionary(d => d.Id);
        return results.OrderByDescending(r => r.Date).ThenByDescending(r => r.Id)
            .Select(r => Row(r, people.GetValueOrDefault(r.AthleteId), events.GetValueOrDefault(r.DisciplineId), disciplines));
    }

    private static ResultRow Row(Result r, Athlete? a, Discipline? d, IReadOnlyList<Discipline> disciplines)
    {
        string details = Ui.Join(r.Type == "training" ? "Harjoitus" : r.CompetitionName ?? "Kilpailu",
            Ui.Level(r.CompetitionLevel, r.CustomLevelName), r.Location, r.Placement.HasValue ? "Sija " + r.Placement : null,
            RecordRules.MedalType(r) is { } medal ? Ui.MedalName(medal) : null, r.CombinedEventId.HasValue ? "Moniottelun osatulos #" + r.CombinedEventId : null,
            WindDescription(r, a, d));
        string breakdown = ResultEditor.FormatSubResults(r.SubResults, disciplines);
        return new ResultRow(r, Ui.Name(a), d?.Name ?? r.DisciplineId.ToString(),
            DisplayValue(r, d), Ui.Date(r.Date), Marks(r, a, d),
            string.Join("\n", new[] { details, r.Notes, breakdown }.Where(x => !string.IsNullOrWhiteSpace(x))), breakdown);
    }

    private static string Marks(Result r, Athlete? a, Discipline? d)
    {
        var mark = a is null || d is null ? null : SkillLimits.ForResult(r, a, d);
        return Ui.Join(!r.IsPersonalBest && r.IsSeasonBest ? "Kauden paras" : null,
            r.IsNationalRecord ? "Suomen ennätys" : null, mark is null ? null : "Taitomerkki " + mark);
    }

    private static string DisplayValue(Result r, Discipline? d)
    {
        if (d is null) return r.Value.ToString(Ui.Finnish);
        if (!RecordRules.IsValid(r)) return ResultFormatter.Status(r.Status);
        return Ui.Value(r.Value, d);
    }

    private static string WindDescription(Result r, Athlete? a, Discipline? d)
    {
        if (!r.Wind.HasValue) return "";
        bool assisted = r.CompetitionLevel != "hallikisat" && a is not null && d is not null && DateOnly.TryParse(r.Date, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date) && RecordRules.IsWindAssisted(r.Wind, d.Name, a.BirthYear, date.Year);
        return "Tuuli " + r.Wind.Value.ToString("+0.0####;-0.0####;0.0", Ui.Finnish) + " m/s" + (assisted ? " (myötätuuli yli rajan)" : "");
    }
}

internal static class ResultEditor
{
    private const string ValidKey = "valid";
    private const string CombinedKey = "combined";
    internal static readonly string[] ResultStatuses = new[]
    {
        ValidKey,
        "nm",
        "dns",
        "dnf",
        "dq"
    };
    public static Task<bool> Show(AppSession session, Result? original = null, long? athleteId = null) => new ResultForm(session, original, athleteId).ShowAsync();
    private sealed record CombinedPart([property: System.Text.Json.Serialization.JsonRequired] long DisciplineId, [property: System.Text.Json.Serialization.JsonRequired] double Value, double? Points);
    internal static string FormatSubResults(string? json, IReadOnlyList<Discipline> disciplines)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return "";
        }

        try
        {
            var parts = JsonSerializer.Deserialize<List<CombinedPart?>>(json, LegacyJson.Options) ?? [];
            return string.Join("\n", parts.OfType<CombinedPart>().Select(part =>
            {
                var d = disciplines.FirstOrDefault(d => d.Id == part.DisciplineId);
                string value = part.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if (d is not null) value = DisciplineCatalog.UsesCentimeters(d.Id) ? ResultFormatter.Distance(part.Value, centimeters: true) : Ui.Value(part.Value, d);
                return $"{d?.Name ?? "Tuntematon laji #" + part.DisciplineId}: {value}{(part.Points.HasValue ? ", " + part.Points.Value.ToString(Ui.Finnish) + " p" : "")}";
            }));
        }
        catch (JsonException)
        {
            return "Osatulosten erittelyä ei voitu lukea.";
        }
    }

    internal static int? OptionalInteger(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;
        return int.TryParse(value, out int n) && n > 0 ? n : throw new InvalidDataException("Anna positiivinen kokonaisluku.");
    }

    internal static double? OptionalDecimal(string value) => string.IsNullOrWhiteSpace(value) ? null : SegmentedInput.ParseDecimal(value) ?? throw new InvalidDataException("Anna kelvollinen luku.");
    private sealed class ResultForm
    {
        private List<Athlete> athletes = default!;
        private List<Discipline> disciplines = default!;
        private List<Result> history = default!;
        private ComboBox athlete = default!;
        private ComboBox eventBox = default!;
        private ComboBox status = default!;
        private ComboBox type = default!;
        private ComboBox level = default!;
        private CalendarDatePicker date = default!;
        private CheckBox showAll = default!;
        private CheckBox national = default!;
        private Discipline selectedDiscipline = default!;
        private ResultInput input = default!;
        private AutoSuggestBox name = default!;
        private AutoSuggestBox location = default!;
        private TextBox custom = default!;
        private TextBox placement = default!;
        private TextBox wind = default!;
        private TextBox weight = default!;
        private TextBox height = default!;
        private TextBox spacing = default!;
        private TextBox notes = default!;
        private string appliedStatus = default!;
        private string? pendingStatus = default!;
        private bool applyingStatus = default!;
        private StackPanel statusPrompt = default!;
        private StackPanel subPanel = default!;
        private List<(ComboBox Event, ResultInput Input, TextBox Points)> subEntries = default!;
        private TextBlock preview = default!;
        private Result? lastPreview;
        private long configuredDisciplineId = default!;
        private Result edited = default!;
        private readonly AppSession session;
        private readonly Result? original;
        private readonly long? athleteId;
        public ResultForm(AppSession session, Result? original, long? athleteId)
        {
            this.session = session;
            this.original = original;
            this.athleteId = athleteId;
        }

        public async Task<bool> ShowAsync()
        {
            List<Competition> competitions;
            (athletes, disciplines, history, competitions) = await session.Run(async db => (
                await db.GetAthletesAsync(), await db.GetDisciplinesAsync(),
                await db.GetResultsAsync(), await db.GetCompetitionsAsync()));
            bool readOnly = IsReadOnly();
            if (athletes.Count == 0)
            {
                throw new InvalidDataException("Lisää ensin urheilija.");
            }

            var form = BuildForm(competitions);
            edited = original is null ? new Result() : original with { };
            string editTitle = original is null ? "Lisää tulos" : "Muokkaa tulosta";
            var changed = await session.Edit(readOnly ? "Tuloksen tiedot" : editTitle, readOnly ? ReadOnlyView(form) : form, readOnly ? null : Save,
                original is null || original.CombinedEventId.HasValue ? null : () => Delete(original.Id));
            if (changed) await session.Celebrations.ShowNew();
            return changed;
        }

        private async Task<bool> Delete(long id)
        {
            if (await session.Confirm("Poista tulos?", "Myös moniottelun osatulokset poistetaan. Kuvaliitteet poistuvat galleriasta, mutta kuvatiedostot säilyvät tietokoneella. Mitalihistoria säilytetään."))
            {
                await session.Run(db => db.DeleteResultAsync(id));
                return true;
            }
            return false;
        }

        private bool IsReadOnly() => original is not null && (original.CombinedEventId.HasValue ||
            !string.IsNullOrWhiteSpace(original.SubResults) ||
            disciplines.Any(d => d.Id == original.DisciplineId && d.Category == CombinedKey) ||
            history.Any(r => r.CombinedEventId == original.Id));

        private StackPanel BuildForm(List<Competition> competitions)
        {
            var form = Ui.Form();
            athlete = Ui.Select(form, "Urheilija *", Ui.Choices(athletes), (original?.AthleteId ?? athleteId)?.ToString(), "ResultAthlete");
            date = Ui.DateInput(form, "Päivämäärä *", original?.Date ?? DateTime.Today.ToString("yyyy-MM-dd"), "ResultDate");
            eventBox = Ui.Select(form, "Laji *", Ui.Choices(disciplines), original?.DisciplineId.ToString(), "ResultDiscipline");
            showAll = Ui.Check(form, "Näytä kaikki lajit");
            selectedDiscipline = disciplines.First(d => d.Id == Ui.Id(eventBox));
            input = new ResultInput(selectedDiscipline, original?.Value);
            form.Children.Add(input);
            if (original?.SubResults is not null)
            {
                var breakdown = Ui.Text(FormatSubResults(original.SubResults, disciplines));
                AutomationProperties.SetAutomationId(breakdown, "CombinedBreakdown");
                form.Children.Add(breakdown);
            }

            status = Ui.Select(form, "Tuloksen tila", ResultStatuses.Select(s => new Choice(s, ResultFormatter.Status(s))), original?.Status ?? ValidKey, "ResultStatus");
            type = Ui.Select(form, "Tyyppi", [new("competition", "Kilpailu"), new("training", "Harjoitus")], original?.Type ?? "competition", "ResultType");
            name = Ui.Suggest(form, "Kilpailun nimi", original?.CompetitionName, history.Select(r => r.CompetitionName).OfType<string>().Concat(competitions.Select(c => c.Name)), "ResultCompetition");
            level = Ui.Select(form, "Kilpailun taso", Ui.Levels, original?.CompetitionLevel, "ResultLevel");
            custom = Ui.Field(form, "Muun kilpailutason nimi", original?.CustomLevelName, "ResultCustomLevel");
            location = Ui.Suggest(form, "Paikka", original?.Location, history.Select(r => r.Location).OfType<string>().Concat(competitions.Select(c => c.Location).OfType<string>()), "ResultLocation");
            placement = Ui.Field(form, "Sijoitus", original?.Placement?.ToString(), "ResultPlacement");
            wind = Ui.Field(form, "Tuuli (m/s)", original?.Wind?.ToString(Ui.Finnish), "ResultWind");
            weight = Ui.Field(form, "Välineen paino (keihäs g, muut kg)", original?.EquipmentWeight?.ToString(Ui.Finnish), "ResultWeight");
            height = Ui.Field(form, "Aitakorkeus (cm)", original?.HurdleHeight?.ToString(Ui.Finnish), "ResultHurdleHeight");
            spacing = Ui.Field(form, "Aitaväli (m)", original?.HurdleSpacing?.ToString(Ui.Finnish), "ResultHurdleSpacing");
            national = Ui.Check(form, "Suomen ennätys (SE)", original?.IsNationalRecord == true);
            notes = Ui.Field(form, "Muistiinpanot", original?.Notes, "ResultNotes", true);
            appliedStatus = Ui.Key(status);
            pendingStatus = null;
            applyingStatus = false;
            statusPrompt = StatusPrompt();
            form.Children.Insert(form.Children.IndexOf(status) + 1, statusPrompt);
            Ui.Pair(form, athlete, date);
            Ui.Pair(form, status, type);
            Ui.Pair(form, name, location);
            Ui.Pair(form, level, placement);
            Ui.Pair(form, height, spacing);
            type.SelectionChanged += (_, _) => UpdateCompetitionFields();
            UpdateCompetitionFields();
            Ui.CustomLevel(level, custom);
            status.SelectionChanged += StatusChanged;
            subPanel = new StackPanel
            {
                Spacing = 12
            };
            form.Children.Add(subPanel);
            subEntries = new List<(ComboBox Event, ResultInput Input, TextBox Points)>();
            preview = Ui.Text("");
            form.Children.Add(preview);
            configuredDisciplineId = -1;
            eventBox.SelectionChanged += (_, _) =>
            {
                if (Ui.Id(eventBox) > 0)
                {
                    Reconfigure();
                }
            };
            showAll.Checked += (_, _) => AgeFilter();
            showAll.Unchecked += (_, _) => AgeFilter();
            athlete.SelectionChanged += (_, _) => AgeFilter();
            date.DateChanged += (_, _) => AgeFilter();
            AgeFilter();
            Reconfigure();
            form.LostFocus += PreviewResult;
            return form;
        }

        private StackPanel StatusPrompt()
        {
            var prompt = new StackPanel
            {
                Spacing = 8,
                Visibility = Visibility.Collapsed
            };
            prompt.Children.Add(new InfoBar { IsOpen = true, IsClosable = false, Severity = InfoBarSeverity.Warning, Message = "Tilan muuttaminen tyhjentää numeerisen tuloksen ja sijoituksen. Vahvista muutos tai peruuta se." });
            prompt.Children.Add(Ui.Button("Vahvista tyhjennys", () =>
            {
                if (pendingStatus is not null)
                {
                    ApplyStatus(pendingStatus);
                }
            }, "StatusChangeConfirm"));
            prompt.Children.Add(Ui.Button("Peruuta muutos", () =>
            {
                pendingStatus = null;
                prompt.Visibility = Visibility.Collapsed;
            }, "StatusChangeCancel"));
            return prompt;
        }

        private void UpdateCompetitionFields()
        {
            bool training = Ui.Key(type) == "training";
            name.Visibility = training && name.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            Grid.SetColumn(location, name.Visibility == Visibility.Visible ? 1 : 0);
            Grid.SetColumnSpan(location, name.Visibility == Visibility.Visible ? 1 : 2);
            level.Visibility = training && Ui.Key(level) == "" ? Visibility.Collapsed : Visibility.Visible;
            placement.Visibility = training && placement.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
            national.Visibility = training && national.IsChecked != true ? Visibility.Collapsed : Visibility.Visible;
        }

        private static StackPanel ReadOnlyView(StackPanel form)
        {
            var view = Ui.Form();
            view.Children.Add(new InfoBar
            {
                IsOpen = true,
                IsClosable = false,
                Severity = InfoBarSeverity.Informational,
                Message = "Moniottelun päätulosta ja osatuloksia voi vain katsella. Koko moniottelun voi poistaa päätuloksesta."
            });
            view.Children.Add(new ContentControl { Content = form, IsEnabled = false, HorizontalContentAlignment = HorizontalAlignment.Stretch });
            return view;
        }

        private void StatusChanged(object sender, SelectionChangedEventArgs args)
        {
            if (applyingStatus)
            {
                return;
            }

            string selected = Ui.Key(status);
            if (original is not null && appliedStatus == ValidKey && selected != ValidKey && input.Value.HasValue)
            {
                pendingStatus = selected;
                applyingStatus = true;
                Ui.Pick(status, appliedStatus);
                applyingStatus = false;
                statusPrompt.Visibility = Visibility.Visible;
            }
            else
            {
                ApplyStatus(selected);
            }
        }

        private void PreviewResult(object sender, RoutedEventArgs args)
        {
            if (input.Value is not double value || Ui.Id(eventBox) == 0 || Ui.Id(athlete) == 0)
            {
                lastPreview = null;
                preview.Text = "";
                return;
            }

            var candidate = new Result { Id = original?.Id ?? long.MaxValue, Value = value };
            ReadEvent(candidate, previewOnly: true);
            if (candidate == lastPreview) return;
            lastPreview = candidate;
            var calculated = RecordRules.Recalculate(history.Where(r => r.Id != candidate.Id && r.AthleteId == candidate.AthleteId && r.DisciplineId == candidate.DisciplineId).Append(candidate), athletes, disciplines).First(r => r.Id == candidate.Id);
            var selectedAthlete = athletes.First(a => a.Id == candidate.AthleteId);
            string? mark = SkillLimits.ForResult(candidate, selectedAthlete, selectedDiscipline);
            preview.Text = Ui.Join(calculated.IsPersonalBest ? "OE – oma ennätys" : null,
                calculated.IsSeasonBest ? "KE – kauden ennätys" : null, mark is null ? null : "Taitomerkki " + mark);
        }

        private void InvalidResult(string message)
        {
            input.FocusFirst();
            throw new InvalidDataException(message);
        }

        private async Task Save()
        {
            if (pendingStatus is not null)
            {
                throw new InvalidDataException("Vahvista tai peruuta tuloksen tilan muutos.");
            }

            ReadEvent(edited, previewOnly: false);
            // The total of a new combined event comes from its parts.
            bool combined = subEntries.Count > 0;
            if (edited.Status == ValidKey && !combined && !input.Value.HasValue) InvalidResult("Anna tulos.");
            edited.Value = edited.Status == ValidKey ? input.Value.GetValueOrDefault() : 0;
            if (edited.Status == ValidKey && edited.Value <= 0 && selectedDiscipline.Category != CombinedKey)
            {
                InvalidResult("Tuloksen on oltava positiivinen.");
            }

            edited.CompetitionName = Ui.Optional(name.Text);
            edited.CustomLevelName = Ui.Optional(custom.Text);
            edited.Location = Ui.Optional(location.Text);
            edited.Placement = edited.Status == ValidKey ? OptionalInteger(placement.Text) : null;
            edited.IsNationalRecord = national.IsChecked == true;
            edited.Notes = Ui.Optional(notes.Text);
            if (combined) await SaveCombined();
            else await session.Run(db => db.SaveResultAsync(edited));
        }

        private void ReadEvent(Result result, bool previewOnly)
        {
            result.AthleteId = Ui.Id(athlete);
            result.DisciplineId = Ui.Id(eventBox);
            result.Date = Ui.Iso(date, !previewOnly);
            result.Type = Ui.Key(type);
            result.Status = Ui.Key(status);
            result.CompetitionLevel = Ui.Optional(Ui.Key(level));

            // A hidden field keeps its stored value only while the discipline stays the same.
            double? Read(TextBox field)
            {
                if (original?.DisciplineId != result.DisciplineId && field.Visibility != Visibility.Visible) return null;
                return previewOnly ? SegmentedInput.ParseDecimal(field.Text) : OptionalDecimal(field.Text);
            }
            result.Wind = Read(wind);
            result.EquipmentWeight = Read(weight);
            result.HurdleHeight = Read(height);
            if (!previewOnly && result.HurdleHeight is <= 0) throw new InvalidDataException("Aitakorkeuden on oltava positiivinen.");
            result.HurdleSpacing = Read(spacing);
        }

        private async Task SaveCombined()
        {
            var children = new List<Result>();
            var json = new List<object>();
            double total = 0;
            foreach (var entry in subEntries)
            {
                var value = entry.Input.Value;
                if (!value.HasValue)
                {
                    continue;
                }

                int points = OptionalInteger(entry.Points.Text) ?? 0;
                total += points;
                json.Add(new { disciplineId = Ui.Id(entry.Event), value = value.Value, points });
                children.Add(edited with { Id = 0, DisciplineId = Ui.Id(entry.Event), Value = value.Value, Placement = null, SubResults = null, IsNationalRecord = false });
            }

            if (edited.Status == ValidKey && total <= 0) InvalidResult("Moniottelun yhteispisteiden on oltava yli nolla.");
            edited.Value = total;
            edited.SubResults = JsonSerializer.Serialize(json, LegacyJson.Options);
            await session.Run(db => db.SaveCombinedResultAsync(edited, children));
        }

        private void ApplyStatus(string selected)
        {
            applyingStatus = true;
            appliedStatus = selected;
            pendingStatus = null;
            Ui.Pick(status, selected);
            if (selected != ValidKey)
            {
                input.Configure(selectedDiscipline);
                placement.Text = "";
            }

            input.IsEnabled = placement.IsEnabled = selected == ValidKey;
            statusPrompt.Visibility = Visibility.Collapsed;
            applyingStatus = false;
        }

        private void Reconfigure()
        {
            if (configuredDisciplineId == Ui.Id(eventBox))
            {
                return;
            }

            configuredDisciplineId = Ui.Id(eventBox);
            if (selectedDiscipline.Id != configuredDisciplineId)
            {
                selectedDiscipline = disciplines.First(d => d.Id == configuredDisciplineId);
                input.Configure(selectedDiscipline);
            }
            wind.Visibility = RecordRules.MeasuresWind(selectedDiscipline.Name) ? Visibility.Visible : Visibility.Collapsed;
            weight.Visibility = selectedDiscipline.Category == "throws" ? Visibility.Visible : Visibility.Collapsed;
            height.Visibility = spacing.Visibility = selectedDiscipline.Category == "hurdles" ? Visibility.Visible : Visibility.Collapsed;
            subPanel.Children.Clear();
            subEntries.Clear();
            if (original is null && selectedDiscipline.Category == CombinedKey)
            {
                int count = int.TryParse(selectedDiscipline.Name.Split('-')[0], out int n) ? n : 0;
                for (int i = 0; i < count; i++)
                {
                    var eventInput = Ui.Select(subPanel, $"Osalaji {i + 1}", Ui.Choices(disciplines.Where(d => d.Category != CombinedKey)), null, "SubEvent" + i);
                    var sub = new ResultInput(disciplines.First(d => d.Id == Ui.Id(eventInput)));
                    subPanel.Children.Add(sub);
                    var points = Ui.Field(subPanel, "Osalajin pisteet", "", "SubPoints" + i);
                    eventInput.SelectionChanged += (_, _) => sub.Configure(disciplines.First(d => d.Id == Ui.Id(eventInput)));
                    subEntries.Add((eventInput, sub, points));
                }
            }
        }

        private void AgeFilter()
        {
            long retained = Ui.Id(eventBox);
            var allowed = Ui.AllowedDisciplines(athletes.First(x => x.Id == Ui.Id(athlete)), date);
            if (showAll.IsChecked != true && retained != original?.DisciplineId && !allowed.Contains(retained) &&
                (configuredDisciplineId < 0 || input.Value is null && subEntries.Count == 0)) retained = 0;
            Ui.Fill(eventBox, Ui.Choices(disciplines.Where(d => showAll.IsChecked == true || d.Id == retained || allowed.Contains(d.Id))), retained.ToString());
        }
    }
}
