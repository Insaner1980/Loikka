using Loikka.Core.Models;
using Loikka.Infrastructure.Database;
using System.Net;
using System.Security.Cryptography;

namespace Loikka.Tests.Database;

[TestClass]
public sealed class JournalSyncTests
{
    private static readonly double[] ExpectedResultsAfterUpload = [8.0, 8.3];
    public TestContext TestContext { get; set; } = null!;

    private sealed class Relay : HttpMessageHandler
    {
        public long Revision;
        public byte[]? Payload;
        public bool Offline;
        public bool Race;
        public Func<Task>? DuringUpload;
        public Dictionary<string, byte[]> Photos = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken token)
        {
            if (Offline) throw new HttpRequestException();
            var path = req.RequestUri!.AbsolutePath;
            if (path.Contains("/media/", StringComparison.Ordinal))
            {
                if (req.Method == HttpMethod.Put) Photos[path] = await req.Content!.ReadAsByteArrayAsync(token);
                return new(HttpStatusCode.OK) { Content = new ByteArrayContent(Photos[path]) };
            }
            var rev = long.Parse(req.Headers.GetValues("x-revision").Single());
            if (req.Method == HttpMethod.Put)
            {
                if (rev != Revision || Race) return new(HttpStatusCode.Conflict);
                Payload = await req.Content!.ReadAsByteArrayAsync(token);
                Revision++;
                if (Interlocked.Exchange(ref DuringUpload, null) is { } edit) await edit();
            }
            var response = new HttpResponseMessage(HttpStatusCode.OK);
            response.Headers.Add("x-revision", Revision.ToString());
            if (req.Method == HttpMethod.Get && rev != Revision) response.Content = new ByteArrayContent(Payload!);
            return response;
        }
    }

    [TestMethod]
    public async Task OfflineCollisionsConflictsAndTamperPreserveBothJournals()
    {
        var root = Directory.CreateTempSubdirectory("loikka-sync-");
        try
        {
            var a = new LocalDatabase(Path.Combine(root.FullName, "one"));
            var b = new LocalDatabase(Path.Combine(root.FullName, "two"));
            await a.InitializeAsync();
            await b.InitializeAsync();
            using var relay = new Relay();
            using var http = new HttpClient(relay);
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))[..43];
            var left = new JournalSync(a, code, http);
            var right = new JournalSync(b, code, http);
            var choices = new Dictionary<string, bool>();
            var athlete = await a.SaveAthleteAsync(new() { FirstName = "Synthetic", LastName = "Fixture", BirthYear = 2015, Gender = "T" });
            await left.Run(choices, default);
            Assert.IsFalse(System.Text.Encoding.UTF8.GetString(relay.Payload!).Contains("Synthetic", StringComparison.Ordinal));
            await right.Run(choices, default);
            var other = (await b.GetAthletesAsync()).Single();
            Result Row(long id, double value) => new()
            {
                AthleteId = id,
                Date = "2026-03-20",
                DisciplineId = 16,
                HurdleHeight = 76.2,
                Value = value,
                Type = "competition",
                Status = "valid",
                Placement = 1,
                CompetitionName = "Fixture"
            };
            var first = await a.SaveResultAsync(Row(athlete.Id, 12.5));
            await b.SaveResultAsync(Row(other.Id, 13.2));
            relay.Offline = true;
            await Assert.ThrowsExactlyAsync<HttpRequestException>(() => left.Run(choices, default));
            relay.Offline = false;
            await right.Run(choices, default);
            relay.Race = true;
            await Assert.ThrowsExactlyAsync<SyncRetryException>(() => left.Run(choices, default));
            relay.Race = false;
            await left.Run(choices, default);
            await right.Run(choices, default);
            Assert.HasCount(2, await a.GetResultsAsync());
            Assert.HasCount(2, await b.GetResultsAsync());
            Assert.AreEqual(76.2, (await b.GetResultsAsync()).First().HurdleHeight);
            var copy = (await b.GetResultsAsync()).Single(r => r.Value == 12.5);
            await a.SaveResultAsync(first with { Value = 11.2 });
            await b.SaveResultAsync(copy with { Value = 12.1 });
            await left.Run(choices, default);
            var clash = await right.Run(choices, default);
            Assert.IsNotNull(clash.Conflict);
            choices[clash.Conflict.Key] = false;
            await right.Run(choices, default);
            Assert.AreEqual(11.2, (await b.GetResultsAsync()).Single(x => x.Id == copy.Id).Value);
            await b.DeleteResultAsync(copy.Id);
            await right.Run(choices, default);
            relay.Payload![13] ^= 1;
            await Assert.ThrowsExactlyAsync<AuthenticationTagMismatchException>(() => left.Run(choices, default));
            Assert.HasCount(2, await a.GetResultsAsync());
            relay.Payload[13] ^= 1;
            await left.Run(choices, default);
            Assert.HasCount(1, await a.GetResultsAsync());
            Assert.AreEqual(13.2, (await a.GetResultsAsync()).Single().Value);
            Directory.CreateDirectory(Path.Combine(a.RootPath, "photos"));
            var bytes = RandomNumberGenerator.GetBytes(530000);
            await File.WriteAllBytesAsync(Path.Combine(a.RootPath, "photos", "test.jpg"), bytes, TestContext.CancellationToken);
            await a.SavePhotoAsync(new() { EntityType = "athletes", EntityId = athlete.Id, FilePath = "photos/test.jpg", SizeBytes = bytes.Length });
            await left.Run(choices, default);
            await right.Run(choices, default);
            Assert.HasCount(2, relay.Photos);
            var restored = (await b.ExportAsync()).Athletes.Single();
            Assert.AreEqual(other.Id, restored.Id);
            Assert.AreSequenceEqual(bytes, File.ReadAllBytes(Directory.GetFiles(Path.Combine(b.RootPath, "photos", "sync")).Single()));
        }
        finally
        {
            root.Delete(true);
        }
    }

    private sealed record Device(LocalDatabase Db, JournalSync Sync)
    {
        public Task<SyncResult> Run(Dictionary<string, bool>? choices = null) => Sync.Run(choices ?? [], default);
    }

    private static async Task WithDevices(Func<Device, Device, Relay, Task> test)
    {
        var root = Directory.CreateTempSubdirectory("loikka-sync-");
        try
        {
            using var relay = new Relay();
            using var http = new HttpClient(relay);
            var code = Convert.ToHexString(RandomNumberGenerator.GetBytes(32))[..43];
            async Task<Device> Open(string name)
            {
                var db = new LocalDatabase(Path.Combine(root.FullName, name));
                await db.InitializeAsync();
                return new(db, new JournalSync(db, code, http));
            }
            await test(await Open("one"), await Open("two"), relay);
        }
        finally
        {
            root.Delete(true);
        }
    }

    [TestMethod]
    public Task IdlePollChecksRemoteWithoutOpeningTheDatabaseAndStillPicksUpEdits() => WithDevices(async (a, b, relay) =>
    {
        var athlete = await SaveAthlete(a);
        await a.Run();
        await a.Run();
        using (File.Open(a.Db.DatabasePath, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.IsFalse((await a.Run()).Changed);
        await b.Run();
        var copy = (await b.Db.GetAthletesAsync()).Single();
        await b.Db.SaveAthleteAsync(copy with { FirstName = "Remote" });
        await b.Run();
        Assert.IsTrue((await a.Run()).Changed);
        await a.Run();
        await a.Db.SaveAthleteAsync(athlete with { FirstName = "Local" });
        await a.Run();
        await b.Run();
        Assert.AreEqual("Local", (await b.Db.GetAthletesAsync()).Single().FirstName);
        Assert.AreEqual(3L, relay.Revision);
    });

    [TestMethod]
    public Task IdlePollDetectsChangesToPhotoFilesWithoutDatabaseEdits() => WithDevices(async (a, _, relay) =>
    {
        var athlete = await SaveAthlete(a);
        var path = Path.Combine("photos", "test.jpg");
        Directory.CreateDirectory(Path.Combine(a.Db.RootPath, "photos"));
        File.WriteAllBytes(Path.Combine(a.Db.RootPath, path), [1, 2]);
        await a.Db.SaveAthleteAsync(athlete with { PhotoPath = path });
        await a.Run();
        await a.Run();
        File.WriteAllBytes(Path.Combine(a.Db.RootPath, path), [3, 4, 5]);
        await a.Run();
        Assert.AreEqual(2L, relay.Revision);
        Assert.HasCount(2, relay.Photos);
    });

    private static Task<Athlete> SaveAthlete(Device device) =>
        device.Db.SaveAthleteAsync(new() { FirstName = "Synthetic", LastName = "Fixture", BirthYear = 2015, Gender = "T" });

    [TestMethod]
    public Task FirstSyncKeepsUnrelatedFamiliesWithTheSameLocalIdsSeparate() => WithDevices(async (left, right, _) =>
    {
        var a = await SaveAthlete(left);
        var b = await right.Db.SaveAthleteAsync(a with { FirstName = "Other" });
        await SaveResult(left, a.Id, 9.1);
        await SaveResult(right, b.Id, 8.2);
        await left.Run();
        Assert.IsNull((await right.Run()).Conflict);
        await left.Run();
        foreach (var device in new[] { left, right })
        {
            var athletes = await device.Db.GetAthletesAsync();
            Assert.HasCount(2, athletes);
            foreach (var person in athletes)
                Assert.AreEqual(person.FirstName == a.FirstName ? 9.1 : 8.2, (await device.Db.GetResultsAsync(person.Id)).Single().Value);
        }
    });

    [TestMethod]
    public Task FirstSyncRecognizesCopiedRowsEvenWithDifferentLocalIds() => WithDevices(async (left, right, _) =>
    {
        var athlete = await SaveAthlete(left);
        var result = await SaveResult(left, athlete.Id, 9.1);
        var copy = await right.Db.SaveAthleteAsync(athlete with { Id = 7 });
        await right.Db.SaveResultAsync(result with { Id = 9, AthleteId = copy.Id });
        await left.Run();
        Assert.IsNull((await right.Run()).Conflict);
        Assert.AreEqual(copy.Id, (await right.Db.GetAthletesAsync()).Single().Id);
        Assert.AreEqual(9L, (await right.Db.GetResultsAsync()).Single().Id);
        Assert.IsFalse((await left.Run()).Changed);
    });

    [TestMethod]
    public Task FirstSyncDoesNotGuessWhichNamesakeOwnsAResult() => WithDevices(async (left, right, _) =>
    {
        var athlete = await SaveAthlete(left);
        await left.Db.SaveAthleteAsync(athlete with { Id = 0 });
        await right.Db.SaveAthleteAsync(athlete with { Id = 1 });
        await SaveResult(right, 1, 8.2);
        await left.Run();
        await right.Run();
        await left.Run();
        Assert.HasCount(3, await left.Db.GetAthletesAsync());
        Assert.AreEqual(3L, (await left.Db.GetResultsAsync()).Single().AthleteId);
    });

    [TestMethod]
    public Task ChoosingRemoteAppliesItsCreationTimeAndConverges() => WithDevices(async (left, right, _) =>
    {
        await SaveAthlete(left);
        await left.Run();
        await right.Run();
        await TestData.SqlAsync(left.Db.DatabasePath, "UPDATE athletes SET created_at='2025-01-02 03:04:05'", TestContext.CancellationToken);
        var copy = (await right.Db.GetAthletesAsync()).Single();
        await right.Db.SaveAthleteAsync(copy with { ClubName = "Local" });
        await left.Run();
        var conflict = (await right.Run()).Conflict;
        Assert.IsNotNull(conflict);
        Assert.IsTrue((await right.Run(new() { [conflict.Key] = false })).Changed);
        Assert.AreEqual("2025-01-02 03:04:05", (await right.Db.GetAthletesAsync()).Single().CreatedAt);
        Assert.IsFalse((await right.Run()).Changed);
    });

    private static Task<Result> SaveResult(Device device, long athlete, double value) => device.Db.SaveResultAsync(new()
    {
        AthleteId = athlete,
        Date = "2026-03-20",
        DisciplineId = 1,
        Value = value,
        Type = "training",
        Status = "valid"
    });

    private static async Task<(Competition Competition, long Athlete)> SharedCompetition(Device left, Device right)
    {
        var athlete = await SaveAthlete(left);
        var competition = await left.Db.SaveCompetitionAsync(new() { Name = "Fixture", Date = "2026-07-01" });
        await left.Run();
        await right.Run();
        return (competition, athlete.Id);
    }

    [TestMethod]
    public Task RecreatedParticipantReachesTheOtherDevice() => WithDevices(async (left, right, _) =>
    {
        var (competition, athlete) = await SharedCompetition(left, right);
        await left.Db.SaveCompetitionAsync(competition, [new() { AthleteId = athlete }]);
        await left.Run();
        await right.Run();
        await left.Db.SaveCompetitionAsync(competition, []);
        await left.Db.SaveCompetitionAsync(competition, [new() { AthleteId = athlete, DisciplinesPlanned = [1] }]);
        await left.Run();
        await right.Run();
        Assert.AreSequenceEqual(new long[] { 1 }, (await right.Db.GetParticipantsAsync()).Single().DisciplinesPlanned!);
    });

    [TestMethod]
    public Task SameParticipantAddedOnBothDevicesIsStoredOnce() => WithDevices(async (left, right, _) =>
    {
        var (competition, athlete) = await SharedCompetition(left, right);
        await left.Db.SaveCompetitionAsync(competition, [new() { AthleteId = athlete }]);
        var copy = (await right.Db.GetCompetitionsAsync()).Single();
        await right.Db.SaveCompetitionAsync(copy, [new() { AthleteId = (await right.Db.GetAthletesAsync()).Single().Id }]);
        await left.Run();
        Assert.IsNull((await right.Run()).Conflict);
        await left.Run();
        Assert.HasCount(1, await left.Db.GetParticipantsAsync());
        Assert.HasCount(1, await right.Db.GetParticipantsAsync());
    });

    [TestMethod]
    [DataRow(true, 2L)]
    [DataRow(false, 1L)]
    public Task DifferentPlansForTheSameParticipantAskTheUser(bool useLocal, long expected) => WithDevices(async (left, right, _) =>
    {
        var (competition, athlete) = await SharedCompetition(left, right);
        await left.Db.SaveCompetitionAsync(competition, [new() { AthleteId = athlete, DisciplinesPlanned = [1] }]);
        var copy = (await right.Db.GetCompetitionsAsync()).Single();
        await right.Db.SaveCompetitionAsync(copy, [new() { AthleteId = (await right.Db.GetAthletesAsync()).Single().Id, DisciplinesPlanned = [2] }]);
        await left.Run();
        var clash = await right.Run();
        Assert.IsNotNull(clash.Conflict);
        await right.Run(new() { [clash.Conflict.Key] = useLocal });
        await left.Run();
        foreach (var device in new[] { left, right })
            Assert.AreSequenceEqual(new[] { expected }, (await device.Db.GetParticipantsAsync()).Single().DisciplinesPlanned!);
    });

    [TestMethod]
    public Task ChangesMadeDuringUploadReachTheOtherDevice() => WithDevices(async (left, right, relay) =>
    {
        var athlete = await SaveAthlete(left);
        var removed = await SaveResult(left, athlete.Id, 8.1);
        var edited = await SaveResult(left, athlete.Id, 8.2);
        relay.DuringUpload = async () =>
        {
            await left.Db.DeleteResultAsync(removed.Id);
            await left.Db.SaveResultAsync(edited with { Value = 8.0 });
            await SaveResult(left, athlete.Id, 8.3);
        };
        await left.Run();
        Assert.IsNull((await left.Run()).Conflict);
        await right.Run();
        foreach (var device in new[] { left, right })
            Assert.AreSequenceEqual(ExpectedResultsAfterUpload, (await device.Db.GetResultsAsync()).Select(r => r.Value).Order().ToArray());
    });

    [TestMethod]
    public Task RemoteRowsArriveWhenTheUserEditsDuringUpload() => WithDevices(async (left, right, relay) =>
    {
        var athlete = await SaveAthlete(left);
        await left.Run();
        await right.Run();
        await SaveResult(right, (await right.Db.GetAthletesAsync()).Single().Id, 8.1);
        await right.Run();
        await SaveResult(left, athlete.Id, 8.2);
        relay.DuringUpload = () => SaveResult(left, athlete.Id, 8.3);
        await left.Run();
        Assert.HasCount(3, await left.Db.GetResultsAsync());
        await left.Run();
        await right.Run();
        Assert.HasCount(3, await right.Db.GetResultsAsync());
    });

    private static async Task<Athlete> SaveAthleteWithPhoto(Device device, string name, string createdAt, byte[] photo)
    {
        var path = Path.Combine("profile_photos", name + ".jpg");
        Directory.CreateDirectory(Path.Combine(device.Db.RootPath, "profile_photos"));
        await File.WriteAllBytesAsync(Path.Combine(device.Db.RootPath, path), photo);
        return await device.Db.SaveAthleteAsync(new() { FirstName = name, LastName = "Fixture", BirthYear = 2015, Gender = "T", PhotoPath = path, CreatedAt = createdAt });
    }

    private static async Task AssertPhoto(Device device, string name, byte[] expected)
    {
        var athlete = (await device.Db.GetAthletesAsync()).Single(a => a.FirstName == name);
        Assert.AreSequenceEqual(expected, await File.ReadAllBytesAsync(Path.Combine(device.Db.RootPath, athlete.PhotoPath!)));
    }

    [TestMethod]
    [DataRow(false, false)]
    [DataRow(true, false)]
    [DataRow(true, true)]
    public Task ImportedPhotoReferenceWithoutItsFileGetsThePhotoOfTheSameAthlete(bool gap, bool swapIds) => WithDevices(async (left, right, _) =>
    {
        byte[] aino = [1, 2, 3], eero = [4, 5];
        var spare = await SaveAthlete(left);
        await SaveAthleteWithPhoto(left, "Aino", "2026-01-01 10:00:00", aino);
        await SaveAthleteWithPhoto(left, "Eero", "2026-02-02 10:00:00", eero);
        if (gap) await left.Db.DeleteAthleteAsync(spare.Id);
        await left.Run();
        await right.Run();
        var imported = await left.Db.ExportAsync();
        if (gap)
        {
            Assert.AreSequenceEqual(imported.Athletes.Select(a => a.Id).ToArray(),
                (await right.Db.GetAthletesAsync()).Select(a => a.Id).ToArray());
        }
        if (swapIds) (imported.Athletes[0].Id, imported.Athletes[1].Id) = (imported.Athletes[1].Id, imported.Athletes[0].Id);
        await right.Db.ImportAsync(imported);
        Assert.IsNull((await right.Run()).Conflict);
        Assert.IsNull((await left.Run()).Conflict);
        foreach (var device in new[] { left, right })
        {
            await AssertPhoto(device, "Aino", aino);
            await AssertPhoto(device, "Eero", eero);
        }
        Assert.IsFalse((await right.Run()).Changed);
    });

    [TestMethod]
    public Task ImportWithoutPhotosDoesNotRemoveThePhotoFromTheOtherDevice() => WithDevices(async (left, right, _) =>
    {
        byte[] photo = [1, 2, 3];
        await SaveAthleteWithPhoto(left, "Aino", "2026-01-01 10:00:00", photo);
        await left.Run();
        await right.Run();
        var data = await left.Db.ExportAsync();
        data.Athletes.Single().PhotoPath = null;
        await left.Db.ImportAsync(data);
        await left.Run();
        await right.Run();
        await AssertPhoto(left, "Aino", photo);
        await AssertPhoto(right, "Aino", photo);
    });

    [TestMethod]
    public Task PhotoReferenceThatNoDeviceCanFillStaysInPlace() => WithDevices(async (left, right, _) =>
    {
        const string reference = "profile_photos/missing.jpg";
        var athlete = await SaveAthlete(left);
        athlete.PhotoPath = reference;
        await left.Db.SaveAthleteAsync(athlete);
        await left.Run();
        await right.Run();
        Assert.AreEqual(reference, (await left.Db.GetAthletesAsync()).Single().PhotoPath);
        Assert.IsNull((await right.Db.GetAthletesAsync()).Single().PhotoPath);
    });
}
