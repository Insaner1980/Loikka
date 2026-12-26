using Loikka.Core.Models;
using Loikka.Core.Rules;
using Microsoft.Data.Sqlite;

namespace Loikka.Infrastructure.Database;

public sealed partial class LocalDatabase
{
    public string RootPath { get; }
    public string DatabasePath => Path.Combine(RootPath, "loikka.db");

    private const string CompetitionsTable = "competitions";
    private static readonly string[] AddedCategories = ["'crossCountry'", "'relays'", "'other'"];
    private static readonly string[] Tables = ["athletes", "disciplines", "results", CompetitionsTable, "competition_participants", "goals", "medals", "photos", "notes", "sync_status"];
    public LocalDatabase(string rootPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rootPath);
        if (!Path.IsPathFullyQualified(rootPath))
        {
            throw new ArgumentException("An absolute, explicit data root is required.", nameof(rootPath));
        }

        RootPath = Path.GetFullPath(rootPath);
    }

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(RootPath);
        if (File.Exists(DatabasePath))
        {
            await using var c = await OpenAsync();
            await VerifySchemaAsync(c);
            return;
        }

        await TransactionAsync((c, tx) => ExecuteAsync(c, tx, DatabaseSchema.Sql), notify: false);
    }

    internal async Task<SqliteConnection> OpenAsync()
    {
        var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = DatabasePath, ForeignKeys = true, Pooling = false }.ToString());
        await c.OpenAsync();
        return c;
    }

    public static async Task VerifySchemaAsync(SqliteConnection c)
    {
        var legacyVersion = Convert.ToInt32(await ScalarAsync(c, null, "SELECT MAX(version) FROM _migrations"));
        if (legacyVersion != 20)
        {
            if (legacyVersion is < 17 or > 19 || Convert.ToInt32(await ScalarAsync(c, null, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name='_native_migrations'")) != 1)
            {
                throw new InvalidDataException("A verified schema 20 database or normalized legacy version 17–19 is required.");
            }

            if (Convert.ToInt32(await ScalarAsync(c, null, "SELECT COUNT(*) FROM _native_migrations WHERE id=1 AND schema_version=20 AND legacy_version=$legacy", ("$legacy", legacyVersion))) != 1)
            {
                throw new InvalidDataException("Native schema normalization marker does not match the preserved legacy history.");
            }
        }

        await using var baseline = new SqliteConnection("Data Source=:memory:");
        await baseline.OpenAsync();
        await ExecuteAsync(baseline, null, DatabaseSchema.Sql);
        foreach (var table in Tables)
        {
            await VerifyTableAsync(c, baseline, table);
        }

        if ((string?)await ScalarAsync(c, null, "PRAGMA integrity_check") != "ok")
        {
            throw new InvalidDataException("SQLite integrity_check failed.");
        }

        if (await ScalarAsync(c, null, "SELECT name FROM sqlite_master WHERE type='table' AND name IN ('results_new','competitions_new','disciplines_new','photos_old')") is string name)
        {
            throw new InvalidDataException($"Partial legacy migration table {name} requires manual recovery; source is unchanged.");
        }

        var failures = await ReadAsync(c, null, "PRAGMA foreign_key_check", r => $"{r.GetString(0)} row {r.GetValue(1)}");
        if (failures.Count > 0)
        {
            throw new InvalidDataException($"Database has a foreign-key failure in {failures[0]}.");
        }
    }

    private static async Task<Dictionary<string, string>> ColumnSignaturesAsync(SqliteConnection c, string table) =>
        (await ReadAsync(c, null, "SELECT * FROM pragma_table_info($table)",
            r => (Name: r.GetString(1), Signature: $"{r.GetString(2).ToUpperInvariant()}|{r.GetInt32(3)}|{r.GetInt32(5)}"), ("$table", table)))
        .ToDictionary(column => column.Name, column => column.Signature);

    private static async Task<List<string>> ForeignKeySignaturesAsync(SqliteConnection c, string table)
    {
        var values = await ReadAsync(c, null, "SELECT * FROM pragma_foreign_key_list($table)",
            r => string.Join('|', Enumerable.Range(2, 6).Select(r.GetString)), ("$table", table));
        values.Sort(StringComparer.Ordinal);
        return values;
    }

    private async Task<List<T>> QueryAsync<T>(string sql, Func<SqliteDataReader, T> read, params (string, object?)[] args)
    {
        await using var c = await OpenAsync();
        return await ReadAsync(c, null, sql, read, args);
    }

    private static async Task<List<T>> ReadAsync<T>(SqliteConnection c, SqliteTransaction? tx, string sql, Func<SqliteDataReader, T> read, params (string, object?)[] args)
    {
        await using var cmd = Command(c, tx, sql, args);
        await using var reader = await cmd.ExecuteReaderAsync();
        var list = new List<T>();
        while (await reader.ReadAsync())
        {
            list.Add(read(reader));
        }

        return list;
    }

    private static SqliteCommand Command(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object?)[] args)
    {
        var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        // Private callers use code-defined SQL/identifiers; record values are bound below.
        // nosemgrep: csharp.lang.security.sqli.csharp-sqli.csharp-sqli
        cmd.CommandText = sql;
        foreach (var (key, value) in args)
        {
            cmd.Parameters.AddWithValue(key, value ?? DBNull.Value);
        }

        return cmd;
    }

    private static async Task<int> ExecuteAsync(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object?)[] args)
    {
        await using var cmd = Command(c, tx, sql, args);
        return await cmd.ExecuteNonQueryAsync();
    }

    private static async Task<object?> ScalarAsync(SqliteConnection c, SqliteTransaction? tx, string sql, params (string, object?)[] args)
    {
        await using var cmd = Command(c, tx, sql, args);
        return await cmd.ExecuteScalarAsync();
    }

    private const string ResultByIdSql = "SELECT * FROM results WHERE id=$id";
    private long generation;
    internal long Generation => Interlocked.Read(ref generation);
    public event Action? JournalChanged;

    private async Task<T> TransactionAsync<T>(Func<SqliteConnection, SqliteTransaction, Task<T>> action, bool notify = true)
    {
        await using var c = await OpenAsync();
#pragma warning disable S6966 // Microsoft.Data.Sqlite async transaction APIs execute synchronously (learn.microsoft.com/dotnet/standard/data/sqlite/async).
        using var tx = c.BeginTransaction();
#pragma warning restore S6966
        var value = await action(c, tx);
#pragma warning disable S6966 // Microsoft.Data.Sqlite async transaction APIs execute synchronously (learn.microsoft.com/dotnet/standard/data/sqlite/async).
        tx.Commit();
#pragma warning restore S6966
        if (notify)
        {
            Interlocked.Increment(ref generation);
            JournalChanged?.Invoke();
        }
        return value;
    }

    private static async Task<long> UpsertAsync(SqliteConnection c, SqliteTransaction tx, string table, long id, string[] columns, object?[] values, bool replaceCreatedAt = false)
    {
        var names = new List<string>(columns);
        var args = values.Select((v, i) => ($"$p{i}", v)).ToList();
        if (id > 0)
        {
            names.Insert(0, "id");
            args.Insert(0, ("$id", id));
        }

        var conflict = id > 0 ? " ON CONFLICT(id) DO UPDATE SET " + string.Join(",", columns.Where(x => replaceCreatedAt || x != CreatedAtKey).Select(x => $"{x}=excluded.{x}")) : "";
        return Convert.ToInt64(await ScalarAsync(c, tx, $"INSERT INTO {table} ({string.Join(',', names)}) VALUES ({string.Join(',', args.Select(x => x.Item1))}){conflict} RETURNING id", args.ToArray()));
    }

    private Task<bool> DeleteRowsAsync(string table, IEnumerable<long> ids) => TransactionAsync(async (c, tx) =>
    {
        foreach (var id in ids)
        {
            if (table == CompetitionsTable)
                await ExecuteAsync(c, tx, "DELETE FROM photos WHERE entity_type='competitions' AND entity_id=$id", ("$id", id));
            await ExecuteAsync(c, tx, $"DELETE FROM {table} WHERE id=$id", ("$id", id));
        }
        return true;
    });

    public Task<Result> SaveResultAsync(Result value) => TransactionAsync(async (c, tx) =>
    {
        var affected = await ReadAsync(c, tx, ResultByIdSql, ReadResult, ("$id", value.Id));
        if (affected.SingleOrDefault() is { } original)
        {
            await EnsureDisciplineAsync(c, tx, value.DisciplineId);
            var combined = await ScalarAsync(c, tx, "SELECT EXISTS(SELECT 1 FROM disciplines WHERE id IN ($discipline,$requestedDiscipline) AND category='combined') OR EXISTS(SELECT 1 FROM results WHERE combined_event_id=$id)", ("$discipline", original.DisciplineId), ("$requestedDiscipline", value.DisciplineId), ("$id", original.Id));
            if (original.CombinedEventId.HasValue || !string.IsNullOrWhiteSpace(original.SubResults) || Convert.ToInt64(combined) != 0)
            {
                throw new InvalidDataException("Moniottelun päätulosta tai osatulosta ei voi muokata erikseen.");
            }
        }

        ValidateResult(value);
        await ValidateParentAsync(c, tx, value);
        await WriteResultAsync(c, tx, value);
        affected.Add(value);
        await UpdateResultMedalAsync(c, tx, value);
        await RecalculateAsync(c, tx, affected);
        return (await ReadAsync(c, tx, ResultByIdSql, ReadResult, ("$id", value.Id))).Single();
    });
    public Task<Result> SaveCombinedResultAsync(Result parent, IReadOnlyList<Result> children) => TransactionAsync(async (c, tx) =>
    {
        if (parent.CombinedEventId is not null)
        {
            throw new InvalidDataException("A combined parent cannot itself be a child.");
        }

        var affected = await ReadAsync(c, tx, ResultByIdSql, ReadResult, ("$id", parent.Id));
        ValidateResult(parent);
        await WriteResultAsync(c, tx, parent);
        affected.Add(parent);
        var existing = await ReadAsync(c, tx, "SELECT * FROM results WHERE combined_event_id=$id", ReadResult, ("$id", parent.Id));
        affected.AddRange(existing);
        foreach (var old in existing.Where(x => children.All(y => y.Id != x.Id)))
        {
            await DeleteResultRowsAsync(c, tx, old.Id);
        }

        foreach (var child in children)
        {
            if (child.Id == parent.Id || (child.Id > 0 && existing.All(x => x.Id != child.Id)))
            {
                throw new InvalidDataException("Combined child ID does not belong to the parent.");
            }

            if (child.AthleteId != parent.AthleteId)
            {
                throw new InvalidDataException("Combined children must belong to the parent athlete.");
            }

            child.CombinedEventId = parent.Id;
            ValidateResult(child);
            await WriteResultAsync(c, tx, child);
            affected.Add(child);
            await UpdateResultMedalAsync(c, tx, child);
        }

        await UpdateResultMedalAsync(c, tx, parent);
        await RecalculateAsync(c, tx, affected);
        return parent;
    });
    public Task<Competition> SaveCompetitionAsync(Competition value, IReadOnlyList<CompetitionParticipant>? participants = null) => TransactionAsync(async (c, tx) =>
    {
        await WriteCompetitionAsync(c, tx, value);
        if (participants is not null)
        {
            // A kept participant keeps its row, because synchronization identifies it by that row.
            var stored = (await ReadAsync(c, tx, "SELECT * FROM competition_participants WHERE competition_id=$id", ReadCompetitionParticipant, ("$id", value.Id)))
                .ToDictionary(p => p.AthleteId, p => p.Id);
            foreach (var id in stored.Where(p => participants.All(x => x.AthleteId != p.Key)).Select(p => p.Value))
            {
                await ExecuteAsync(c, tx, "DELETE FROM competition_participants WHERE id=$id", ("$id", id));
            }

            foreach (var participant in participants)
            {
                participant.CompetitionId = value.Id;
                participant.Id = stored.GetValueOrDefault(participant.AthleteId);
                await WriteCompetitionParticipantAsync(c, tx, participant);
            }
        }

        return value;
    });
    public Task<Photo> SavePhotoAsync(Photo value) => TransactionAsync(async (c, tx) =>
    {
        await CheckPhotoOwnerAsync(c, tx, value.EntityType, value.EntityId);
        return await WritePhotoAsync(c, tx, value);
    });

    public Task ReassignPhotosAsync(IEnumerable<long> ids, string entityType, long entityId) => TransactionAsync(async (c, tx) =>
    {
        await CheckPhotoOwnerAsync(c, tx, entityType, entityId);
        foreach (var id in ids)
        {
            var updated = await ExecuteAsync(c, tx, "UPDATE photos SET entity_type=$type, entity_id=$owner WHERE id=$id",
                ("$type", entityType), ("$owner", entityId), ("$id", id));
            if (updated != 1) throw new InvalidDataException("Valittua kuvaa ei enää löydy.");
        }
        return true;
    });

    private static async Task CheckPhotoOwnerAsync(SqliteConnection c, SqliteTransaction tx, string entityType, long entityId)
    {
        var table = entityType switch
        {
            "athletes" => "athletes",
            "results" => "results",
            CompetitionsTable => CompetitionsTable,
            _ => throw new InvalidDataException("Unknown photo owner type.")
        };
        var exists = await ScalarAsync(c, tx, $"SELECT COUNT(*) FROM {table} WHERE id=$id", ("$id", entityId));
        if (Convert.ToInt64(exists) != 1)
        {
            throw new InvalidDataException("The photo owner does not exist.");
        }
    }

    public Task DeleteResultAsync(long id) => DeleteResultsAsync([id]);
    public Task DeleteResultsAsync(IReadOnlyCollection<long> ids) => TransactionAsync(async (c, tx) =>
    {
        var selectedIds = ids.ToHashSet();
        var selected = new List<Result>();
        foreach (long id in selectedIds)
        {
            selected.AddRange(await ReadAsync(c, tx, ResultByIdSql, ReadResult, ("$id", id)));
        }

        var affected = new List<Result>();
        var roots = selected.Where(r => !r.CombinedEventId.HasValue).Select(r => r.Id).ToList();
        foreach (long parentId in roots)
        {
            affected.AddRange(await ReadAsync(c, tx, "WITH RECURSIVE owned(id) AS (SELECT id FROM results WHERE id=$id UNION SELECT r.id FROM results r JOIN owned o ON r.combined_event_id=o.id) SELECT * FROM results WHERE id IN (SELECT id FROM owned)", ReadResult, ("$id", parentId)));
        }

        if (selected.Select(r => r.Id).Except(affected.Select(r => r.Id)).Any())
        {
            throw new InvalidDataException("Moniottelun osatulosta ei voi poistaa erikseen. Valitse poistettavaksi myös moniottelun päätulos.");
        }

        foreach (long parentId in roots) await DeleteResultRowsAsync(c, tx, parentId);
        await RecalculateAsync(c, tx, affected);
        return true;
    });
    private static async Task DeleteResultRowsAsync(SqliteConnection c, SqliteTransaction tx, long id)
    {
        await ExecuteAsync(c, tx, "WITH RECURSIVE owned(id) AS (SELECT id FROM results WHERE id=$id UNION ALL SELECT r.id FROM results r JOIN owned o ON r.combined_event_id=o.id) DELETE FROM photos WHERE entity_type='results' AND entity_id IN (SELECT id FROM owned)", ("$id", id));
        await ExecuteAsync(c, tx, "DELETE FROM results WHERE id=$id", ("$id", id));
        // Linked medals become standalone historical medals through ON DELETE SET NULL.
    }

    public Task DeleteAthleteAsync(long id) => TransactionAsync(async (c, tx) =>
    {
        await ExecuteAsync(c, tx, "DELETE FROM photos WHERE (entity_type='athletes' AND entity_id=$id) OR (entity_type='results' AND entity_id IN (SELECT id FROM results WHERE athlete_id=$id))", ("$id", id));
        await ExecuteAsync(c, tx, "DELETE FROM athletes WHERE id=$id", ("$id", id));
        return true;
    });
    public Task DeleteCompetitionsAsync(IEnumerable<long> ids) => DeleteRowsAsync(CompetitionsTable, ids);
    public Task DeletePhotosAsync(IEnumerable<long> ids) => DeleteRowsAsync("photos", ids);

    private static void ValidateResult(Result value)
    {
        if (!DateOnly.TryParseExact(value.Date, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out _) || !double.IsFinite(value.Value) || value.Value < 0 || value.Wind is double w && !double.IsFinite(w) || value.EquipmentWeight is double e && !double.IsFinite(e) || value.HurdleHeight is double h && !double.IsFinite(h) || value.HurdleSpacing is double s && !double.IsFinite(s))
        {
            throw new InvalidDataException("Result date/numeric fields are invalid.");
        }

        if (value.Id > 0 && value.CombinedEventId == value.Id)
        {
            throw new InvalidDataException("A result cannot be its own combined parent.");
        }
    }

    private static async Task ValidateParentAsync(SqliteConnection c, SqliteTransaction tx, Result r)
    {
        if (r.Id > 0)
        {
            var children = await ScalarAsync(c, tx, "SELECT COUNT(*) FROM results WHERE combined_event_id=$id AND athlete_id<>$athlete", ("$id", r.Id), ("$athlete", r.AthleteId));
            if (Convert.ToInt64(children) > 0)
            {
                throw new InvalidDataException("Changing the combined parent athlete would leave children owned by another athlete.");
            }
        }

        if (r.CombinedEventId is not long parent)
        {
            return;
        }

        var ancestors = await ReadAsync(c, tx, "WITH RECURSIVE ancestors(id,combined_event_id,athlete_id) AS (SELECT id,combined_event_id,athlete_id FROM results WHERE id=$parent UNION SELECT r.id,r.combined_event_id,r.athlete_id FROM results r JOIN ancestors a ON r.id=a.combined_event_id) SELECT id,athlete_id FROM ancestors", reader => (Id: reader.GetInt64(0), Athlete: reader.GetInt64(1)), ("$parent", parent));
        if (ancestors.Count == 0 || ancestors.Any(x => x.Id == r.Id || x.Athlete != r.AthleteId))
        {
            throw new InvalidDataException("Combined parent is missing, belongs to another athlete, or creates a cycle.");
        }
    }

    private static async Task UpdateResultMedalAsync(SqliteConnection c, SqliteTransaction tx, Result r)
    {
        if (RecordRules.MedalType(r) is not { } type)
        {
            // Corrections remove linked medals; actual result deletion preserves history through ON DELETE SET NULL.
            await ExecuteAsync(c, tx, "DELETE FROM medals WHERE result_id=$id", ("$id", r.Id));
            return;
        }

        var existing = await ReadAsync(c, tx, "SELECT * FROM medals WHERE result_id=$id", ReadMedal, ("$id", r.Id));
        if (existing.Count == 0)
        {
            existing.Add(new Medal());
        }

        foreach (var medal in existing)
        {
            medal.AthleteId = r.AthleteId;
            medal.ResultId = r.Id;
            medal.Type = type;
            medal.CompetitionName = r.CompetitionName ?? "";
            medal.Location = r.Location;
            medal.DisciplineId = r.DisciplineId;
            medal.Date = r.Date;
            await WriteMedalAsync(c, tx, medal);
        }
    }

    private static async Task RecalculateAsync(SqliteConnection c, SqliteTransaction tx, List<Result> affected)
    {
        if (affected.Count == 0)
        {
            return;
        }

        var athletes = await ReadAsync(c, tx, "SELECT * FROM athletes", ReadAthlete);
        var disciplines = await ReadAsync(c, tx, "SELECT * FROM disciplines", ReadDiscipline);
        var goalGroups = affected.Select(r => (r.AthleteId, r.DisciplineId)).ToHashSet();
        var related = new List<Result>();
        foreach (var (athleteId, disciplineId) in goalGroups)
        {
            related.AddRange(await ReadResultsAsync(c, tx, athleteId, disciplineId));
        }

        var byId = disciplines.ToDictionary(d => d.Id);
        var groups = affected.Select(r => (r.AthleteId, r.DisciplineId, RecordRules.Equipment(r, byId[r.DisciplineId]))).ToHashSet();
        var results = related.Where(r => groups.Contains((r.AthleteId, r.DisciplineId, RecordRules.Equipment(r, byId[r.DisciplineId]))));
        await RecalculateRecordsAsync(c, tx, results, athletes, disciplines);

        foreach (var goal in (await ReadAsync(c, tx, "SELECT * FROM goals WHERE status='active'", ReadGoal)).Where(g => goalGroups.Contains((g.AthleteId, g.DisciplineId))))
        {
            var d = byId[goal.DisciplineId];
            await UpdateGoalAchievementAsync(c, tx, goal, related, d);
        }
    }

    private static async Task UpdateGoalAchievementAsync(SqliteConnection c, SqliteTransaction tx, Goal goal, IEnumerable<Result> results, Discipline discipline)
    {
        var achieved = results.Where(r => r.AthleteId == goal.AthleteId && r.DisciplineId == goal.DisciplineId && RecordRules.IsValid(r) && (discipline.LowerIsBetter ? r.Value <= goal.TargetValue : r.Value >= goal.TargetValue)).OrderBy(r => r.Date).FirstOrDefault();
        if (achieved is not null)
        {
            await ExecuteAsync(c, tx, "UPDATE goals SET status='achieved',achieved_at=$date WHERE id=$id", ("$date", achieved.Date), ("$id", goal.Id));
        }
    }

    private static async Task RecalculateRecordsAsync(SqliteConnection c, SqliteTransaction tx, IEnumerable<Result> results, IEnumerable<Athlete> athletes, IEnumerable<Discipline> disciplines)
    {
        // Results come straight from this transaction, so unchanged flags need no write.
        var stored = results.ToList();
        foreach (var (old, r) in stored.Zip(RecordRules.Recalculate(stored, athletes, disciplines)))
        {
            if (old.IsPersonalBest == r.IsPersonalBest && old.IsSeasonBest == r.IsSeasonBest)
            {
                continue;
            }

            await ExecuteAsync(c, tx, "UPDATE results SET is_personal_best=$pb,is_season_best=$sb WHERE id=$id", ("$pb", r.IsPersonalBest), ("$sb", r.IsSeasonBest), ("$id", r.Id));
        }
    }

    private static async Task VerifyTableAsync(SqliteConnection c, SqliteConnection baseline, string table)
    {
        var sql = (string?)await ScalarAsync(c, null, "SELECT sql FROM sqlite_master WHERE type='table' AND name=$name", ("$name", table)) ?? throw new InvalidDataException($"Version 20 is incomplete: missing table {table}.");
        var columns = await ColumnSignaturesAsync(c, table);
        var expectedColumns = await ColumnSignaturesAsync(baseline, table);
        foreach (var (columnName, signature) in expectedColumns)
        {
            if (!columns.TryGetValue(columnName, out var actual) || actual != signature)
            {
                throw new InvalidDataException($"Version 20 has missing or incompatible column {table}.{columnName}.");
            }
        }

        var keys = await ForeignKeySignaturesAsync(c, table);
        var expectedKeys = await ForeignKeySignaturesAsync(baseline, table);
        if (!keys.SequenceEqual(expectedKeys))
        {
            throw new InvalidDataException($"Version 20 has missing or incompatible foreign keys on {table}.");
        }

        if (table == "disciplines" && AddedCategories.Any(s => !sql.Contains(s)))
        {
            throw new InvalidDataException("Version 20 disciplines CHECK constraint is incomplete.");
        }
    }
}
