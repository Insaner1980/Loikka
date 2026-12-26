using System.Globalization;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Rows = System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, string>>;
using Fields = System.Collections.Generic.Dictionary<string, string>;

namespace Loikka.Infrastructure.Database;

internal sealed record SyncIndex(long Revision, Fields Ids, Rows Baseline);
// UnknownPhotos lists the athletes whose photo file is not on this device. JSON import carries only its path.
internal sealed record JournalView(SyncIndex Index, Rows Rows, Fields Media, HashSet<string> UnknownPhotos);
public sealed record SyncConflict(string Key, string Local, string Remote);
public sealed record SyncResult(bool Changed, SyncConflict? Conflict = null);

public sealed partial class LocalDatabase
{
    internal const string PhotoPathKey = "photoPath";
    internal const string Participants = "participants";
    internal static readonly Dictionary<string, string[]> SyncFields = new()
    {
        ["athletes"] = "firstName lastName birthYear gender clubName photoPath createdAt".Split(' '),
        ["competitions"] = "name date endDate location address level customLevelName notes reminderEnabled reminderDaysBefore createdAt".Split(' '),
        ["results"] = "athleteId disciplineId date value type competitionName competitionLevel customLevelName location placement notes isNationalRecord wind status equipmentWeight hurdleHeight hurdleSpacing subResults combinedEventId createdAt".Split(' '),
        [Participants] = "competitionId athleteId disciplinesPlanned".Split(' '),
        ["goals"] = "athleteId disciplineId targetValue targetDate status achievedAt createdAt".Split(' '),
        ["medals"] = "athleteId resultId type competitionName competitionId location disciplineId disciplineName date createdAt".Split(' '),
        ["photos"] = "entityType entityId filePath originalName width height sizeBytes eventName createdAt".Split(' '),
    };
    private static string Table(string name) => name == Participants ? "competition_participants" : name;
    private static string Column(string name) => JsonNamingPolicy.SnakeCaseLower.ConvertName(name);
    internal static string? Parent(string field, Fields row) => field switch
    {
        "athleteId" => "athletes",
        "resultId" or "combinedEventId" => "results",
        "competitionId" => "competitions",
        "entityId" => row["entityType"],
        _ => null
    };

    internal Task<JournalView> ReadJournal(JournalSync sync, Rows? initialRemote = null) => TransactionAsync(async (c, tx) =>
    {
        await ExecuteAsync(c, tx, "CREATE TABLE IF NOT EXISTS loikka_sync (id INTEGER PRIMARY KEY, payload TEXT NOT NULL)");
        using var cmd = Command(c, tx, "SELECT payload FROM loikka_sync WHERE id=1");
        var json = await cmd.ExecuteScalarAsync() as string;
        var index = json != null
            ? JsonSerializer.Deserialize<SyncIndex>(json)! : new SyncIndex(0, new(), new());
        var previousCount = index.Ids.Count;
        // An older client may have saved provisional table:id keys before its first successful sync.
        if (index.Revision == 0)
            foreach (var id in index.Ids.Keys.Where(id => index.Ids[id] == id).ToArray()) index.Ids.Remove(id);
        var view = ReadView(c, tx, index, sync);
        if (index.Revision == 0 && initialRemote != null && MatchInitialRows(view, initialRemote))
            view = ReadView(c, tx, index, sync);
        if (index.Revision == 0 || previousCount != index.Ids.Count) await SaveIndex(c, tx, index);
        return view;
    }, notify: false);

    // Match copies by content, including the identities of their parents, never by a device-local row number.
    private static bool MatchInitialRows(JournalView view, Rows remote)
    {
        var local = JournalSync.WithKnownPhotos(view, remote);
        var available = remote.Where(p => !local.ContainsKey(p.Key))
            .ToLookup(p => RowSignature(p.Key, p.Value), p => p.Key);
        var pending = local.Keys.Where(k => !remote.ContainsKey(k)).ToHashSet();
        Fields matches = new();
        // A combined result may have a higher local ID than its children.
        while (pending.Count > 0)
        {
            var ready = pending.Where(k => !local[k].Any(p => Parent(p.Key, local[k]) != null && pending.Contains(p.Value))).ToList();
            if (ready.Count == 0) throw new InvalidDataException("Tietojen viittaukset muodostavat kehän.");
            pending.ExceptWith(ready);
            foreach (var group in ready.GroupBy(key => RowSignature(key, local[key], matches)))
            {
                // Ambiguous copies can own different children. Do not pair them by enumeration order.
                var copies = available[group.Key];
                if (group.Count() == 1 && copies.Count() == 1) matches.Add(group.Single(), copies.Single());
            }
        }
        foreach (var (id, key) in view.Index.Ids)
            if (matches.TryGetValue(key, out var match)) view.Index.Ids[id] = match;
        return matches.Count != 0;
    }

