using Loikka.Infrastructure.Database;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;
using Windows.Storage.Streams;

namespace Loikka_App.Pages;

public sealed partial class SettingsPage
{
    private readonly TextBlock status = Ui.Secondary("");
    private readonly StackPanel resolution = new() { Spacing = 8 };
    private ToggleSwitch? automaticSync;

    private void UpdateSync()
    {
        status.Text = Session.SyncStatus;
        if (automaticSync is { IsEnabled: true }) automaticSync.IsOn = Session.Automatic;
        resolution.Children.Clear();
        if (Session.Conflict is not { } conflict) return;
        resolution.Children.Add(Ui.Text("Samaa merkintää on muutettu kahdella laitteella.", 16));
        resolution.Children.Add(Ui.Secondary("Tämä tietokone: " + conflict.Local));
        resolution.Children.Add(Ui.Secondary("Toinen laite: " + conflict.Remote));
        resolution.Children.Add(Ui.Button("Säilytä tietokoneen tieto", () => _ = Act(() => Session.ResolveSync(true))));
        resolution.Children.Add(Ui.Button("Säilytä toisen laitteen tieto", () => _ = Act(() => Session.ResolveSync(false))));
    }
    private StackPanel SyncSection()
    {
        var panel = new StackPanel { Spacing = 12 };
        automaticSync = null;
        if (status.Parent is Panel old) old.Children.Remove(status);
        if (resolution.Parent is Panel previous) previous.Children.Remove(resolution);
        panel.Children.Add(status);
        panel.Children.Add(resolution);
        UpdateSync();
        if (!Session.Linked)
        {
            panel.Children.Add(Ui.Secondary("Yhdistä nykyiseen päiväkirjaan sen palautuskoodilla. Säilytä koodi yksityisesti."));
            var code = new PasswordBox { Header = "Palautuskoodi" };
            panel.Children.Add(code);
            panel.Children.Add(Ui.Button("Yhdistä päiväkirjaan", () => _ = Act(async () =>
            {
                await Session.Connect(code.Password.Trim());
                if (Active) await Refresh();
            })));
            return panel;
        }
        var toggle = new ToggleSwitch { Header = "Automaattinen synkronointi", OnContent = "Käytössä", OffContent = "Pois", IsOn = Session.Automatic };
        automaticSync = toggle;
        toggle.Toggled += (_, _) =>
        {
            if (!toggle.IsEnabled || toggle.IsOn == Session.Automatic) return;
            _ = Act(async () =>
            {
                toggle.IsEnabled = false;
                try { await Session.SetAutomaticSync(toggle.IsOn); }
                finally
                {
                    toggle.IsOn = Session.Automatic;
                    toggle.IsEnabled = true;
                }
            });
        };
        panel.Children.Add(toggle);
        panel.Children.Add(Ui.Button("Synkronoi nyt", () => _ = Act(() => Session.SyncNow(true)), "SyncNow"));
        panel.Children.Add(Ui.Secondary("Loikka lähettää muutokset salattuina palveluun loikka.finnvek.com. Yhdistä vain oma puhelimesi."));
        panel.Children.Add(Ui.Button("Yhdistä puhelin", () => _ = Act(ShowPair), "PairPhone"));
        panel.Children.Add(Ui.Button("Näytä palautuskoodi", () => _ = Act(async () =>
        {
            var content = new StackPanel { Spacing = 12 };
            content.Children.Add(Ui.Secondary("Tallenna tämä koodi turvallisesti. Sillä voi avata päiväkirjan uudella tietokoneella."));
            content.Children.Add(new TextBox { Text = JournalSync.Recovery(Session.Database), IsReadOnly = true, TextWrapping = TextWrapping.Wrap });
            await Session.Edit("Palautuskoodi", content, null);
        })));
        panel.Children.Add(Ui.Button("Katkaise puhelimen yhteys", () => _ = Act(async () =>
        {
            if (!await Session.Confirm("Katkaistaanko yhteys?", "Uudet tiedot eivät enää siirry. Puhelimeen tallennetut tiedot jäävät laitteelle.")) return;
            await Session.RevokePhone();
            Success("Puhelimen käyttöoikeus poistettiin.");
        })));
        return panel;
    }
    private async Task ShowPair()
    {
        var url = await Session.PairPhone();
        using var qr = QRCodeGenerator.GenerateQrCode(url, QRCodeGenerator.ECCLevel.M);
        using var png = new PngByteQRCode(qr);
        using var stream = new InMemoryRandomAccessStream();
        using var writer = new DataWriter(stream);
        writer.WriteBytes(png.GetGraphic(8));
        await writer.StoreAsync();
        stream.Seek(0);
        var image = new BitmapImage();
        await image.SetSourceAsync(stream);
        var content = new StackPanel { Spacing = 12 };
        content.Children.Add(Ui.Secondary("Lue koodi puhelimen kameralla ja avaa linkki Loikassa. Koodi toimii kerran viiden minuutin ajan. Uusi puhelin korvaa edellisen."));
        content.Children.Add(new Image { Source = image, Width = 248, Height = 248 });
        content.Children.Add(new TextBox { Header = "Vaihtoehtoinen yhdistämislinkki", Text = url, IsReadOnly = true, TextWrapping = TextWrapping.Wrap });
        await Session.Edit("Yhdistä puhelin", content, null);
    }
}
