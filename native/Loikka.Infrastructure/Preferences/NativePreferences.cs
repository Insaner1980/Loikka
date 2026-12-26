using System.Runtime.CompilerServices;
using System.Text.Json;

[assembly: InternalsVisibleTo("Loikka.Tests")]

namespace Loikka.Infrastructure.Preferences;

public sealed class NativePreferences
{
    private const string FileName = "native-preferences.json";
    private readonly string path;
    private readonly Action<string, string> preserveOriginal;

    public NativePreferences(string root) : this(root, (source, destination) => File.Copy(source, destination, false))
    {
    }

    internal NativePreferences(string root, Action<string, string> preserveOriginal)
    {
        path = Path.Combine(root, FileName);
        this.preserveOriginal = preserveOriginal;
    }

    /// <summary>Reads one text value without locking or repairing anything, for use before the data directory is opened.</summary>
    public static string? PeekText(string? root, string key)
    {
        if (string.IsNullOrWhiteSpace(root))
        {
            return null;
        }

        try
        {
            // The app passes its own data directory, and the file name is fixed.
            // nosemgrep: csharp.lang.security.filesystem.unsafe-path-combine.unsafe-path-combine
            using var document = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, FileName)));
            return document.RootElement.ValueKind == JsonValueKind.Object && document.RootElement.TryGetProperty(key, out var value) &&
                value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    public async Task<(Dictionary<string, JsonElement> Values, string? RecoveryPath)> ReadAsync(CancellationToken token = default)
    {
        var result = await ReadFileAsync(token);
        if (result.RecoveryPath is not null)
        {
            await WriteAsync(result.Values, token);
        }

        return result;
    }

    public async Task<string?> SetAsync<T>(string key, T value, CancellationToken token = default)
    {
        var result = await ReadFileAsync(token);
        result.Values[key] = JsonSerializer.SerializeToElement(value);
        await WriteAsync(result.Values, token);
        return result.RecoveryPath;
    }

    private async Task<(Dictionary<string, JsonElement> Values, string? RecoveryPath)> ReadFileAsync(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        string content;
        try
        {
            content = await File.ReadAllTextAsync(path, token);
        }
        catch (FileNotFoundException)
        {
            token.ThrowIfCancellationRequested();
            return ([], null);
        }

        Dictionary<string, JsonElement>? values;
        try
        {
            values = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(content);
        }
        catch (JsonException)
        {
            values = null;
        }

        bool recover = values is null;
        values ??= [];
        if (values.TryGetValue("loikka-celebrated-goals", out var goals) &&
            (goals.ValueKind != JsonValueKind.Array ||
             goals.EnumerateArray().Any(id => id.ValueKind != JsonValueKind.Number || !id.TryGetInt64(out _))))
        {
            // A missing key invokes the existing first-initialization behavior for achieved goals.
            values.Remove("loikka-celebrated-goals");
            recover = true;
        }

        token.ThrowIfCancellationRequested();
        if (!recover)
        {
            return (values, null);
        }

        var recoveryPath = path + ".recovery-" + Guid.NewGuid().ToString("N");
        try
        {
            preserveOriginal(path, recoveryPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new IOException("Virheellistä asetustiedostoa ei voitu säilyttää palautuskopiona. Alkuperäistä tiedostoa ei muutettu.", error);
        }

        return (values, recoveryPath);
    }

    private async Task WriteAsync(Dictionary<string, JsonElement> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var temporary = path + ".tmp";
        await File.WriteAllTextAsync(temporary, JsonSerializer.Serialize(values), token);
        token.ThrowIfCancellationRequested();
        File.Move(temporary, path, true);
    }
}
