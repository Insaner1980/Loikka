using System.IO.Compression;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Rows = System.Collections.Generic.Dictionary<string, System.Collections.Generic.Dictionary<string, string>>;
using Fields = System.Collections.Generic.Dictionary<string, string>;

namespace Loikka.Infrastructure.Database;

public sealed class SyncRetryException : IOException;

public sealed class JournalSync
{
    private const string Service = "https://loikka.finnvek.com";
    private static readonly string[] MediaFolders = ["photos", "profile_photos"];
    private readonly LocalDatabase db;
    private readonly HttpClient http;
    private readonly byte[] key;
    private readonly string owner;
    private static readonly HttpClient Client = new(new HttpClientHandler { AllowAutoRedirect = false })
    { Timeout = TimeSpan.FromSeconds(25) };
    private static readonly TimeSpan MatchTimeout = TimeSpan.FromSeconds(1);
    private const int Chunk = 524288;
    private readonly Dictionary<string, (long Stamp, long Size, string Ref)> cache = new();
    internal const string OwnerFile = "loikka-owner.dpapi";
    public const string PauseFile = "sync-paused";
    public static string OwnerPath(LocalDatabase db) => Path.Combine(db.RootPath, OwnerFile);
    private (long Generation, DateTime Write, long Revision)? clean;
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static string Recovery(LocalDatabase db) => Encoding.UTF8.GetString(ProtectedData.Unprotect(
        File.ReadAllBytes(OwnerPath(db)), null, DataProtectionScope.CurrentUser));
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public static void Store(LocalDatabase db, string code)
    {
        var path = OwnerPath(db);
        File.WriteAllBytes(path + ".tmp", ProtectedData.Protect(Encoding.UTF8.GetBytes(code), null, DataProtectionScope.CurrentUser));
        File.Move(path + ".tmp", path, true);
    }

    public JournalSync(LocalDatabase database, string code, HttpClient? transport = null)
    {
        if (!Regex.IsMatch(code, @"\A[A-Za-z0-9_-]{43}\z", RegexOptions.None, MatchTimeout)) throw new InvalidDataException("Tarkista palautuskoodi.");
        db = database;
        http = transport ?? Client;
        key = SHA256.HashData(Encoding.UTF8.GetBytes("loikka:key:" + code));
        owner = Code(SHA256.HashData(Encoding.UTF8.GetBytes("loikka:owner:" + code)));
    }

    private static string Code(byte[] data) => Convert.ToBase64String(data).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private static byte[] Seal(byte[] secret, byte[] content, string purpose)
    {
        var bytes = new byte[content.Length + 28];
        RandomNumberGenerator.Fill(bytes.AsSpan(0, 12));
        using var aes = new AesGcm(secret, 16);
        aes.Encrypt(bytes.AsSpan(0, 12), content, bytes.AsSpan(12, content.Length), bytes.AsSpan(12 + content.Length), Encoding.UTF8.GetBytes(purpose));
        return bytes;
    }
    private byte[] Open(byte[] data, string purpose)
    {
        var plain = new byte[data.Length - 28];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(data.AsSpan(0, 12), data.AsSpan(12, plain.Length), data.AsSpan(data.Length - 16), plain, Encoding.UTF8.GetBytes(purpose));
        return plain;
    }
    private async Task<(long Revision, byte[] Data)> Request(HttpMethod method, string path, CancellationToken cancel,
        byte[]? body = null, long? revision = null)
    {
        using var req = new HttpRequestMessage(method, Service + "/v1/" + path);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", owner);
        if (revision.HasValue) req.Headers.Add("x-revision", revision.Value.ToString());
        if (body != null) req.Content = new ByteArrayContent(body);
        using var res = await http.SendAsync(req, cancel);
        if (res.StatusCode == HttpStatusCode.Conflict) throw new SyncRetryException();
        res.EnsureSuccessStatusCode();
        return (res.Headers.TryGetValues("x-revision", out var values) ? long.Parse(values.Single()) : 0,
            await res.Content.ReadAsByteArrayAsync(cancel));
    }
    public async Task<string> Pair(CancellationToken cancel)
    {
        var ticket = RandomNumberGenerator.GetBytes(32);
        var code = Code(ticket);
        var verifier = Convert.ToHexStringLower(SHA256.HashData(Encoding.ASCII.GetBytes(code)));
        await Request(HttpMethod.Post, "phone", cancel, Encoding.ASCII.GetBytes(verifier + "." + Code(Seal(ticket, key, "pair"))));
        return Service + "/pair#" + code;
    }
    public Task Revoke(CancellationToken cancel) => Request(HttpMethod.Delete, "phone", cancel);
    public Task Verify(CancellationToken cancel) => Request(HttpMethod.Head, "journal", cancel);