    private static string RowSignature(string key, Fields row, Fields? parents = null)
    {
        var fields = row.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p =>
            parents != null && Parent(p.Key, row) != null && parents.TryGetValue(p.Value, out var shared)
                ? KeyValuePair.Create(p.Key, shared) : p);
        return key.Split(':')[0] + ":" + JsonSerializer.Serialize(fields);
    }

    private static Task<int> SaveIndex(SqliteConnection c, SqliteTransaction tx, SyncIndex index) =>
        ExecuteAsync(c, tx, "INSERT OR REPLACE INTO loikka_sync VALUES(1,$data)", ("$data", JsonSerializer.Serialize(index)));

    private static JournalView ReadView(SqliteConnection c, SqliteTransaction tx, SyncIndex index, JournalSync sync)
    {
        Rows rows = new();
        Fields media = new();
        HashSet<string> unknownPhotos = new();
        foreach (var (table, fields) in SyncFields)
        {
            using var cmd = Command(c, tx, $"SELECT id,{string.Join(',', fields.Select(Column))} FROM {Table(table)} ORDER BY id");
            using var r = cmd.ExecuteReader();
            while (r.Read())
            {
                var id = table + ":" + r.GetInt64(0);
                if (!index.Ids.TryGetValue(id, out var key))
                    index.Ids[id] = key = (index.Revision == 0 ? id + "-" : table + ":") + Guid.NewGuid().ToString("N");
                var row = ReadFields(r, fields);
                if (row.GetValueOrDefault(PhotoPathKey) is { } photo && !sync.HasFile(photo))
                {
                    row.Remove(PhotoPathKey);
                    unknownPhotos.Add(key);
                }
                DescribeMedia(row, media, sync);
                rows.Add(key, row);
            }
        }
        foreach (var row in rows.Values) UseSharedParentIds(row, index);
        return new(index, rows, media, unknownPhotos);
    }

    private static Fields ReadFields(SqliteDataReader r, string[] fields)
    {
        Fields row = new();
        for (int i = 0; i < fields.Length; i++)
        {
            if (r.IsDBNull(i + 1)) continue;
            var field = fields[i];
            var value = Convert.ToString(r.GetValue(i + 1), CultureInfo.InvariantCulture)!;
            if (value.Length == 0 && field is "filePath" or PhotoPathKey) continue;
            row[field] = value;
        }
        return row;
    }

    private static void DescribeMedia(Fields row, Fields media, JournalSync sync)
    {
        foreach (var field in new[] { PhotoPathKey, "filePath" })
        {
            if (row.GetValueOrDefault(field) is not { } path) continue;
            var name = sync.Describe(path);
            media[name] = path;
            row[field] = name;
        }
    }

    private static void UseSharedParentIds(Fields row, SyncIndex index)
    {
        foreach (var field in row.Keys.ToArray())
            if (Parent(field, row) is string parent)
                row[field] = index.Ids[parent + ":" + row[field]];
    }

    internal Task<bool> CommitJournal(JournalSync sync, JournalView before, Rows merged, long revision) =>
        TransactionAsync(async (c, tx) =>
        {
            var current = JsonSerializer.Deserialize<SyncIndex>((string)(await ScalarAsync(c, tx, "SELECT payload FROM loikka_sync WHERE id=1"))!)!;
            if (current.Revision != before.Index.Revision) throw new SyncRetryException();
            var view = ReadView(c, tx, current, sync);
            var target = IncludeLaterEdits(before.Rows, view.Rows, merged);
            var media = new Fields(before.Media);
            foreach (var (file, path) in view.Media) media[file] = path;
            var removed = view.Rows.Keys.Where(k => !target.ContainsKey(k)).ToList();
            var changed = !JournalSync.Same(view.Rows, target);
            var ids = current.Ids.ToDictionary(p => p.Value, p => long.Parse(p.Key.Split(':')[1], CultureInfo.InvariantCulture));
            await ExecuteAsync(c, tx, "PRAGMA defer_foreign_keys=ON");
            foreach (var table in SyncFields.Keys) await AssignIds(c, tx, table, target, ids, current);
            // An athlete is unique in a competition, so a replaced participant must go before its successor is written.
            await DeleteRows(c, tx, Participants, removed, ids, current);
            foreach (var (table, fields) in SyncFields)
                foreach (var (key, row) in target.Where(p => p.Key.StartsWith(table + ":", StringComparison.Ordinal)
                    && !JournalSync.SameRow(view.Rows.GetValueOrDefault(p.Key), p.Value)))
                    await WriteRow(c, tx, table, ids[key], fields, row,
                        fields.Select(field => StoredValue(field, row, ids, media)).ToList());
            foreach (var table in SyncFields.Keys.Reverse().Where(t => t != Participants))
                await DeleteRows(c, tx, table, removed, ids, current);
            if (changed)
            {
                await RecalculateRecordsAsync(c, tx, await ReadAsync(c, tx, "SELECT * FROM results", ReadResult),
                    await ReadAsync(c, tx, "SELECT * FROM athletes", ReadAthlete), await ReadAsync(c, tx, "SELECT * FROM disciplines", ReadDiscipline));
                if (!JournalSync.Same(ReadView(c, tx, current, sync).Rows, target)) throw new InvalidDataException("Tietojen tarkistus epäonnistui.");
            }
            await SaveIndex(c, tx, new(revision, current.Ids, merged));
            return changed;
        }, notify: false);

    // Edits made while the merged journal was being transferred stay local changes for the next run.
    private static Rows IncludeLaterEdits(Rows before, Rows current, Rows merged)
    {
        if (JournalSync.Same(before, current)) return merged;
        var (rows, conflict) = JournalSync.Merge(before, current, merged, new Dictionary<string, bool>());
        return conflict == null ? rows : throw new SyncRetryException();
    }

    private static async Task AssignIds(SqliteConnection c, SqliteTransaction tx, string table, Rows merged,
        Dictionary<string, long> ids, SyncIndex current)
    {
        var next = Convert.ToInt64(await ScalarAsync(c, tx, "SELECT COALESCE(MAX(seq),0) FROM sqlite_sequence WHERE name=$name", ("$name", Table(table))), CultureInfo.InvariantCulture);
        var fresh = next == 0;
        foreach (var key in merged.Keys.Where(k => k.StartsWith(table + ":", StringComparison.Ordinal) && !ids.ContainsKey(k)).Order(StringComparer.Ordinal))
        {
            // Preserve gaps on an empty device so a later JSON import can still address the original IDs.
            var hint = key[(table.Length + 1)..].Split('-')[0];
            if (!fresh || !long.TryParse(hint, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
                || id <= 0 || id == long.MaxValue || current.Ids.ContainsKey(table + ":" + id))
                id = checked(next + 1);
            next = Math.Max(next, id);
            ids[key] = id;
            current.Ids.Add(table + ":" + id, key);
        }
    }

    private static async Task DeleteRows(SqliteConnection c, SqliteTransaction tx, string table, IEnumerable<string> removed,
        Dictionary<string, long> ids, SyncIndex current)
    {
        foreach (var id in removed.Where(k => k.StartsWith(table + ":", StringComparison.Ordinal)).Select(k => ids[k]))
        {
            await ExecuteAsync(c, tx, $"DELETE FROM {Table(table)} WHERE id=$id", ("$id", id));
            current.Ids.Remove(table + ":" + id);
        }
    }

    private static async Task WriteRow(SqliteConnection c, SqliteTransaction tx, string table, long id, string[] fields,
        Fields row, List<object?> values)
    {
        var columns = fields.Select(Column).ToList();
        if (table == "photos") { columns.Add("thumbnail_path"); values.Add(null); }
        await UpsertAsync(c, tx, Table(table), id, columns.ToArray(), values.ToArray(), replaceCreatedAt: true);
        if (row.TryGetValue("disciplineId", out var discipline)) await EnsureDisciplineAsync(c, tx, long.Parse(discipline, CultureInfo.InvariantCulture));
    }

    private static object? StoredValue(string field, Fields row, Dictionary<string, long> ids, Fields media)
    {
        if (row.GetValueOrDefault(field) is not { } value) return null;
        if (Parent(field, row) is not null) return ids[value];
        return field is PhotoPathKey or "filePath" ? media[value] : value;
    }
}
