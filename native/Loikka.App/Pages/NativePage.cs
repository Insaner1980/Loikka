using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Text;
using Loikka.Core.Data;
using Loikka.Core.Models;
using Loikka.Core.Rules;
using Loikka.Core.Formatting;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Automation.Peers;
using Loikka_App.Services;
using Loikka.Infrastructure.Database;
using System.Globalization;

namespace Loikka_App.Pages;

public abstract partial class NativePage : Page
{
    protected readonly AppSession Session;
    protected readonly TextBlock Heading;
    protected readonly StackPanel Body = new()
    {
        Spacing = 16,
        Margin = new Thickness(8, 0, 16, 16)
    };
    protected readonly InfoBar Message = new()
    {
        IsClosable = true
    };
    protected readonly CommandBar Commands = new()
    {
        DefaultLabelPosition = CommandBarDefaultLabelPosition.Right
    };
    private int generation;
    protected bool Active { get; private set; }

    protected NativePage(AppSession session, string key, string title)
    {
        Session = session;
        AutomationProperties.SetAutomationId(this, "Page" + key);
        var grid = new Grid
        {
            Padding = new Thickness(16, 12, 8, 0),
            RowSpacing = 8
        };
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = new GridLength(1, GridUnitType.Star) });
        Heading = Ui.PageTitle(title);
        Heading.Margin = new Thickness(4, 0, 0, 0);
        AutomationProperties.SetHeadingLevel(Heading, AutomationHeadingLevel.Level1);
        AutomationProperties.SetAutomationId(Heading, "Page" + key);
        Commands.HorizontalAlignment = HorizontalAlignment.Stretch;
        Commands.Content = Heading;
        Commands.Background = null;
        Commands.Margin = new Thickness(0, 0, 8, 0);
        grid.Children.Add(Commands);
        Grid.SetRow(Message, 1);
        grid.Children.Add(Message);
        var scroll = new ScrollViewer
        {
            Content = Body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        Grid.SetRow(scroll, 2);
        grid.Children.Add(scroll);
        Content = grid;
        Loaded += async (_, _) =>
        {
            Active = true;
            await Refresh();
        };
        Unloaded += (_, _) =>
        {
            Active = false;
            generation++;
        };
    }

    internal Action? AddAction { get; private set; }

    protected bool IsCurrent(int request) => Active && request == generation;
    protected abstract Task Load(int request);
    public async Task Refresh()
    {
        int request = ++generation;
        try
        {
            Message.IsOpen = false;
            await Load(request);
        }
        catch (Exception error)
        {
            if (IsCurrent(request))
            {
                Error(error);
            }
        }
    }

    protected void ShowMessage(InfoBarSeverity severity, string text)
    {
        Message.Severity = severity;
        Message.Message = text;
        Message.IsOpen = true;
    }

    private void Error(Exception error) => ShowMessage(InfoBarSeverity.Error, error.Message);

    protected async Task Act(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception error)
        {
            if (Active)
            {
                Error(error);
            }
        }
    }

    /// <summary>Runs an editor and shows its changes on the page.</summary>
    protected void Open(Func<Task<bool>> editor) => _ = Act(async () =>
    {
        if (await editor() && Active) await Refresh();
    });

    protected AppBarButton Command(string text, Symbol symbol, Action action, string? id = null, bool secondary = false)
    {
        var button = symbol == Symbol.Add ? Ui.Template<AppBarButton>("PrimaryCommand") : new AppBarButton();
        if (symbol == Symbol.Add) AddAction = action;
        button.Label = text;
        button.Icon = new SymbolIcon(symbol);
        button.Click += (_, _) => action();
        if (id is not null)
        {
            AutomationProperties.SetAutomationId(button, id);
        }

        (secondary ? Commands.SecondaryCommands : Commands.PrimaryCommands).Add(button);
        return button;
    }

    protected void DeleteCommands(string title, Func<int, string> message,
        Func<LocalDatabase, long[], Task> delete, string? id = null)
    {
        Command("Poista valitut", Symbol.Delete, () => _ = Act(async () =>
        {
            var ids = SelectedRows().Select(r => r.Id).ToArray();
            if (ids.Length == 0 || !await Session.Confirm(title, message(ids.Length))) return;
            await Session.Run(db => delete(db, ids));
            await Refresh();
        }), id);
        Command("Peruuta valinta", Symbol.Cancel, ClearSelection);
    }

    private ListViewBase[] selectable = [];
    private protected IEnumerable<DisplayRow> SelectedRows() => selectable.SelectMany(l => l.SelectedItems.OfType<DisplayRow>());
    protected void ClearSelection()
    {
        foreach (var list in selectable) list.SelectedItems.Clear();
    }

    /// <summary>Tracks the lists on the page. Commands after the first are visible while something is selected.</summary>
    protected void SelectionCommands(params ListViewBase?[] lists)
    {
        selectable = lists.OfType<ListViewBase>().ToArray();
        void Update()
        {
            var selected = selectable.Any(l => l.SelectedItems.Count > 0);
            foreach (var command in Commands.PrimaryCommands.OfType<AppBarButton>().Skip(1))
                command.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        }
        foreach (var list in selectable)
            list.SelectionChanged += (_, _) => Update();
        Update();
    }

    protected void Empty(string text) => Body.Children.Add(Ui.Text(text));
}