    internal static bool SameRow(Fields? a, Fields? b) => a == b || a != null && b != null && a.Count == b.Count &&
        a.All(p => b.TryGetValue(p.Key, out var value) && p.Value == value);
    internal static bool Same(Rows a, Rows b) => a.Count == b.Count && a.All(p => SameRow(p.Value, b.GetValueOrDefault(p.Key)));

    private static string DescribeRow(Fields? row) => row == null ? "Poistettu" :
        string.Join(", ", row.Where(p => p.Key is not ("filePath" or LocalDatabase.PhotoPathKey or "createdAt" or "subResults")
            && !p.Key.EndsWith("Id", StringComparison.Ordinal)).Select(p => p.Value));

    internal static (Rows Rows, SyncConflict? Conflict) Merge(Rows original, Rows local, Rows remote,
        IReadOnlyDictionary<string, bool> choices)
    {
        Rows result = new();
        foreach (var id in local.Keys.Union(remote.Keys))
        {
            var (chosen, conflict) = Choose(id, original.GetValueOrDefault(id), local.GetValueOrDefault(id), remote.GetValueOrDefault(id), choices);
            if (conflict != null) return (result, conflict);
            if (chosen != null) result.Add(id, chosen);
        }
        if (JoinParticipants(result, original, remote, choices) is { } clash) return (result, clash);
        KeepParents(result, local, remote);
        return (result, null);
    }

