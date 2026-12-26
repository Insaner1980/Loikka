using Microsoft.Data.Sqlite;

namespace Loikka.Infrastructure.Database;

public sealed partial class LocalDatabase
{
    internal static async Task RemapMediaAsync(SqliteConnection c, bool suspendPhotoTriggers,
        Func<string, string, long, string, string?> resolve, CancellationToken token = default)
    {
#pragma warning disable S6966 // Microsoft.Data.Sqlite transactions run synchronously.
        using var tx = c.BeginTransaction();
#pragma warning restore S6966
        var triggers = new List<(string Name, string Sql)>();
        await using (var query = Command(c, tx, """
            SELECT name,sql FROM sqlite_master WHERE type='trigger'
            AND (tbl_name='athletes' OR ($photos AND tbl_name='photos'))
            """, ("$photos", suspendPhotoTriggers)))
        await using (var reader = await query.ExecuteReaderAsync(token))
        {
            while (await reader.ReadAsync(token)) triggers.Add((reader.GetString(0), reader.GetString(1)));
        }

        foreach (var trigger in triggers)
        {
            await using var drop = Command(c, tx, "DROP TRIGGER \"" + trigger.Name.Replace("\"", "\"\"") + "\"");
            await drop.ExecuteNonQueryAsync(token);
        }

        await RemapColumn("athletes", "photo_path");
        // Legacy imports run gallery updates with the original triggers active.
        if (suspendPhotoTriggers) await RemapPhotos();
        foreach (var trigger in triggers)
        {
            await using var restore = Command(c, tx, trigger.Sql);
            await restore.ExecuteNonQueryAsync(token);
        }
        if (!suspendPhotoTriggers) await RemapPhotos();
#pragma warning disable S6966 // Microsoft.Data.Sqlite transactions run synchronously.
        tx.Commit();
#pragma warning restore S6966

        async Task RemapPhotos()
        {
            await RemapColumn("photos", "file_path");
            await RemapColumn("photos", "thumbnail_path");
        }

        async Task RemapColumn(string table, string column)
        {
            var rows = new List<(long Id, string Path)>();
            await using (var query = Command(c, tx, $"SELECT id,{column} FROM {table} WHERE {column} IS NOT NULL"))
            await using (var reader = await query.ExecuteReaderAsync(token))
            {
                while (await reader.ReadAsync(token)) rows.Add((reader.GetInt64(0), reader.GetString(1)));
            }

            await using var update = Command(c, tx, $"UPDATE {table} SET {column}=$path WHERE id=$id");
            var value = update.Parameters.Add("$path", SqliteType.Text);
            var key = update.Parameters.Add("$id", SqliteType.Integer);
            foreach (var row in rows)
            {
                var resolved = resolve(table, column, row.Id, row.Path);
                if (resolved is null) continue;
                value.Value = resolved;
                key.Value = row.Id;
                await update.ExecuteNonQueryAsync(token);
            }
        }
    }
}