internal sealed record Choice(string Key, string Label)
{
    public override string ToString() => Label;
}

internal record DisplayRow(long Id, string Title, string Subtitle, object Data, string? Image = null)
{
    public sealed override string ToString() => Title + "\n" + Subtitle;
}

internal static class Ui
{
    public static readonly CultureInfo Finnish = CultureInfo.GetCultureInfo("fi-FI");
    public static TextBlock Text(string value, double size = 16) => new()
    {
        Text = value,
        FontSize = size,
        FontWeight = size >= 17 ? FontWeights.SemiBold : FontWeights.Normal,
        CharacterSpacing = size >= 24 ? -20 : 0,
        TextWrapping = TextWrapping.Wrap
    };

    private static readonly Windows.UI.ViewManagement.AccessibilitySettings Accessibility = new();
    public static bool HighContrast => Accessibility.HighContrast;
    /// <summary>Theme of the main window. Brushes read in code come from its dictionary.</summary>
    public static ElementTheme Theme { get; set; }
    public static Brush Brush(string key)
    {
        string chosen = Theme == ElementTheme.Light ? "Light" : "Dark";
        string theme = HighContrast ? "HighContrast" : chosen;
        return (Brush)((ResourceDictionary)Application.Current.Resources.MergedDictionaries[^1].ThemeDictionaries[theme])[key];
    }
    public static Brush Accent => Brush("LoikkaAccent");

    public static T Template<T>(string key) where T : DependencyObject =>
        (T)((DataTemplate)Application.Current.Resources[key]).LoadContent();

    private static TextBlock Styled(string text, string style) => new()
    {
        Text = text,
        Style = (Style)Application.Current.Resources[style]
    };
    public static TextBlock PageTitle(string text) => Styled(text, "PageTitleText");
    public static TextBlock Secondary(string text) => Styled(text, "SecondaryText");
    public static TextBlock Figure(string text, double size = 18)
    {
        var figure = Styled(text, "FigureText");
        figure.FontSize = size;
        return figure;
    }

    public static string Unit(Discipline d)
    {
        if (d.Category == "combined") return "p";
        return d.Unit == "time" ? "s" : "m";
    }

    public static CornerRadius PictureCorners => (CornerRadius)Application.Current.Resources["OverlayCornerRadius"];

    public static string Name(Athlete? athlete) => $"{athlete?.FirstName} {athlete?.LastName}";

    public static string DaysLeft(int days) => days switch { 0 => "Tänään", 1 => "Huomenna", _ => $"{days} päivää jäljellä" };

    public static string Join(params string?[] parts) => string.Join(", ", parts.Where(p => !string.IsNullOrWhiteSpace(p)));

