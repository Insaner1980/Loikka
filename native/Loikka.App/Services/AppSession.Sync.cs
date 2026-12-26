using Loikka.Infrastructure.Database;
using Microsoft.UI.Xaml;

namespace Loikka_App.Services;

public sealed partial class AppSession
{
    private JournalSync? journal;
    private readonly Dictionary<string, bool> choices = [];
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(10) };
    private bool syncing;
    public bool Linked => journal != null;
    public string SyncStatus { get; private set; } = "Ei yhdistetty";
    public SyncConflict? Conflict { get; private set; }
    public event Action? SyncUpdated;

    partial void ReloadJournal()
    {
        choices.Clear();
        Conflict = null;
        journal = null;
        if (File.Exists(JournalSync.OwnerPath(Database)))
        {
            try { journal = new(Database, JournalSync.Recovery(Database)); }
            catch (Exception error) when (error is InvalidDataException or System.Security.Cryptography.CryptographicException)
            {
                Status("Avaa asetukset ja anna palautuskoodi.", true);
                return;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                Status("Synkronoinnin tietoja ei voitu lukea. Tarkista tiedoston käyttöoikeudet.", true);
                return;
            }
        }
        if (!Linked) Status("Ei yhdistetty");
        else Status(paused ? "Automaattinen synkronointi keskeytetty" : "Odotetaan synkronointia");
    }

    public void StartSync()
    {
        ReloadSync();
        var dispatcher = window.DispatcherQueue;
        Database.JournalChanged += () => dispatcher.TryEnqueue(async () =>
        {
            if (journal == null || paused || lifetimeToken.IsCancellationRequested || Conflict != null) return;
            Status("Muutoksia odottaa synkronointia");
            // SyncNow checks for shutdown; a canceled delay would throw in this event callback.
            await Task.Delay(500, CancellationToken.None);
            await SyncNow();
        });
        timer.Tick += async (_, _) => await SyncNow();
        window.Closed += (_, _) => timer.Stop();
        timer.Start();
        _ = SyncNow();
    }
    public async Task Connect(string code)
    {
        await HoldDataRoot(async () =>
        {
            var client = new JournalSync(Database, code);
            await client.Verify(lifetimeToken);
            JournalSync.Store(Database, code);
            journal = client;
        });
        await SyncNow(true);
    }
    public async Task SetAutomaticSync(bool enabled)
    {
        try
        {
            await SetSyncPaused(!enabled);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            Status("Synkronointiasetusta ei voitu tallentaa. Tarkista kansion käyttöoikeudet ja levytila.", true);
            return;
        }
        if (paused) Status("Automaattinen synkronointi keskeytetty");
        else await SyncNow(true);
    }
    // The title bar shows only problems that need the user. Settings always shows the status.
    private void Status(string value, bool needsUser = false)
    {
        SyncStatus = value;
        window.ShowSyncNotice(needsUser ? value : "");
        SyncUpdated?.Invoke();
    }
    public Task<string> PairPhone() => journal!.Pair(lifetimeToken);
    public Task RevokePhone() => journal!.Revoke(lifetimeToken);

    public async Task ResolveSync(bool useLocal)
    {
        if (Conflict == null) return;
        choices[Conflict.Key] = useLocal;
        Conflict = null;
        await SyncNow(true);
    }

    private bool CanSync(bool manual) => !syncing && !lifetimeToken.IsCancellationRequested && !DialogOpen &&
        (manual || !paused && Conflict == null);

    public async Task SyncNow(bool manual = false)
    {
        if (journal is not { } client || !CanSync(manual)) return;
        syncing = true;
        try
        {
            if (manual || SyncStatus == "Ei yhdistetty") Status("Synkronoidaan…");
            await SyncWithChoices(client, manual);
        }
        catch (OperationCanceledException) when (lifetimeToken.IsCancellationRequested)
        {
            // The application is closing; the next start continues the synchronization.
        }
        catch (SyncRetryException) { Status("Uusia muutoksia, yritetään uudelleen…"); }
        catch (HttpRequestException e) when (e.StatusCode == null) { Status("Odotetaan verkkoyhteyttä"); }
        catch (HttpRequestException e) when (e.StatusCode is System.Net.HttpStatusCode.Forbidden or System.Net.HttpStatusCode.Unauthorized)
        {
            Status("Synkronoinnin käyttöoikeutta ei voitu vahvistaa.", true);
        }
        catch (HttpRequestException) { Status("Synkronointipalvelu ei vastannut odotetusti. Yritä myöhemmin.", true); }
        catch (OperationCanceledException) { Status("Synkronointi keskeytyi. Tarkista verkkoyhteys."); }
        catch (UnauthorizedAccessException) { Status("Tarkista Loikan tiedostojen käyttöoikeudet.", true); }
        catch (Exception) { Status("Synkronointi epäonnistui. Yritä uudelleen asetuksissa.", true); }
        finally { syncing = false; }
    }

    private async Task SyncWithChoices(JournalSync client, bool manual)
    {
        SyncResult result;
        Dictionary<string, bool> sent;
        do
        {
            sent = new(choices);
            result = await HoldDataRoot(() => client == journal && (manual || !paused)
                ? Task.Run(() => client.Run(sent, lifetimeToken), lifetimeToken)
                : Task.FromResult(new SyncResult(false)));
            if (client != journal || (!manual && paused)) return;
        }
        // The user answered this conflict while the synchronization was running.
        while (result.Conflict is { } found && !sent.ContainsKey(found.Key) && choices.ContainsKey(found.Key));
        Conflict = result.Conflict;
        if (Conflict != null) Status("Valitse säilytettävä tieto asetuksissa", true);
        else
        {
            choices.Clear();
            Status(paused ? "Automaattinen synkronointi keskeytetty" : $"Ajan tasalla klo {DateTime.Now:HH.mm}");
            if (result.Changed) await window.RefreshJournal();
        }
    }
}