    private static (Fields? Row, SyncConflict? Conflict) Choose(string id, Fields? prior, Fields? a, Fields? b,
        IReadOnlyDictionary<string, bool> choices)
    {
        if (SameRow(a, b) || SameRow(prior, b)) return (a, null);
        if (SameRow(prior, a)) return (b, null);
        var token = Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new { id, a, b })));
        if (!choices.TryGetValue(token, out var useLocal)) return (null, new(token, DescribeRow(a), DescribeRow(b)));
        return (useLocal ? a : b, null);
    }

    // Both devices can add the same athlete to a competition. The remote row is the one that stays.
    private static SyncConflict? JoinParticipants(Rows result, Rows original, Rows remote, IReadOnlyDictionary<string, bool> choices)
    {
        foreach (var pair in result.Where(p => p.Key.StartsWith(LocalDatabase.Participants + ":", StringComparison.Ordinal))
            .GroupBy(p => (p.Value["competitionId"], p.Value["athleteId"])).Where(g => g.Count() == 2).Select(g => g.ToArray()).ToArray())
        {
            var (mine, shared) = remote.ContainsKey(pair[1].Key) ? (pair[0], pair[1]) : (pair[1], pair[0]);
            var (chosen, conflict) = Choose(shared.Key, original.GetValueOrDefault(shared.Key), mine.Value, shared.Value, choices);
            if (conflict != null) return conflict;
            result.Remove(mine.Key);
            result[shared.Key] = chosen!;
        }
        return null;
    }

    // Keep a parent when the other device has just added a child to it.
    private static void KeepParents(Rows result, Rows local, Rows remote)
    {
        var queue = new Queue<Fields>(result.Values);
        while (queue.TryDequeue(out var row))
            foreach (var (field, value) in row)
                if (LocalDatabase.Parent(field, row) is string parent)
                {
                    if (!value.StartsWith(parent + ":", StringComparison.Ordinal)) throw new InvalidDataException();
                    if (result.ContainsKey(value)) continue;
                    result[value] = local.GetValueOrDefault(value) ?? remote[value];
                    queue.Enqueue(result[value]);
                }
    }

    // An unknown photo must not look like a removed one, so it is taken from the journal that the devices share.
    internal static Rows WithKnownPhotos(JournalView view, Rows remote)
    {
        Rows rows = new(view.Rows);
        foreach (var key in view.UnknownPhotos)
        {
            var known = SamePerson(view.Index.Baseline, key, rows[key]) ?? SamePerson(remote, key, rows[key]);
            if (known?.GetValueOrDefault(LocalDatabase.PhotoPathKey) is { } photo) rows[key] = new(rows[key]) { [LocalDatabase.PhotoPathKey] = photo };
        }
        return rows;
    }

    private static Fields? SamePerson(Rows rows, string key, Fields athlete) => Identify(athlete).FindIn(
        rows.Where(p => p.Key.StartsWith("athletes:", StringComparison.Ordinal)).Select(p => p.Value),
        rows.GetValueOrDefault(key), Identify);

    private static AthleteIdentity Identify(Fields row) => new(row.GetValueOrDefault("firstName"),
        row.GetValueOrDefault("lastName"), row.GetValueOrDefault("birthYear"), row.GetValueOrDefault("createdAt"));

    public async Task<SyncResult> Run(IReadOnlyDictionary<string, bool> choices, CancellationToken cancel)
    {
        var generation = db.Generation;
        var write = File.GetLastWriteTimeUtc(db.DatabasePath);
        JournalView? before = null;
        long requested;
        if (clean is { } last && last.Generation == generation && last.Write == write &&
            choices.Count == 0 && !File.Exists(db.DatabasePath + "-wal") && MediaUnchanged())
        {
            requested = last.Revision;
        }
        else
        {
            clean = null;
            before = await db.ReadJournal(this);
            requested = before.Index.Revision;
        }

        var (rev, body) = await Request(HttpMethod.Get, "journal", cancel, revision: requested);
        if (before == null && rev == requested && generation == db.Generation) return new(false);

        clean = null;
        before ??= await db.ReadJournal(this);
        var index = before.Index;
        if (index.Revision != requested) throw new SyncRetryException();
        if (rev < index.Revision) throw new InvalidDataException("Palvelussa on vanhempi versio.");
        Rows remote = index.Baseline;
        if (rev != index.Revision)
        {
            await using var gzip = new GZipStream(new MemoryStream(Open(body, "journal:" + rev)), CompressionMode.Decompress);
            remote = (await JsonSerializer.DeserializeAsync<Rows>(gzip, cancellationToken: cancel))!;
            if (requested == 0 && before.Rows.Count != 0)
            {
                before = await db.ReadJournal(this, remote);
                if (before.Index.Revision != requested) throw new SyncRetryException();
            }
        }
        var (merged, conflict) = Merge(index.Baseline, WithKnownPhotos(before, remote), remote, choices);
        if (conflict != null) return new(false, conflict);
        bool upload = !Same(merged, remote);
        if (rev == index.Revision && !upload && Same(merged, before.Rows))
        {
            // Cache only a settled read, never a transfer that may have overlapped an edit.
            if (before.UnknownPhotos.Count == 0 && generation == db.Generation && write == File.GetLastWriteTimeUtc(db.DatabasePath))
                clean = (generation, write, rev);
            return new(false);
        }
        await SyncMedia(before.Media, merged, remote, cancel);
        if (upload) rev = await UploadJournal(merged, rev, cancel);
        return new(await db.CommitJournal(this, before, merged, rev));
    }

    private async Task<long> UploadJournal(Rows merged, long rev, CancellationToken cancel)
    {
        using var buffer = new MemoryStream();
        await using (var zip = new GZipStream(buffer, CompressionLevel.Fastest, true)) await JsonSerializer.SerializeAsync(zip, merged, cancellationToken: cancel);
        var update = await Request(HttpMethod.Put, "journal", cancel, Seal(key, buffer.ToArray(), "journal:" + (rev + 1)), rev);
        if (update.Revision != rev + 1) throw new IOException();
        return update.Revision;
    }

    private async Task SyncMedia(Fields local, Rows merged, Rows remote, CancellationToken cancel)
    {
        var known = Media(remote).ToHashSet();
        foreach (var file in Media(merged).Distinct())
        {
            if (!local.TryGetValue(file, out var path))
                local[file] = await Download(file, cancel);
            else if (!known.Contains(file)) await Upload(file, path, cancel);
        }
    }

    private bool MediaUnchanged()
    {
        foreach (var (reference, hit) in cache)
        {
            var file = new FileInfo(Resolve(reference));
            if (!file.Exists || hit.Stamp != file.LastWriteTimeUtc.Ticks || hit.Size != file.Length)
            {
                cache.Remove(reference);
                return false;
            }
        }
        return true;
    }

    private static IEnumerable<string> Media(Rows rows) => rows.Values.SelectMany(row => row
        .Where(p => p.Key is LocalDatabase.PhotoPathKey or "filePath").Select(p => p.Value));
    private string Resolve(string reference)
    {
        var path = Path.GetFullPath(reference, db.RootPath);
        var info = new FileInfo(path);
        if (!MediaFolders.Any(d => path.StartsWith(Path.Combine(db.RootPath, d) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Tuntematon kuvapolku.");
        for (var dir = info.Directory; dir != null && dir.FullName != db.RootPath; dir = dir.Parent)
            if (dir.Exists && dir.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        if (info.Exists && info.Attributes.HasFlag(FileAttributes.ReparsePoint)) throw new InvalidDataException();
        return path;
    }
    internal bool HasFile(string reference) => File.Exists(Resolve(reference));
    internal string Describe(string reference)
    {
        var file = new FileInfo(Resolve(reference));
        var stamp = file.LastWriteTimeUtc.Ticks;
        if (cache.TryGetValue(reference, out var hit) && hit.Stamp == stamp && hit.Size == file.Length) return hit.Ref;
        using var input = file.OpenRead();
        var ext = file.Extension.ToLowerInvariant().Replace(".jpeg", ".jpg");
        var name = Convert.ToHexStringLower(HMACSHA256.HashData(key, input)) + "." + file.Length + ext;
        cache[reference] = (stamp, file.Length, name);
        return name;
    }
    private static string PartPath(string name, int part) => "media/" + name[..64] + "/" + part;
    private async Task Upload(string name, string path, CancellationToken cancel)
    {
        using var input = File.OpenRead(Resolve(path));
        var buffer = new byte[Chunk];
        int part = 0;
        while (input.Position < input.Length)
        {
            var n = await input.ReadAtLeastAsync(buffer, Chunk, false, cancel);
            string target = PartPath(name, part++);
            await Request(HttpMethod.Put, target, cancel, Seal(key, buffer[..n], target));
        }
    }
    private async Task<string> Download(string name, CancellationToken cancel)
    {
        if (!Regex.IsMatch(name, @"\A[a-f0-9]{64}\.[0-9]{1,9}\.(jpg|webp|gif|png)\z", RegexOptions.None, MatchTimeout)) throw new InvalidDataException();
        var relative = Path.Combine("photos", "sync", name);
        var file = Resolve(relative);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        if (!File.Exists(file))
        {
            var size = long.Parse(name.Split('.')[1]);
            var temp = file + "." + Guid.NewGuid().ToString("N") + ".part";
            try
            {
                using (var output = File.Open(temp, FileMode.CreateNew, FileAccess.Write))
                {
                    int part = 0;
                    while (output.Position < size)
                    {
                        string source = PartPath(name, part++);
                        var data = Open((await Request(HttpMethod.Get, source, cancel)).Data, source);
                        if (data.Length != Math.Min(size - output.Position, Chunk)) throw new InvalidDataException();
                        await output.WriteAsync(data, cancel);
                    }
                }
                File.Move(temp, file);
            }
            finally { File.Delete(temp); }
        }
        if (Describe(relative) != name) throw new InvalidDataException();
        return relative;
    }
}
