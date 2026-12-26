using Loikka.Core.Models;
using Loikka.Infrastructure.Migration;
using Loikka_App.Services;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using System.Text.Json;
using Loikka.Infrastructure.GoogleDrive;
using System.Diagnostics;
namespace Loikka_App.Pages;

public sealed partial class SettingsPage : NativePage
{
    private readonly HttpClient http = new()
    {
        Timeout = TimeSpan.FromMinutes(5)
    };
    private readonly CancellationTokenSource cloudLifetime = new();
    private readonly CancellationToken cloudToken;
    private GoogleOAuthClient? oauth;
    private DriveClient? drive;
    private DriveBackupService? backups;
    private CancellationTokenSource? job;
    private readonly List<Button> cloudCommands = [];
    private Button? cancelDrive;
    private TextBlock? cloudStatus;
    private ListView? backupList;
    public SettingsPage(AppSession session) : base(session, "Settings", "Asetukset")
    {
        cloudToken = cloudLifetime.Token;
        Body.Spacing = 0;
        Loaded += (_, _) => Session.SyncUpdated += UpdateSync;
        Unloaded += (_, _) => Session.SyncUpdated -= UpdateSync;
        Unloaded += (_, _) =>
        {
            cloudLifetime.Cancel();
            cloudLifetime.Dispose();
            http.Dispose();
        };
    }
    protected override async Task Load(int request)
    {
        var data = new StackPanel { Spacing = 12 };
        var cloud = new StackPanel { Spacing = 12 };
        var preferences = await Session.ReadPreferences();
        if (!IsCurrent(request)) return;
        Body.Children.Clear();
        void Section(string title, string description, Symbol symbol, StackPanel content, string id)
        {
            var labels = new StackPanel { Spacing = 2 };
            labels.Children.Add(Ui.Text(title, 17));
            labels.Children.Add(Ui.Secondary(description));
            var header = Ui.Columns((new SymbolIcon(symbol), 0), (labels, 1));
            header.ColumnSpacing = 16;
            header.Margin = new Thickness(0, 14, 0, 14);
            var section = Ui.Expander(header, content, id);
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(section, title);
            Body.Children.Add(section);
        }
        var legacy = new StackPanel { Spacing = 10 };
        var restore = new StackPanel { Spacing = 10 };
        var about = new StackPanel { Spacing = 10 };
        data.Children.Add(Ui.Secondary("JSON-tiedostoon tallentuvat urheilijat, tulokset, kilpailut, tavoitteet ja mitalit. Kuvat, osallistujat ja asetukset jäävät pois."));
        data.Children.Add(Ui.Button("Vie tiedot JSON-tiedostoon", () => _ = Act(Export), "ExportJson"));
        data.Children.Add(Ui.Button("Tuo JSON-tiedosto", () => _ = Act(Import), "ImportJson"));
        legacy.Children.Add(Ui.Secondary("Versiot 17–20 ovat tuettuja. Loikka tarkistaa tiedot ennen siirtoa. Alkuperäiset tiedot säilyvät."));
        legacy.Children.Add(Ui.Button("Siirrä vanhan Loikan tietohakemisto", () => _ = Act(Migrate), "MigrateLegacy"));
        Section("Ulkoasu", "Vaalea tai tumma teema", (Symbol)0xE706, ThemeSection(preferences), "AppearanceSettings");
        Section("Synkronointi", "Tietokone ja puhelin", Symbol.Sync, SyncSection(), "SyncSettings");
        DriveSection(cloud, restore, preferences);
        Section("Varmuuskopiointi", "Google Drive ja yhteyden hallinta", Symbol.Upload, cloud, "BackupSettings");
        Section("Tietojen palauttaminen", "Valitse palautettava varmuuskopio Google Drivesta", Symbol.Undo, restore, "RestoreSettings");
        Section("Tietojen tuonti ja vienti", "Siirrä tiedot JSON-tiedostona", Symbol.Switch, data, "DataSettings");
        Section("Siirtyminen vanhasta Loikasta", "Tuo vanhan Windows-version paikalliset tiedot", Symbol.Folder, legacy, "LegacySettings");
        about.Children.Add(Ui.Button("Käyttöohje", () => _ = Act(Help), "OpenHelp"));
        Section("Ohje ja tietoja sovelluksesta", $"Loikka Windowsille {typeof(App).Assembly.GetName().Version!.ToString(3)}", Symbol.Help, about, "HelpSettings");
    }
    private StackPanel ThemeSection(Dictionary<string, JsonElement> preferences)
    {
        var panel = new StackPanel { Spacing = 12 };
        var theme = Ui.Select(panel, "Teema", [new("device", "Laitteen mukaan"), new("light", "Vaalea"), new("dark", "Tumma")],
            AppSession.ThemeOf(preferences), "ThemeChoice");
        theme.HorizontalAlignment = HorizontalAlignment.Left;
        theme.MinWidth = 260;
        theme.SelectionChanged += (_, _) => _ = Act(async () =>
        {
            var choice = Ui.Key(theme);
            await Session.SetPreference(AppSession.ThemeKey, choice);
            Session.Window.ApplyTheme(choice);
        });
        panel.Children.Add(Ui.Secondary("Laitteen mukaan seuraa Windowsin sovellusten tummaa tai vaaleaa tilaa."));
        return panel;
    }
    private void Success(string message) => ShowMessage(InfoBarSeverity.Success, message);
    private async Task Export()
    {
        var path = await new NativeFiles(Session).SaveJson("Loikka-" + DateTime.Today.ToString("yyyy-MM-dd"));
        if (path is null)
        {
            return;
        }
        await Session.Run(db => db.ExportFileAsync(path));
        Success("Tiedot viety onnistuneesti.");
    }
    private async Task Import()
    {
        var path = await new NativeFiles(Session).Pick(".json");
        if (path is null)
        {
            return;
        }
        var data = await Loikka.Infrastructure.Database.LocalDatabase.ReadImportFileAsync(path, cloudToken);
        await Session.Run(db => db.ValidateImportAsync(data));
        if (!await Session.Confirm("Tuo tiedot?", $"Urheilijoita {data.Athletes.Count}, tuloksia {data.Results.Count}, kilpailuja {data.Competitions.Count}, tavoitteita {data.Goals.Count}, mitaleita {data.Medals.Count}.\nSamojen tunnisteiden kentät päivitetään. Muut tiedot ja suhteet säilytetään. Ennen tuontia säilytetään palautuskopio."))
        {
            return;
        }
        await Session.Run(db => db.ImportAsync(data));
        await Session.ReloadPreferences();
        Success("Tiedot tuotu. Päivittyneet tiedot näkyvät kaikilla sivuilla.");
    }
    private async Task Migrate()
    {
        var source = await new NativeFiles(Session).Folder();
        if (source is null)
        {
            return;
        }
        if (!await Session.Confirm("Siirrä vanhat tiedot?", "Sulje vanha Loikka ennen jatkamista. Valitusta hakemistosta kopioidaan tietokanta ja kuvat. Nykyinen natiivin sovelluksen aineisto säilytetään palautuskopiona. Alkuperäiseen hakemistoon ei kirjoiteta."))
        {
            return;
        }
        var stage = Session.Database.RootPath + ".legacy-" + Guid.NewGuid().ToString("N");
        var report = await Session.Run(_ => LegacyMigrationService.MigrateAsync(source, stage));
        var counts = string.Join("\n", report.TableCounts.Select(p => $"{p.Key}: {p.Value}"));
        string exceptions = report.Exceptions.Count == 0 ? "Ei raportoituja poikkeuksia." : string.Join("\n", report.Exceptions);
        if (!await Session.Confirm("Tarkista siirron tulos", counts + "\n\n" + exceptions + (Session.Linked ? "\n\nAutomaattinen synkronointi keskeytetään, jotta voit tarkistaa tiedot ennen niiden yhdistämistä." : "") + "\n\nAktivoidaanko kopio?"))
        {
            Directory.Delete(stage, true);
            return;
        }
        await Session.ReplaceDataRoot(_ => SnapshotRestoreService.RestoreSnapshotAsync(stage, Session.Database.RootPath, cancellationToken: cloudToken, pauseSync: true));
        await Session.ReloadPreferences();
        if (!Active) return;
        await Refresh();
        Success("Kopio aktivoitu. Vanha aineisto ja palautuskopio on säilytetty. Tarkista kuvat ja aiemmat tulokset." +
            (Session.Linked ? " Voit jatkaa automaattista synkronointia tarkistuksen jälkeen asetuksista." : ""));
    }
    private sealed record HelpSection(string Title, string Description, List<HelpContent> Content, List<string> Keywords);
    private sealed record HelpContent(string Type, string? Text, List<string>? Items, List<HelpRow>? Rows, List<string>? Headers);
    private sealed record HelpRow(List<string> Cols);
    private async Task Help()
    {
        var sections = JsonSerializer.Deserialize<List<HelpSection>>(await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Assets", "Help.json"), cloudToken), LegacyJson.Options) ?? [];
        var form = Ui.Form();
        var search = Ui.Field(form, "Hae ohjeista", "", "HelpSearch");
        var content = new StackPanel
        {
            Spacing = 12
        };
        var scroll = new ScrollViewer { Content = content, MaxHeight = 400 };
        var back = new Button { Content = "Takaisin aiheisiin" };
        back.Click += (_, _) => Draw();
        form.Children.Add(back);
        form.Children.Add(scroll);
        void Draw()
        {
            content.Children.Clear();
            back.Visibility = Visibility.Collapsed;
            scroll.ChangeView(null, 0, null);
            string query = search.Text.Trim();
            var matches = sections.Select(section => MatchHelpSection(section, query))
                .Where(match => query.Length == 0 || match.Score > 0).OrderByDescending(match => match.Score).ToList();
            if (matches.Count == 0)
            {
                content.Children.Add(Ui.Text("Ei hakutuloksia."));
            }
            foreach (var match in matches)
            {
                var section = match.Section;
                content.Children.Add(Ui.Button(section.Title, () =>
                {
                    ShowHelpSection(content, section);
                    scroll.ChangeView(null, 0, null);
                    back.Visibility = Visibility.Visible;
                    back.Focus(FocusState.Programmatic);
                }));
                content.Children.Add(Ui.Secondary(match.Excerpt));
            }
        }
        search.TextChanged += (_, _) => Draw();
        Draw();
        await Session.ShowContent("Loikan käyttöohje", form);
    }
    private void ConnectServices()
    {
        if (oauth is not null)
        {
            return;
        }
        var configuration = OAuthClientConfiguration.LoadFromDeploymentDirectory(AppContext.BaseDirectory);
        oauth = new GoogleOAuthClient(http, configuration, new WindowsTokenStore(Path.Combine(Session.Database.RootPath, "google-tokens.dpapi")));
        drive = new DriveClient(http, oauth);
        backups = new DriveBackupService(drive, Session.Database);
    }
    private void DriveSection(StackPanel cloud, StackPanel restore, Dictionary<string, JsonElement> preferences)
    {
        cloudCommands.Clear();
        cloudStatus = Ui.Secondary("Google Drive -yhteyttä ei ole tarkistettu. Varmuuskopiointi käynnistyy omasta komennostasi.");
        cloudStatus.Margin = new Thickness(0, 20, 0, 4);
        Body.Children.Add(cloudStatus);
        void Button(string label, Func<CancellationToken, Task> action, string id)
        {
            var button = Ui.Button(label, () => _ = Act(() => CloudWork(action)), id);
            cloudCommands.Add(button);
            (id == "RestoreLatestDrive" ? restore : cloud).Children.Add(button);
        }
        Button("Yhdistä Google Driveen", async ct =>
        {
            ConnectServices();
            await Session.TrackStorage(() => oauth!.ConnectAsync((uri, _) =>
            {
                Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
                return Task.CompletedTask;
            }, ct));
            var account = await Session.TrackStorage(() => oauth!.GetStatusAsync(ct));
            cloudStatus.Text = account.IsAuthenticated ? $"Yhdistetty: {account.UserEmail}" : "Kirjautumista ei vahvistettu.";
            await ListBackups(ct);
        }, "ConnectDrive");
        Button("Tarkista yhteys ja varmuuskopiot", async ct =>
        {
            ConnectServices();
            var account = await Session.TrackStorage(() => oauth!.GetStatusAsync(ct));
            cloudStatus.Text = account.IsAuthenticated ? $"Yhdistetty: {account.UserEmail}" : "Google Driveen ei ole kirjauduttu.";
            if (account.IsAuthenticated)
            {
                await ListBackups(ct);
            }
        }, "RefreshDrive");
        Button("Katkaise yhteys", DisconnectDrive, "DisconnectDrive");
        Button("Varmuuskopioi Driveen", ct => Transfer(true, null, ct), "UploadDrive");
        Button("Palauta viimeisin varmuuskopio", ct => Transfer(false, null, ct), "RestoreLatestDrive");
        var panel = new StackPanel
        {
            Spacing = 12
        };
        backupList = Ui.List([], "DriveBackup");
        panel.Children.Add(backupList);
        panel.Children.Add(Ui.Button("Palauta valittu", () => _ = Act(() => CloudWork(ct => backupList.SelectedItem is DisplayRow row ? Transfer(false, ((DriveBackup)row.Data).Id, ct) : Task.CompletedTask))));
        panel.Children.Add(Ui.Button("Poista valittu tietokantakopio", () => _ = Act(() => CloudWork(DeleteSelectedBackup))));
        bool expanded = preferences.TryGetValue("loikka-backups-expanded", out var value) && value.ValueKind == JsonValueKind.True;
        var expander = Ui.Expander("Pilven varmuuskopiot", panel);
        expander.IsExpanded = expanded;
        expander.Expanding += (_, _) => _ = Act(() => Session.SetPreference("loikka-backups-expanded", true));
        expander.Collapsed += (_, _) => _ = Act(() => Session.SetPreference("loikka-backups-expanded", false));
        restore.Children.Add(expander);
        cancelDrive = Ui.Button("Peruuta pilvisiirto", () => job?.Cancel(), "CancelDrive");
        cancelDrive.Visibility = Visibility.Collapsed;
        Body.Children.Add(cancelDrive);
    }
    private async Task CloudWork(Func<CancellationToken, Task> action)
    {
        if (job is not null)
        {
            return;
        }
        using var current = CancellationTokenSource.CreateLinkedTokenSource(cloudToken, Session.LifetimeToken);
        job = current;
        cancelDrive!.Visibility = Visibility.Visible;
        foreach (var button in cloudCommands)
        {
            button.IsEnabled = false;
        }
        try
        {
            await action(current.Token);
        }
        catch (OperationCanceledException)
        {
            if (Active)
            {
                Success("Pilvitoiminto peruttu.");
            }
        }
        finally
        {
            job = null;
            cancelDrive.Visibility = Visibility.Collapsed;
            foreach (var button in cloudCommands)
            {
                button.IsEnabled = true;
            }
        }
    }
    private async Task ListBackups(CancellationToken token)
    {
        var values = await Session.TrackStorage(() => drive!.ListBackupsAsync(token));
        if (!Active || backupList is null)
        {
            return;
        }
        backupList.ItemsSource = values.Select((b, i) => new DisplayRow(i + 1, b.Name, $"{b.CreatedAt}  /  {(b.SizeBytes.HasValue ? b.SizeBytes.Value.ToString("N0", Ui.Finnish) + " tavua" : "Koko ei tiedossa")}", b)).ToList();
    }
    private async Task Transfer(bool upload, string? backupId, CancellationToken token)
    {
        ConnectServices();
        var options = await SelectTransferOptions(upload, backupId, token);
        if (options is null)
        {
            return;
        }
        if (!upload && !await Session.Confirm("Vahvista palautus", "Valitut tiedot palautetaan vasta tarkistuksen jälkeen. Nykyinen aineisto säilytetään palautuskopiona."))
        {
            return;
        }
        cloudStatus!.Text = upload ? "Varmuuskopioidaan…" : "Ladataan ja tarkistetaan palautusta…";
        var report = upload
            ? await Session.Run(_ => backups!.UploadAsync(options, token))
            : await Session.ReplaceDataRoot(_ => backups!.RestoreAsync(backupId, options, token));
        if (!upload)
        {
            await Session.ReloadPreferences();
        }
        cloudStatus.Text = $"Siirretty {report.ItemsTransferred} kohdetta. {(report.Warnings.Count > 0 ? string.Join("\n", report.Warnings) : "Siirto valmis.")}";
        await ListBackups(token);
    }
    /// <summary>List item with a hanging indent.</summary>
    private static Grid HelpItem(string text) => Ui.Columns((Ui.Secondary("–"), 0), (Ui.Text(text), 1));
    private static (HelpSection Section, int Score, string Excerpt) MatchHelpSection(HelpSection section, string query)
    {
        if (query.Length == 0) return (section, 0, section.Description);
        int score = 0;
        string excerpt = "";
        MatchHelpText(section.Title, query, 10, ref score, ref excerpt);
        MatchHelpText(section.Description, query, 5, ref score, ref excerpt);
        foreach (string keyword in section.Keywords) MatchHelpText(keyword, query, 3, ref score, ref excerpt);
        foreach (var part in section.Content)
        {
            MatchHelpText(part.Text, query, 2, ref score, ref excerpt, true);
            foreach (string item in part.Items ?? []) MatchHelpText(item, query, 1, ref score, ref excerpt);
            foreach (string cell in (part.Rows ?? []).SelectMany(row => row.Cols)) MatchHelpText(cell, query, 1, ref score, ref excerpt);
        }
        return (section, score, excerpt);
    }
    private static void MatchHelpText(string? text, string query, int weight, ref int score, ref string excerpt, bool snippet = false)
    {
        if (text is null) return;
        int index = text.IndexOf(query, StringComparison.CurrentCultureIgnoreCase);
        if (index < 0) return;
        score += weight;
        if (excerpt.Length > 0) return;
        int start = snippet ? Math.Max(0, index - 20) : 0;
        int end = snippet ? Math.Min(text.Length, index + query.Length + 40) : text.Length;
        excerpt = (start > 0 ? "…" : "") + text[start..end] + (end < text.Length ? "…" : "");
    }
    private static void ShowHelpSection(StackPanel content, HelpSection section)
    {
        content.Children.Clear();
        content.Children.Add(Ui.Text(section.Title, 24));
        foreach (var part in section.Content)
        {
            if (part.Text is not null) content.Children.Add(Ui.Text(part.Text, part.Type == "heading" ? 20 : 16));
            foreach (var item in part.Items ?? []) content.Children.Add(HelpItem(item));
            if (part.Headers is not null) content.Children.Add(Ui.Text(string.Join("  /  ", part.Headers)));
            foreach (var row in part.Rows ?? []) content.Children.Add(Ui.Text(string.Join("  /  ", row.Cols)));
        }
    }

    private async Task DisconnectDrive(CancellationToken ct)
    {
        ConnectServices();
        if (await Session.Confirm("Katkaise yhteys?", "Kirjautuminen poistetaan tältä tietokoneelta. Pilven varmuuskopiot säilyvät."))
        {
            await Session.TrackStorage(() => oauth!.DisconnectAsync(ct));
            cloudStatus!.Text = "Yhteys katkaistu.";
            if (backupList is not null)
            {
                backupList.ItemsSource = null;
            }
        }
    }

    private async Task DeleteSelectedBackup(CancellationToken ct)
    {
        if (backupList?.SelectedItem is not DisplayRow row)
        {
            return;
        }
        ConnectServices();
        var backup = (DriveBackup)row.Data;
        if (await Session.Confirm("Poista tietokantakopio Drivesta?", backup.Name + "\n\nDrivesta poistetaan vain tämä tietokantatiedosto. Kuvat, kuvakansiot ja sisältöluettelo (manifesti) säilyvät Drivessa. Paikalliset tiedot säilyvät."))
        {
            await Session.TrackStorage(() => drive!.DeleteBackupAsync(backup.Id, ct));
            await ListBackups(ct);
        }
    }

    private async Task<List<Choice>> TransferChoices(bool upload, string? backupId, bool includeDatabase, CancellationToken token)
    {
        var choices = new List<Choice>();
        if (upload)
        {
            foreach (var photo in await Session.Run(_ => Task.FromResult(backups!.ListLocalPhotos())))
            {
                choices.Add(new(photo.Path, photo.RelativePath));
            }
        }
        else
        {
            foreach (var photo in await Session.TrackStorage(() => backups!.ListRestorePhotosAsync(backupId, includeDatabase, token)))
            {
                choices.Add(new(photo.Id, photo.RelativePath + "  /  " + photo.CreatedAt));
            }
        }
        return choices;
    }

    private static void ApplyTransferChoices(ListView list, List<Choice> choices, HashSet<string> retained)
    {
        list.ItemsSource = choices;
        foreach (var choice in choices.Where(c => retained.Contains(c.Key)))
        {
            list.SelectedItems.Add(choice);
        }
    }

    private static async Task LoadTransferChoices(ListView list, InfoBar errorBar, Func<Task<List<Choice>>> load, Func<bool> isCurrent)
    {
        list.IsEnabled = false;
        var retained = list.SelectedItems.OfType<Choice>().Select(c => c.Key).ToHashSet();
        try
        {
            var choices = await load();
            if (!isCurrent()) return;
            ApplyTransferChoices(list, choices, retained);
            list.IsEnabled = true;
        }
        catch (Exception error)
        {
            if (!isCurrent()) return;
            errorBar.Message = error.Message;
            errorBar.IsOpen = true;
        }
    }

    private async Task<DriveSelection?> SelectTransferOptions(bool upload, string? backupId, CancellationToken token)
    {
        var form = Ui.Form();
        var database = Ui.Check(form, "Tietokanta", true);
        var profiles = Ui.Check(form, "Profiilikuvat", true);
        var gallery = Ui.Check(form, "Gallerian kuvat", true);
        var individual = Ui.Check(form, "Valitse yksittäiset kuvat");
        var list = new ListView
        {
            Visibility = Visibility.Collapsed,
            DisplayMemberPath = "Label",
            SelectionMode = ListViewSelectionMode.Multiple,
            MaxHeight = 240
        };
        form.Children.Add(list);
        var selectionError = new InfoBar
        {
            Severity = InfoBarSeverity.Error,
            IsClosable = false
        };
        form.Children.Add(selectionError);
        using var optionLifetime = CancellationTokenSource.CreateLinkedTokenSource(token);
        int generation = 0;
        async void ReloadChoices(object sender, RoutedEventArgs args)
        {
            int request = ++generation;
            selectionError.IsOpen = false;
            if (individual.IsChecked != true)
            {
                list.Visibility = Visibility.Collapsed;
                return;
            }
            list.Visibility = Visibility.Visible;
            await LoadTransferChoices(list, selectionError,
                () => TransferChoices(upload, backupId, database.IsChecked == true, optionLifetime.Token),
                () => request == generation && !optionLifetime.IsCancellationRequested);
        }
        individual.Checked += ReloadChoices;
        individual.Unchecked += ReloadChoices;
        if (!upload)
        {
            database.Checked += ReloadChoices;
            database.Unchecked += ReloadChoices;
        }
        form.Children.Add(Ui.Text("Yksittäisvalinnassa tyhjä valinta tarkoittaa, ettei kuvia siirretä. Tietokannan palautus korvaa nykyisen aineiston; sitä edeltävä aineisto säilytetään palautuskopiona." + (upload ? " Kuvat valitaan Loikan kuvakansioista. Mukaan voi tulla myös säilyneitä kuvatiedostoja, joihin nykyiset tiedot eivät enää viittaa." : "")));
        DriveSelection? options = null;
        try
        {
            await Session.Edit(upload ? "Varmuuskopioi Driveen" : "Palauta Drivesta", form, () =>
            {
                if (individual.IsChecked == true && !list.IsEnabled)
                    throw new InvalidDataException(selectionError.IsOpen ? selectionError.Message : "Odota kuvaluettelon latautumista.");
                var selected = individual.IsChecked == true ? list.SelectedItems.OfType<Choice>().Select(c => c.Key).ToArray() : null;
                options = new DriveSelection(database.IsChecked == true, profiles.IsChecked == true, gallery.IsChecked == true, selected);
                return Task.CompletedTask;
            });
        }
        finally
        {
            await optionLifetime.CancelAsync();
        }
        return options;
    }
}
