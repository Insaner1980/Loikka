using Loikka.Infrastructure.Preferences;
using Loikka_App.Pages;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Automation;
using System.Text.Json;

namespace Loikka_App.Services;

public sealed partial class AppSession
{
    private readonly MainWindow window;
    private readonly SemaphoreSlim modals = new(1, 1);
    private readonly NativePreferences preferences;

    public AppSession(MainWindow window, string root)
    {
        this.window = window;
        lifetimeToken = lifetime.Token;
        Database = new(root);
        preferences = new(Database.RootPath);
        Celebrations = new(this);
    }

    public MainWindow Window => window;

    public const string ThemeKey = "loikka-theme";

    public GoalCelebrations Celebrations { get; }

    public async Task ReloadPreferences()
    {
        var stored = await ReadPreferences();
        window.ApplyTheme(ThemeOf(stored));
        await Celebrations.Initialize(stored);
    }

    public async Task<Dictionary<string, JsonElement>> ReadPreferences()
    {
        var result = await Run(_ => preferences.ReadAsync(lifetimeToken));
        await NotifyPreferenceRecovery(result.RecoveryPath);
        return result.Values;
    }

    public static string? ThemeOf(Dictionary<string, JsonElement> preferences) =>
        preferences.TryGetValue(ThemeKey, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public async Task SetPreference<T>(string key, T value)
    {
        var recoveryPath = await Run(_ => preferences.SetAsync(key, value, lifetimeToken));
        await NotifyPreferenceRecovery(recoveryPath);
    }

    private Task NotifyPreferenceRecovery(string? recoveryPath) => recoveryPath is null ? Task.CompletedTask :
        Notify("Asetuksia palautettu", $"Virheelliset asetukset palautettiin oletusarvoihin. Alkuperäinen asetustiedosto säilytettiin palautuskopiona.\n\nPalautuskopio: {recoveryPath}");
    public bool DialogOpen { get; private set; }

    /// <summary>Shows one dialog at a time. The dialog is built once the earlier ones have closed.</summary>
    private async Task<ContentDialogResult> ShowModal(Func<ContentDialog> build)
    {
        await modals.WaitAsync(lifetimeToken);
        DialogOpen = true;
        try
        {
            return await build().ShowAsync();
        }
        finally
        {
            DialogOpen = false;
            modals.Release();
        }
    }

    private static void NameButtons(ContentDialog dialog, params (string Button, string Id)[] names) => dialog.Opened += (_, _) =>
    {
        foreach (var (name, id) in names)
        {
            if (FindButton(dialog, name) is { } button) AutomationProperties.SetAutomationId(button, id);
        }
    };

    public async Task<bool> Edit(string title, FrameworkElement content, Func<Task>? save, Func<Task<bool>>? delete = null)
    {
        var result = await ShowModal(() => EditDialog(title, content, save, delete is not null));
        // Deleting asks for confirmation, which needs this dialog closed.
        if (result == ContentDialogResult.Secondary && delete is not null) return await delete();
        return result == ContentDialogResult.Primary;
    }

    private ContentDialog EditDialog(string title, FrameworkElement content, Func<Task>? save, bool deletable)
    {
        var failure = new InfoBar { Severity = InfoBarSeverity.Error, IsClosable = false };
        var scroll = new ScrollViewer
        {
            Content = new StackPanel { Spacing = 12, Children = { failure, content } },
            Padding = new Thickness(0, 0, 10, 0),
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var dialog = Ui.Dialog(window.Content.XamlRoot, title, scroll, save is null ? "Sulje" : "Peruuta");
        dialog.SecondaryButtonText = deletable ? "Poista" : "";
        dialog.DefaultButton = save is null ? ContentDialogButton.Close : ContentDialogButton.Primary;
        NameButtons(dialog, ("PrimaryButton", "DialogSave"), ("CloseButton", "DialogCancel"), ("SecondaryButton", "DialogDelete"));
        if (save is null) return dialog;
        dialog.PrimaryButtonText = "Tallenna";
        dialog.PrimaryButtonClick += async (_, args) =>
        {
            var deferral = args.GetDeferral();
            try
            {
                dialog.IsPrimaryButtonEnabled = false;
                await save();
            }
            catch (Exception error)
            {
                args.Cancel = true;
                failure.Message = error.Message;
                failure.IsOpen = true;
                failure.StartBringIntoView();
            }
            finally
            {
                dialog.IsPrimaryButtonEnabled = true;
                deferral.Complete();
            }
        };
        return dialog;
    }

    public async Task<bool> Confirm(string title, string message) => await ShowModal(() =>
    {
        var dialog = Ui.Dialog(window.Content.XamlRoot, title, Ui.Text(message), "Peruuta");
        dialog.PrimaryButtonText = "Vahvista";
        dialog.DefaultButton = ContentDialogButton.Close;
        NameButtons(dialog, ("PrimaryButton", "ConfirmAccept"), ("CloseButton", "ConfirmCancel"));
        return dialog;
    }) == ContentDialogResult.Primary;

    public Task Notify(string title, string message) => ShowContent(title, Ui.Text(message));

    public Task ShowContent(string title, FrameworkElement content) =>
        ShowModal(() => Ui.Dialog(window.Content.XamlRoot, title, content, "Sulje"));

    private static Button? FindButton(DependencyObject parent, string name)
    {
        for (int i = 0; i < Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
            if (child is Button button && button.Name == name)
            {
                return button;
            }

            if (FindButton(child, name) is { } match)
            {
                return match;
            }
        }

        return null;
    }
}
