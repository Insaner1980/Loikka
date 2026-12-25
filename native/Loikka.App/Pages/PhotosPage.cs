using Loikka.Core.Models;
using Loikka_App.Services;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Loikka_App.Pages;

public sealed partial class PhotosPage : NativePage
{
    internal const string CompetitionsKey = "competitions";
    public PhotosPage(AppSession session) : base(session, "Photos", "Kuvat")
    {
        Command("Lisää kuva", Symbol.Add, Add, "AddPhoto");
        Command("Peruuta valinta", Symbol.Cancel, ClearSelection);
        Command("Poista valitut", Symbol.Delete, () => _ = Act(async () =>
        {
            var photos = Selected();
            if (photos.Count == 0 || !await Session.Confirm("Poista kuvat?", $"Poistetaan {photos.Count} kuvan galleriatiedot. Kuva- ja pikkukuvatiedostot voidaan poistaa Loikan kuvakansioista, jos niitä ei käytetä muissa kuvissa tai profiileissa. Ulkopuoliset alkuperäistiedostot säilyvät."))
            {
                return;
            }

            await new NativeFiles(Session).DeletePhotos(photos);
            await Refresh();
        }));
        Command("Liitä urheilijaan", Symbol.People, () => _ = Act(() => Reassign(false)));
        Command("Liitä kilpailuun", Symbol.Calendar, () => _ = Act(() => Reassign(true)));
    }

    private List<Photo> Selected() => SelectedRows().Select(r => (Photo)r.Data).ToList();
    private void Add() => Open(() => PhotoActions.Add(Session));
    private async Task Reassign(bool competition)
    {
        var photos = Selected();
        if (photos.Count == 0)
        {
            return;
        }

        var form = Ui.Form();
        var choices = competition ? Ui.Choices(await Session.Run(db => db.GetCompetitionsAsync())) : Ui.Choices(await Session.Run(db => db.GetAthletesAsync()));
        var target = Ui.Select(form, competition ? "Kilpailu" : "Urheilija", choices, null, "PhotoReassignTarget");
        var changed = await Session.Edit("Liitä valitut kuvat", form, async () =>
        {
            long targetId = Ui.Id(target);
            if (targetId == 0)
            {
                throw new InvalidDataException("Valitse kohde.");
            }

            await Session.Run(db => db.ReassignPhotosAsync(photos.Select(p => p.Id), competition ? CompetitionsKey : "athletes", targetId));
        });
        if (changed) await Refresh();
    }

    protected override async Task Load(int request)
    {
        var (photos, athletes, competitions, participants) = await Session.Run(async db => (
            await db.GetPhotosAsync(),
            await db.GetAthletesAsync(),
            await db.GetCompetitionsAsync(),
            (await db.GetParticipantsAsync()).Select(p => (p.CompetitionId, p.AthleteId)).ToHashSet()));
        var people = athletes.ToDictionary(a => a.Id);
        var events = competitions.ToDictionary(c => c.Id);
        if (!IsCurrent(request))
        {
            return;
        }

        Body.Children.Clear();
        var files = new NativeFiles(Session);
        var athlete = Ui.Select("Urheilija", Ui.Choices(athletes, "Kaikki urheilijat"), "", "PhotoAthleteFilter");
        var competition = Ui.Select("Kilpailu", Ui.Choices(competitions, "Kaikki kilpailut"), "", "PhotoCompetitionFilter");
        var year = Ui.Select("Vuosi", Ui.Choices(photos.Where(p => p.CreatedAt.Length >= 4).Select(p => p.CreatedAt[..4]).Distinct().OrderDescending(), "Kaikki vuodet"), "", "PhotoYearFilter");
        Body.Children.Add(Ui.Columns((athlete, 1), (competition, 1.15), (year, .65)));
        var count = Ui.Secondary("");
        Body.Children.Add(count);
        var host = new StackPanel();
        Body.Children.Add(host);
        void Draw()
        {
            var selectedIds = SelectedRows().Select(r => r.Id).ToHashSet();
            var (athleteId, competitionId, selectedYear) = (Ui.Id(athlete), Ui.Id(competition), Ui.Key(year));
            var filtered = photos.Where(p => MatchesPhoto(p, athleteId, competitionId, selectedYear, participants)).OrderByDescending(p => p.CreatedAt).ThenByDescending(p => p.Id).ToList();
            var rows = filtered.Select(p => Row(p, people, events, files)).ToList();
            host.Children.Clear();
            var list = new GridView();
            Ui.Bind(list, rows, "PhotoRow", row => Session.Window.ShowViewer(filtered, filtered.FindIndex(p => p.Id == row.Id), () => _ = Act(Refresh)), "PhotoTemplate");
            SelectionCommands(list);
            list.SelectionChanged += (_, _) => count.Text = CountText(filtered.Count, list.SelectedItems.Count);
            foreach (var row in rows.Where(r => selectedIds.Contains(r.Id)))
            {
                list.SelectedItems.Add(row);
            }

            if (filtered.Count == 0)
            {
                host.Children.Add(Ui.Secondary("Ei kuvia valituilla suodattimilla."));
            }

            host.Children.Add(list);
            count.Text = CountText(filtered.Count, list.SelectedItems.Count);
        }

        athlete.SelectionChanged += (_, _) => Draw();
        competition.SelectionChanged += (_, _) => Draw();
        year.SelectionChanged += (_, _) => Draw();
        Draw();
    }
    private static string CountText(int count, int selected) => Ui.Count(count, "kuva", "kuvaa") + (selected > 0 ? $", {selected} valittuna" : "");