    public static string Value(double value, Discipline d)
    {
        string number = ResultFormatter.Value(value, d).Replace('.', ',');
        return d.Unit == "time" && value < 60 ? number + " s" : number;
    }

    public static Grid Columns(params (FrameworkElement Element, double Weight)[] cells)
    {
        var grid = new Grid { ColumnSpacing = 12 };
        foreach (var (element, weight) in cells)
        {
            Grid.SetColumn(element, grid.ColumnDefinitions.Count);
            grid.ColumnDefinitions.Add(new() { Width = weight == 0 ? GridLength.Auto : new GridLength(weight, GridUnitType.Star) });
            grid.Children.Add(element);
        }
        return grid;
    }

    public static Grid PairPanels(FrameworkElement left, FrameworkElement right, int minimumWidth = 740, double leftWeight = 1)
    {
        var grid = Columns((left, leftWeight), (right, 1));
        grid.ColumnSpacing = 40;
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.RowDefinitions.Add(new() { Height = GridLength.Auto });
        grid.SizeChanged += (_, e) =>
        {
            bool stack = e.NewSize.Width < minimumWidth;
            if (stack == (Grid.GetRow(right) == 1)) return;
            grid.RowSpacing = stack ? 16 : 0;
            Grid.SetRow(right, stack ? 1 : 0);
            Grid.SetColumn(right, stack ? 0 : 1);
            Grid.SetColumnSpan(left, stack ? 2 : 1);
            Grid.SetColumnSpan(right, stack ? 2 : 1);
        };
        return grid;
    }

    public static string MedalName(string type) => type switch { "gold" => "Kulta", "silver" => "Hopea", _ => "Pronssi" };
    public static Brush MedalBrush(string type) => Brush(type switch { "gold" => "GoldMedal", "silver" => "SilverMedal", _ => "BronzeMedal" });

