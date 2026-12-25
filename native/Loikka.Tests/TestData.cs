using Loikka.Infrastructure.GoogleDrive;
using Microsoft.Data.Sqlite;
using System.Security.Cryptography;

namespace Loikka.Tests;

internal static class TestData
{
    internal static string NewRoot() => Path.Combine(Path.GetTempPath(), "Loikka-test-" + Guid.NewGuid().ToString("N"));

    // Restore tests also leave stage and retained folders beside the root.
    internal static void Delete(string root)
    {
        foreach (var path in Directory.GetDirectories(Path.GetDirectoryName(root)!, Path.GetFileName(root) + "*"))
        {
            Directory.Delete(path, true);
        }
    }

    internal static string Hash(string file) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(file)));

    internal static async Task SqlAsync(string databasePath, string sql, CancellationToken token)
    {
        await using var c = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await c.OpenAsync(token);
        await using var cmd = c.CreateCommand();
        // Only fixture SQL written in the tests reaches this helper, using an isolated synthetic database.
        // nosemgrep: csharp.lang.security.sqli.csharp-sqli.csharp-sqli
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync(token);
    }
}

internal sealed class MemoryTokens : ITokenStore
{
    public StoredTokens? Value = new("access", "refresh", DateTimeOffset.UtcNow.AddHours(1), "test@example.invalid");
    public Task<StoredTokens?> ReadAsync(CancellationToken token = default) => Task.FromResult(Value);
    public Task WriteAsync(StoredTokens value, CancellationToken token = default)
    {
        Value = value;
        return Task.CompletedTask;
    }

    public Task DeleteAsync(CancellationToken token = default)
    {
        Value = null;
        return Task.CompletedTask;
    }
}