    private static DisplayRow Row(Photo p, Dictionary<long, Athlete> athletes, Dictionary<long, Competition> competitions, NativeFiles files)
    {
        var competition = p.EntityType == CompetitionsKey ? competitions.GetValueOrDefault(p.EntityId) : null;
        var athlete = p.EntityType == "athletes" ? athletes.GetValueOrDefault(p.EntityId) : null;
        bool thumbnail = p.ThumbnailPath is not null && File.Exists(files.Resolve(p.ThumbnailPath));
        return new DisplayRow(p.Id, p.EventName ?? competition?.Name ?? p.OriginalName,
            Ui.Join(athlete?.FirstName, Ui.Date(p.CreatedAt.Split(' ')[0])), p, files.ImageUri(thumbnail ? p.ThumbnailPath : p.FilePath)?.AbsoluteUri);
    }

    private static bool MatchesPhoto(Photo p, long athleteId, long competitionId, string year, HashSet<(long, long)> participants) =>
        (athleteId == 0 || p.EntityType == "athletes" && p.EntityId == athleteId ||
            p.EntityType == CompetitionsKey && participants.Contains((p.EntityId, athleteId))) &&
        (competitionId == 0 || p.EntityType == CompetitionsKey && p.EntityId == competitionId) &&
        (year == "" || p.CreatedAt.StartsWith(year));
}

internal static class PhotoActions
{
    public static async Task<bool> Add(AppSession session)
    {
        var files = new NativeFiles(session);
        string? selected = await files.PickImage();
        if (selected is null)
        {
            return false;
        }

        var (athletes, competitions) = await session.Run(async db => (
            await db.GetAthletesAsync(),
            await db.GetCompetitionsAsync()));
        var form = Ui.Form();
        form.Children.Add(new Image { Source = new BitmapImage(new Uri(selected)), Height = 200, Stretch = Microsoft.UI.Xaml.Media.Stretch.Uniform });
        var athlete = Ui.Select(form, "Urheilija", Ui.Choices(athletes), null, "PhotoAthlete");
        var competition = Ui.Select(form, "Kilpailu", Ui.Choices(competitions, "Muu tapahtuma / urheilijan kuva"), "", "PhotoCompetition");
        var caption = Ui.Field(form, "Tapahtuman nimi", null, "PhotoCaption");
        return await session.Edit("Lisää kuva", form, async () =>
        {
            string entity = Ui.Id(competition) > 0 ? PhotosPage.CompetitionsKey : "athletes";
            long id = Ui.Id(competition) > 0 ? Ui.Id(competition) : Ui.Id(athlete);
            await files.AddPhoto(selected, entity, id, Ui.Optional(caption.Text));
        });
    }
}