    /// <summary>Coloured dot and word, the only decorative colour in the app.</summary>
    public static StackPanel Medal(string type, string? text = null)
    {
        var label = Text(text ?? MedalName(type), 14);
        label.FontWeight = FontWeights.SemiBold;
        label.Foreground = MedalBrush(type);
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Children = { new Microsoft.UI.Xaml.Shapes.Ellipse { Width = 10, Height = 10, Fill = label.Foreground }, label }
        };
    }

    /// <summary>Number above its label.</summary>
    public static StackPanel Metric(string name, string value, string? id = null)
    {
        var amount = Figure(value, 22);
        if (id is not null) AutomationProperties.SetAutomationId(amount, id);
        return new StackPanel { Children = { amount, Secondary(name) } };
    }

    public static Grid Metrics(params (int Count, string Singular, string Plural)[] values) =>
        Columns(values.Select(v => ((FrameworkElement)Metric(v.Count == 1 ? v.Singular : v.Plural, v.Count.ToString()), 1d)).ToArray());

    public static Border Divider() => new() { Style = (Style)Application.Current.Resources["Hairline"] };

    /// <summary>Row name with supporting lines beneath it.</summary>
    public static StackPanel Lines(string title, params string?[] supporting)
    {
        var name = Text(title);
        name.FontWeight = FontWeights.SemiBold;
        var stack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        foreach (var line in supporting.OfType<string>().Where(line => !string.IsNullOrWhiteSpace(line))) stack.Children.Add(Secondary(line));
        return stack;
    }

    /// <summary>Day above the month, for the start of a competition row.</summary>
    public static StackPanel DateMark(DateOnly date)
    {
        var day = Figure(date.Day.ToString(), 22);
        var month = Secondary(date.ToString("MMM", Finnish).TrimEnd('.'));
        day.HorizontalAlignment = month.HorizontalAlignment = HorizontalAlignment.Center;
        return new StackPanel { MinWidth = 52, VerticalAlignment = VerticalAlignment.Center, Children = { day, month } };
    }

    /// <summary>Heading of a part of a page, with an optional action on the right.</summary>
    public static Grid Section(string title, FrameworkElement? action = null)
    {
        var heading = Text(title, 20);
        heading.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetHeadingLevel(heading, AutomationHeadingLevel.Level2);
        var section = action is null ? Columns((heading, 1)) : Columns((heading, 1), (action, 0));
        section.MinHeight = 40;
        return section;
    }

    /// <summary>Adds a full-width row that opens something, with a hairline below.</summary>
    public static void AddRow(StackPanel list, FrameworkElement content, string label, string id, Action action)
    {
        list.Children.Add(FlatRow(content, label, id, action));
        list.Children.Add(Divider());
    }

    public static Button FlatRow(FrameworkElement content, string label, string id, Action action)
    {
        var button = Button(label, action, id);
        AutomationProperties.SetName(button, label);
        button.Content = content;
        button.HorizontalAlignment = button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
        // The hover background reaches past the text, which stays on the page margin.
        button.Margin = new Thickness(-8, 0, -8, 0);
        button.Padding = new Thickness(8, 10, 8, 10);
        button.Background = null;
        button.BorderThickness = new Thickness(0);
        return button;
    }

    /// <summary>Collapsible part of a page, drawn as a plain row with a hairline.</summary>
    public static Expander Expander(object header, FrameworkElement content, string? id = null)
    {
        var expander = new Expander
        {
            Header = header,
            Content = content,
            CornerRadius = new CornerRadius(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch
        };
        if (id is not null) AutomationProperties.SetAutomationId(expander, id);
        return expander;
    }

    private const string ColorDictionary = "ms-appx:///Themes/Monochrome.xaml";

    /// <summary>
    /// Dialog in the app colours. A popup resolves control resources outside the page tree,
    /// so the colour dictionary has to be merged into the dialog itself.
    /// </summary>
    public static ContentDialog Dialog(XamlRoot root, string title, object content, string close) => new()
    {
        XamlRoot = root,
        RequestedTheme = Theme,
        Title = title,
        Content = content,
        CloseButtonText = close,
        Resources = { MergedDictionaries = { new ResourceDictionary { Source = new Uri(ColorDictionary) } } }
    };

    public static HyperlinkButton Link(string title, Action click)
    {
        var link = new HyperlinkButton { Content = title, Padding = new Thickness(8, 4, 8, 4), Margin = new Thickness(-8, 0, -8, 0) };
        link.Click += (_, _) => click();
        return link;
    }

    public static string Count(int count, string singular, string plural) => $"{count} {(count == 1 ? singular : plural)}";

    public static void CustomLevel(ComboBox level, TextBox custom)
    {
        void Update() => custom.Visibility = Key(level) == "muu" || custom.Text.Length > 0
            ? Visibility.Visible : Visibility.Collapsed;
        level.SelectionChanged += (_, _) => Update();
        Update();
    }

    public static void Pair(StackPanel form, FrameworkElement a, FrameworkElement b)
    {
        int position = form.Children.IndexOf(a);
        form.Children.Remove(a);
        form.Children.Remove(b);
        form.Children.Insert(position, Columns((a, 1), (b, 1)));
    }

    public static string? Optional(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    public static string Date(string? value) => DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var day) ? day.ToString("d.M.yyyy", Finnish) : value ?? "";
    public static string Iso(CalendarDatePicker picker, bool required = true)
    {
        if (!picker.Date.HasValue)
        {
            if (required)
            {
                throw new InvalidDataException("Valitse päivämäärä.");
            }

            return "";
        }

        return picker.Date.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    public static CalendarDatePicker DateInput(StackPanel form, string label, string? value, string id)
    {
        var calendarStyle = new Style(typeof(CalendarView));
        calendarStyle.Setters.Add(new Setter(FrameworkElement.LanguageProperty, "fi-FI"));
        calendarStyle.Setters.Add(new Setter(CalendarView.FirstDayOfWeekProperty, Windows.Globalization.DayOfWeek.Monday));
        var input = new CalendarDatePicker
        {
            Header = label,
            PlaceholderText = "Valitse päivämäärä",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            DateFormat = "day month year",
            Language = "fi-FI",
            FirstDayOfWeek = Windows.Globalization.DayOfWeek.Monday,
            CalendarViewStyle = calendarStyle
        };
        if (DateOnly.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var date))
        {
            input.Date = new DateTimeOffset(date.ToDateTime(TimeOnly.MinValue));
        }

        AutomationProperties.SetAutomationId(input, id);
        form.Children.Add(input);
        return input;
    }

    public static TextBox Field(StackPanel form, string label, string? value, string id, bool multiline = false)
    {
        var input = new TextBox
        {
            Header = label,
            Text = value ?? "",
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = multiline ? 96 : 0
        };
        AutomationProperties.SetAutomationId(input, id);
        form.Children.Add(input);
        return input;
    }

    public static AutoSuggestBox Suggest(StackPanel form, string label, string? value, IEnumerable<string> values, string id)
    {
        var options = values.Distinct().Order().ToList();
        var input = new AutoSuggestBox
        {
            Header = label,
            Text = value ?? ""
        };
        input.TextChanged += (_, args) =>
        {
            if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            {
                input.ItemsSource = options.Where(s => s.Contains(input.Text, StringComparison.CurrentCultureIgnoreCase)).ToList();
            }
        };
        input.SuggestionChosen += (_, args) => input.Text = (string)args.SelectedItem;
        AutomationProperties.SetAutomationId(input, id);
        form.Children.Add(input);
        return input;
    }

    public static ComboBox Select(StackPanel form, string label, IEnumerable<Choice> choices, string? value, string id)
    {
        var input = Select(label, choices, value, id);
        form.Children.Add(input);
        return input;
    }

    public static ComboBox Select(string? label, IEnumerable<Choice> choices, string? value, string id)
    {
        var input = new ComboBox { Header = label, HorizontalAlignment = HorizontalAlignment.Stretch };
        Fill(input, choices, value);
        AutomationProperties.SetAutomationId(input, id);
        return input;
    }

    /// <summary>Replaces the options and selects the one with the key, or the first.</summary>
    public static void Fill(ComboBox input, IEnumerable<Choice> choices, string? key)
    {
        var options = choices.ToList();
        input.ItemsSource = options;
        input.SelectedItem = options.FirstOrDefault(x => x.Key == key) ?? options.FirstOrDefault();
    }

    public static void Pick(ComboBox input, string key) =>
        input.SelectedItem = ((IEnumerable<Choice>)input.ItemsSource).FirstOrDefault(x => x.Key == key);

    // "all" is the label of a leading option that leaves the filter empty.
    private static IEnumerable<Choice> Choices<T>(IEnumerable<T> items, Func<T, Choice> choice, string? all) =>
        (all is null ? [] : new[] { new Choice("", all) }).Concat(items.Select(choice));
    public static IEnumerable<Choice> Choices(IEnumerable<Athlete> athletes, string? all = null) => Choices(athletes, a => new(a.Id.ToString(), Name(a)), all);
    public static IEnumerable<Choice> Choices(IEnumerable<Discipline> disciplines, string? all = null) => Choices(disciplines, d => new(d.Id.ToString(), d.Name), all);
    public static IEnumerable<Choice> Choices(IEnumerable<Competition> competitions, string? all = null) => Choices(competitions, c => new(c.Id.ToString(), c.Name), all);
    public static IEnumerable<Choice> Choices(IEnumerable<string> values, string? all = null) => Choices(values, v => new(v, v), all);

    /// <summary>Disciplines of the athlete's age category in the year of the chosen date.</summary>
    public static HashSet<long> AllowedDisciplines(Athlete athlete, CalendarDatePicker date)
    {
        int year = date.Date?.Year ?? DateTime.Today.Year;
        return DisciplineCatalog.ForAgeCategory(AgeRules.DisciplineCategory(athlete.BirthYear, year, athlete.Gender), year).Select(d => d.Id).ToHashSet();
    }

    public static string Key(ComboBox input) => (input.SelectedItem as Choice)?.Key ?? "";
    public static long Id(ComboBox input) => long.TryParse(Key(input), out long id) ? id : 0;
    public static CheckBox Check(StackPanel panel, string label, bool value = false)
    {
        var input = new CheckBox
        {
            Content = label,
            IsChecked = value
        };
        panel.Children.Add(input);
        return input;
    }

    public static Button Button(string label, Action action, string? id = null)
    {
        var button = new Button
        {
            Content = label
        };
        button.Click += (_, _) => action();
        if (id is not null)
        {
            AutomationProperties.SetAutomationId(button, id);
        }

        return button;
    }

    public static StackPanel Form() => new()
    {
        Spacing = 12,
        MinWidth = 416,
        MaxWidth = 600
    };
    public static ListView List(IEnumerable<DisplayRow> rows, string prefix, Action<DisplayRow>? open = null)
    {
        var list = new ListView();
        Bind(list, rows, prefix, open, prefix switch
        {
            "ResultRow" => "ResultTemplate",
            "GoalRow" or "DetailGoal" or "AchievedGoal" or "AbandonedGoal" => "GoalTemplate",
            _ => "RowTemplate"
        });
        return list;
    }

    public static void Bind(ListViewBase list, IEnumerable<DisplayRow> rows, string prefix, Action<DisplayRow>? open, string template)
    {
        list.ItemsSource = rows as List<DisplayRow> ?? rows.ToList();
        list.ItemTemplate = (DataTemplate)Application.Current.Resources[template];
        list.SelectionMode = ListViewSelectionMode.Extended;
        list.IsItemClickEnabled = open is not null;
        list.MaxHeight = 600;
        list.Margin = new Thickness(-8, 0, -8, 0);
        list.ContainerContentChanging += (_, args) =>
        {
            if (args.Item is DisplayRow row)
            {
                args.ItemContainer.Padding = new Thickness(8, 0, 8, 0);
                args.ItemContainer.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                AutomationProperties.SetAutomationId(args.ItemContainer, prefix + row.Id);
                AutomationProperties.SetName(args.ItemContainer, row.ToString());
            }
        };
        if (open is not null)
        {
            list.ItemClick += (_, args) =>
            {
                var ctrl = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Control).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                var shift = Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(Windows.System.VirtualKey.Shift).HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down);
                if (!ctrl && !shift && args.ClickedItem is DisplayRow row)
                {
                    open(row);
                }
            };
        }
        list.KeyDown += (_, args) =>
        {
            if (args.Key == Windows.System.VirtualKey.Escape)
            {
                list.SelectedItems.Clear();
                args.Handled = true;
            }
        };
        list.Tapped += (_, args) => ClearSelectionOutsideItem(list, args.OriginalSource as DependencyObject);
    }

    private static void ClearSelectionOutsideItem(ListViewBase list, DependencyObject? current)
    {
        while (current is not (null or ListViewItem or GridViewItem) && !ReferenceEquals(current, list))
        {
            current = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetParent(current);
        }

        if (current is not ListViewItem and not GridViewItem)
        {
            list.SelectedItems.Clear();
        }
    }

    public static readonly Choice[] Levels = [new("", "Ei valintaa"), new("seurakisat", "Seurakisat"), new("koululaiskisat", "Koululaiskisat"), new("seuran_sisaiset", "Seuran sisäiset kisat"), new("seuraottelut", "Seuraottelut"), new("piirikisat", "Piirikisat"), new("pm", "Piirinmestaruuskilpailut (PM)"), new("hallikisat", "Hallikisat"), new("aluekisat", "Aluekisat"), new("pohjola_seuracup", "Pohjola Seuracup"), new("sm", "SM-kilpailut"), new("muu", "Muu")];
    public static string Level(string? code, string? custom = null) => code == "muu" ? custom ?? "Muu" : Levels.FirstOrDefault(l => l.Key == code)?.Label ?? code ?? "";
}
