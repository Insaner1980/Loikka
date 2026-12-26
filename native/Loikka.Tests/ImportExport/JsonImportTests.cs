using Loikka.Core.Models;
using Loikka.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Loikka.Tests.ImportExport;

[TestClass]
public sealed class JsonImportTests
{
    private string root = null!;
    private LocalDatabase db = null!;
    [TestInitialize]
    public async Task Setup()
    {
        root = TestData.NewRoot();
        db = new(root);
        await db.InitializeAsync();
    }

    private async Task ImportFileAsync(string path) => await db.ImportAsync(await LocalDatabase.ReadImportFileAsync(path, TestContext.CancellationToken));

    [TestCleanup]
    public void Cleanup() => TestData.Delete(root);

    [TestMethod]
    public async Task ZeroTargetHistoricalGoalIsPreserved()
    {
        var data = new ExportData
        {
            Version = "1.0.0",
            Athletes = [new()
            {
                Id = 7,
                FirstName = "Fixture",
                LastName = "Only",
                Gender = "P",
                BirthYear = 2010
            }

            ],
            Goals = [new()
            {
                Id = 8,
                AthleteId = 7,
                DisciplineId = 3,
                TargetValue = 0,
                Status = "active"
            }

            ]
        };
        await db.ImportAsync(data);
        Assert.AreEqual(0d, (await db.GetGoalsAsync()).Single().TargetValue);
    }

    [TestMethod]
    public async Task SuccessfulImportKeepsConsistentPreImportSnapshot()
    {
        await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010 });
        var data = await db.ExportAsync();
        data.Athletes[0].FirstName = "Changed";
        await db.ImportAsync(data);
        var backup = Directory.GetFiles(Path.Combine(root, "backups"), "pre-import-*.db").Single();
        await using var c = new SqliteConnection($"Data Source={backup};Mode=ReadOnly;Pooling=False");
        await c.OpenAsync(TestContext.CancellationToken);
        await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT first_name FROM athletes WHERE id=7";
        Assert.AreEqual("Original", await cmd.ExecuteScalarAsync(TestContext.CancellationToken));
    }

    private static Athlete Person(long id, string firstName, string createdAt, string? photo = null) => new()
    {
        Id = id,
        FirstName = firstName,
        LastName = "Fixture",
        Gender = "T",
        BirthYear = 2015,
        CreatedAt = createdAt,
        PhotoPath = photo
    };

    [TestMethod]
    public async Task RepeatedImportMatchesNamesakesByCreationTimeBeforeLocalId()
    {
        var first = await db.SaveAthleteAsync(Person(1, "Aino", "2026-01-01 10:00:00", "profile_photos/first.jpg"));
        var second = await db.SaveAthleteAsync(Person(2, "Aino", "2026-02-02 10:00:00", "profile_photos/second.jpg"));
        var data = new ExportData
        {
            Version = "1.0.0",
            Athletes = [first with { Id = 2, PhotoPath = null }, second with { Id = 1, PhotoPath = null }]
        };
        await db.ImportAsync(data);
        Assert.AreEqual(first.PhotoPath, (await db.GetAthleteAsync(2))!.PhotoPath);
        Assert.AreEqual(second.PhotoPath, (await db.GetAthleteAsync(1))!.PhotoPath);

        await db.ImportAsync(data);
        var imported = await db.GetAthletesAsync();
        Assert.AreSequenceEqual(
            new[] { (second.CreatedAt, second.PhotoPath), (first.CreatedAt, first.PhotoPath) },
            imported.Select(a => (a.CreatedAt, a.PhotoPath)).ToArray());
    }

    [TestMethod]
    public async Task RepeatedImportWithPhotoKeepsOmittedCreationTime()
    {
        var original = await db.SaveAthleteAsync(Person(1, "Aino", "2026-01-01 10:00:00"));
        var row = Person(1, "Aino", "", "profile_photos/aino.jpg");
        var data = new ExportData { Version = "1.0.0", Athletes = [row] };

        await db.ImportAsync(data);
        await db.ImportAsync(data);

        var stored = (await db.GetAthleteAsync(original.Id))!;
        Assert.AreEqual(original.CreatedAt, stored.CreatedAt);
        Assert.AreEqual(row.PhotoPath, stored.PhotoPath);
        Assert.AreEqual("", row.CreatedAt);
        Assert.AreEqual("", row.UpdatedAt);
    }

    [TestMethod]
    public async Task ImportWithoutPhotosKeepsThePhotoOfTheSameAthlete()
    {
        await db.SaveAthleteAsync(Person(1, "Aino", "2026-01-01 10:00:00", "profile_photos/aino.jpg"));
        await db.SaveAthleteAsync(Person(2, "Eero", "2026-02-02 10:00:00", "profile_photos/eero.jpg"));
        await db.SaveAthleteAsync(Person(3, "Oona", "2026-03-03 10:00:00", "profile_photos/oona.jpg"));
        await db.SaveAthleteAsync(Person(4, "Elsa", "2026-04-04 10:00:00", "profile_photos/elsa.jpg"));
        await db.ImportAsync(new ExportData
        {
            Version = "1.0.0",
            Athletes =
            [
                Person(1, "Eero", "2026-02-02 10:00:00"),
                Person(2, "Aino", "2026-01-01 10:00:00"),
                Person(3, "Oona Maria", "2026-03-03 10:00:00"),
                Person(4, "Stranger", "2026-05-05 10:00:00"),
                Person(5, "Elsa", "2026-04-04 10:00:00", "profile_photos/new.jpg")
            ]
        });
        Assert.AreSequenceEqual(
            new[] { "profile_photos/eero.jpg", "profile_photos/aino.jpg", "profile_photos/oona.jpg", null, "profile_photos/new.jpg" },
            (await db.GetAthletesAsync()).OrderBy(a => a.Id).Select(a => a.PhotoPath).ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CombinedCycleInImportOrAcrossExistingRowsFailsBeforeBackup(bool keepExistingChild)
    {
        var athlete = await db.SaveAthleteAsync(new() { FirstName = "Cycle", LastName = "Fixture", Gender = "P", BirthYear = 2010 });
        var parent = await db.SaveResultAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid" });
        var child = await db.SaveResultAsync(parent with { Id = 0, CombinedEventId = parent.Id });
        var before = await db.GetResultsAsync();
        var data = await db.ExportAsync();
        data.Results.Single(r => r.Id == parent.Id).CombinedEventId = child.Id;
        if (keepExistingChild) data.Results.RemoveAll(r => r.Id == child.Id);

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ImportAsync(data));

        Assert.Contains("cyclic", error.Message);
        Assert.AreSequenceEqual(before, await db.GetResultsAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
    }

    [TestMethod]
    public async Task ImportingMovedCombinedParentRejectsAgainstExistingUnimportedChild()
    {
        var a = await db.SaveAthleteAsync(new() { FirstName = "Original", LastName = "Fixture", BirthYear = 2010, Gender = "P" });
        var b = await db.SaveAthleteAsync(new() { FirstName = "Other", LastName = "Fixture", BirthYear = 2010, Gender = "P" });
        var parent = await db.SaveResultAsync(new() { AthleteId = a.Id, DisciplineId = 31, Date = "2026-07-01", Value = 100, Type = "competition", Status = "valid" });
        var child = await db.SaveResultAsync(new() { AthleteId = a.Id, DisciplineId = 3, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid", CombinedEventId = parent.Id });
        var data = new ExportData
        {
            Version = "1.0.0",
            Results = [parent with
            {
                AthleteId = b.Id
            }

            ]
        };
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ImportAsync(data));
        var rows = await db.GetResultsAsync();
        Assert.AreEqual(a.Id, rows.Single(r => r.Id == parent.Id).AthleteId);
        Assert.AreEqual(a.Id, rows.Single(r => r.Id == child.Id).AthleteId);
        Assert.AreEqual(parent.Id, rows.Single(r => r.Id == child.Id).CombinedEventId);
        await db.DeleteAthleteAsync(b.Id);
        Assert.HasCount(2, await db.GetResultsAsync(a.Id));
    }

    [TestMethod]
    public async Task MissingCollectionIsRejectedBeforeWrites()
    {
        var file = Path.Combine(root, "invalid.json");
        await File.WriteAllTextAsync(file, """{"version":"1.0.0","athletes":[],"results":[],"competitions":[],"goals":[]}""", TestContext.CancellationToken);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ImportFileAsync(file));
        Assert.IsEmpty(await db.GetAthletesAsync());
    }

    [TestMethod]
    [DataRow("photos/athletes/7/kuva Ä.png")]
    [DataRow("profile_photos/athlete_7.png")]
    public async Task FileExportMakesManagedAbsolutePhotoReferencePortableWithoutChangingStoredData(string relative)
    {
        var absolute = Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar));
        var original = await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = absolute });
        var file = Path.Combine(root, "portable.json");

        await db.ExportFileAsync(file);

        var exported = await LocalDatabase.ReadImportFileAsync(file, TestContext.CancellationToken);
        Assert.AreEqual(relative.Replace('/', Path.DirectorySeparatorChar), exported.Athletes.Single().PhotoPath);
        Assert.AreEqual(original, (await db.GetAthletesAsync()).Single());
        Assert.IsFalse(File.Exists(absolute));
        var restored = new LocalDatabase(Path.Combine(root, "restored"));
        await restored.InitializeAsync();
        await restored.ImportAsync(exported);
        Assert.AreEqual(relative.Replace('/', Path.DirectorySeparatorChar), (await restored.GetAthletesAsync()).Single().PhotoPath);
        Assert.AreEqual(original, (await db.GetAthletesAsync()).Single());
    }

    [TestMethod]
    [DataRow("../outside/photos/photo.png")]
    [DataRow("profile_photos-other/photo.png")]
    [DataRow("native-preferences.json")]
    public async Task FileExportPreservesUnmanagedAbsoluteReferencesAndImportStillRejectsThem(string relative)
    {
        var absolute = Path.GetFullPath(Path.Combine(root, relative));
        var original = await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = absolute });
        var file = Path.Combine(root, "unmanaged.json");

        await db.ExportFileAsync(file);

        var exported = await LocalDatabase.ReadImportFileAsync(file, TestContext.CancellationToken);
        Assert.AreEqual(absolute, exported.Athletes.Single().PhotoPath);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ImportAsync(exported));
        Assert.AreEqual(original, (await db.GetAthletesAsync()).Single());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
    }

    [TestMethod]
    [DataRow("unsafe-photo")]
    [DataRow("invalid-athlete")]
    [DataRow("unknown-discipline")]
    public async Task PreviewValidationRejectsInvalidDataWithoutBackupOrWrites(string invalid)
    {
        var original = await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010 });
        var data = await db.ExportAsync();
        data.Athletes[0].FirstName = "Changed";
        if (invalid == "unsafe-photo") data.Athletes[0].PhotoPath = Path.Combine(root, "profile_photos", "photo.jpg");
        if (invalid == "invalid-athlete") data.Athletes[0].Gender = "invalid";
        if (invalid == "unknown-discipline") data.Results.Add(new() { Id = 1, AthleteId = 7, DisciplineId = 999999, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid" });

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ValidateImportAsync(data));

        Assert.AreEqual(original, (await db.GetAthletesAsync()).Single());
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
    }

    [TestMethod]
    public async Task ValidPreviewDoesNotWriteAndImportRechecksChangedDatabaseReferences()
    {
        var original = await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010 });
        var data = new ExportData { Version = "1.0.0", Results = [new() { Id = 1, AthleteId = 7, DisciplineId = 3, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid" }] };

        await db.ValidateImportAsync(data);

        Assert.AreEqual(original, (await db.GetAthletesAsync()).Single());
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
        await db.DeleteAthleteAsync(original.Id);
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ImportAsync(data));
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task ApprovedPreviewDoesNotRereadChangedOrDeletedSource(bool deleteSource)
    {
        await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010 });
        var data = await db.ExportAsync();
        data.Athletes[0].FirstName = "Approved";
        var file = Path.Combine(root, "preview.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(data, LegacyJson.Options), TestContext.CancellationToken);
        var preview = await LocalDatabase.ReadImportFileAsync(file, TestContext.CancellationToken);

        if (deleteSource)
        {
            File.Delete(file);
        }
        else
        {
            data.Athletes[0].FirstName = "Changed after preview";
            await File.WriteAllTextAsync(file, JsonSerializer.Serialize(data, LegacyJson.Options), TestContext.CancellationToken);
        }

        await db.ImportAsync(preview);

        Assert.AreEqual("Approved", (await db.GetAthletesAsync()).Single().FirstName);
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(root, "backups"), "pre-import-*.db"));
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("42")]
    public async Task PreviewRejectsNonObjectRootWithoutWrites(string json)
    {
        var file = Path.Combine(root, "invalid-root.json");
        await File.WriteAllTextAsync(file, json, TestContext.CancellationToken);

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => LocalDatabase.ReadImportFileAsync(file, TestContext.CancellationToken));

        Assert.IsEmpty(await db.GetAthletesAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "backups")));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow(" \t ")]
    [DataRow("profile_photos/athlete_7.jpg")]
    [DataRow(@"profile_photos\Urheilija Ä 雪 7.png")]
    [DataRow("photos/athletes/7/Päivä 1 雪.png")]
    [DataRow(@"photos\profile.jpg")]
    [DataRow(@"PROFILE_PHOTOS\kuva.png")]
    [DataRow("./photos/athletes/7/../7/kuva.png")]
    [DataRow(@"photos\athletes/7\..\7/kuva.png")]
    [DataRow("photos/../profile_photos/kuva.jpg")]
    public async Task SafePhotoReferencesPreserveIdUpdatesAndOmittedRecords(string? photoPath)
    {
        var original = await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = "profile_photos/original.jpg" });
        // Previously stored references are outside the JSON import boundary.
        var omitted = await db.SaveAthleteAsync(new() { Id = 8, FirstName = "Omitted", LastName = "Fixture", Gender = "T", BirthYear = 2011, PhotoPath = @"C:\Synthetic\existing.jpg" });
        await db.SaveResultAsync(new() { AthleteId = original.Id, DisciplineId = 3, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid" });
        var results = await db.GetResultsAsync();
        var data = new ExportData
        {
            Version = "1.0.0",
            Athletes =
            [
                original with { FirstName = "Updated", PhotoPath = photoPath },
                new() { Id = 9, FirstName = "New", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = photoPath }
            ]
        };
        var file = Path.Combine(root, "safe-photos.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(data, LegacyJson.Options), TestContext.CancellationToken);

        await ImportFileAsync(file);

        var athletes = await db.GetAthletesAsync();
        Assert.HasCount(3, athletes);
        var updated = athletes.Single(a => a.Id == original.Id);
        Assert.AreEqual("Updated", updated.FirstName);
        Assert.AreEqual(string.IsNullOrWhiteSpace(photoPath) ? original.PhotoPath : photoPath, updated.PhotoPath);
        Assert.AreEqual(original.CreatedAt, updated.CreatedAt);
        Assert.AreEqual(photoPath, athletes.Single(a => a.Id == 9).PhotoPath);
        Assert.AreEqual(omitted, athletes.Single(a => a.Id == omitted.Id));
        Assert.AreSequenceEqual(results, await db.GetResultsAsync());
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "photos")));
        Assert.IsFalse(Directory.Exists(Path.Combine(root, "profile_photos")));
    }

    [TestMethod]
    public async Task OmittedPhotoAndCreationTimeKeepTheirCurrentValues()
    {
        const string createdAt = "2026-01-01 10:00:00";
        await db.SaveAthleteAsync(new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = "profile_photos/original.jpg", CreatedAt = createdAt });
        var file = Path.Combine(root, "omitted-photo.json");
        await File.WriteAllTextAsync(file, """{"version":"1.0.0","athletes":[{"id":7,"firstName":"Updated","lastName":"Fixture","gender":"P","birthYear":2010}],"results":[],"competitions":[],"goals":[],"medals":[]}""", TestContext.CancellationToken);

        await ImportFileAsync(file);

        var athlete = (await db.GetAthletesAsync()).Single();
        Assert.AreEqual(7L, athlete.Id);
        Assert.AreEqual("Updated", athlete.FirstName);
        Assert.AreEqual("profile_photos/original.jpg", athlete.PhotoPath);
        Assert.AreEqual(createdAt, athlete.CreatedAt);
    }

    [TestMethod]
    [DataRow(@"C:\Synthetic\outside.jpg")]
    [DataRow("C:/Synthetic/outside.jpg")]
    [DataRow(@"C:profile_photos\photo.jpg")]
    [DataRow(@"\profile_photos\photo.jpg")]
    [DataRow("/profile_photos/photo.jpg")]
    [DataRow(@"\\example.invalid\share\photo.jpg")]
    [DataRow("//example.invalid/share/photo.jpg")]
    [DataRow("https://example.invalid/photo.jpg")]
    [DataRow("file:///C:/Synthetic/photo.jpg")]
    [DataRow("file://example.invalid/share/photo.jpg")]
    [DataRow("ms-appdata:///local/photo.jpg")]
    [DataRow(@"\\?\C:\Synthetic\photo.jpg")]
    [DataRow(@"\\?\UNC\example.invalid\share\photo.jpg")]
    [DataRow(@"\\.\C:\Synthetic\photo.jpg")]
    [DataRow(@"\??\C:\Synthetic\photo.jpg")]
    [DataRow("photos/NUL.jpg")]
    [DataRow("profile_photos/CON")]
    [DataRow("photos/COM1.png")]
    [DataRow("photos/LPT¹.png")]
    [DataRow("photos/CONOUT$")]
    [DataRow("photos/photo.jpg:stream")]
    [DataRow("photos/invalid\0.jpg")]
    [DataRow("../outside.jpg")]
    [DataRow("photos/../../outside.jpg")]
    [DataRow(@"photos\..\..\outside.jpg")]
    [DataRow(@"photos/..\../outside.jpg")]
    [DataRow("profile_photos/../backups/photo.jpg")]
    [DataRow("photos/../photos-other/photo.jpg")]
    [DataRow("profile_photos/../profile_photos-other/photo.jpg")]
    [DataRow("photos-other/photo.jpg")]
    [DataRow("profile_photos-other/photo.jpg")]
    [DataRow("photos/.. /../outside.jpg")]
    [DataRow("profile_photos./photo.jpg")]
    [DataRow("photo.jpg")]
    [DataRow("photos")]
    [DataRow("photos/")]
    [DataRow("profile_photos/.")]
    [DataRow("photos/nested/..")]
    public async Task UnsafePhotoReferenceRejectsEntireJsonBeforeAnyChanges(string photoPath)
    {
        await db.ImportAsync(new ExportData
        {
            Version = "1.0.0",
            Athletes =
            [
                new() { Id = 7, FirstName = "Original", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = "profile_photos/original.jpg" },
                new() { Id = 8, FirstName = "Omitted", LastName = "Fixture", Gender = "T", BirthYear = 2011, PhotoPath = "photos/omitted.jpg" }
            ],
            Results = [new() { Id = 1, AthleteId = 7, DisciplineId = 3, Date = "2026-07-01", Value = 12, Type = "competition", Status = "valid" }],
            Competitions = [new() { Id = 1, Name = "Fixture", Date = "2026-07-01" }],
            Goals = [new() { Id = 1, AthleteId = 7, DisciplineId = 3, TargetValue = 11, Status = "active" }],
            Medals = [new() { Id = 1, AthleteId = 7, ResultId = 1, CompetitionId = 1, DisciplineId = 3, Type = "gold", Date = "2026-07-01" }]
        });
        await db.SavePhotoAsync(new() { EntityType = "athletes", EntityId = 7, FilePath = "photos/original.jpg", ThumbnailPath = "photos/thumbnails/original.png" });
        var before = await db.ExportAsync();
        var photos = await db.GetPhotosAsync();
        var backups = Directory.GetFiles(Path.Combine(root, "backups"));
        var data = before with
        {
            Athletes =
            [
                before.Athletes[0] with { FirstName = "Changed", PhotoPath = "profile_photos/changed.jpg" },
                new() { Id = 9, FirstName = "Valid", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = "photos/new.jpg" },
                new() { Id = 10, FirstName = "Unsafe", LastName = "Fixture", Gender = "P", BirthYear = 2010, PhotoPath = photoPath }
            ],
            Results = [before.Results[0] with { Value = 10 }],
            Competitions = [before.Competitions[0] with { Name = "Changed" }],
            Goals = [before.Goals[0] with { TargetValue = 10 }],
            Medals = [before.Medals[0] with { Type = "silver" }]
        };
        var file = Path.Combine(root, "unsafe-photo.json");
        await File.WriteAllTextAsync(file, JsonSerializer.Serialize(data, LegacyJson.Options), TestContext.CancellationToken);

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => ImportFileAsync(file));

        Assert.Contains("profiilikuvan polun", error.Message);
        Assert.Contains("Tietoja ei muutettu.", error.Message);
        var after = await db.ExportAsync();
        Assert.AreSequenceEqual(before.Athletes, after.Athletes);
        Assert.AreSequenceEqual(before.Results, after.Results);
        Assert.AreSequenceEqual(before.Competitions, after.Competitions);
        Assert.AreSequenceEqual(before.Goals, after.Goals);
        Assert.AreSequenceEqual(before.Medals, after.Medals);
        Assert.AreSequenceEqual(photos, await db.GetPhotosAsync());
        Assert.AreSequenceEqual(backups, Directory.GetFiles(Path.Combine(root, "backups")), SequenceOrder.InAnyOrder);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task UnsafePhotoReferenceIsRejectedBeforeOpeningDatabase(bool absolute)
    {
        var unopenedRoot = Path.Combine(root, "not-created");
        var unopened = new LocalDatabase(unopenedRoot);
        var photoPath = absolute
            ? Path.Combine(unopenedRoot, "profile_photos", "photo.jpg")
            : "../not-created-other/photos/photo.jpg";
        var data = new ExportData
        {
            Version = "1.0.0",
            Athletes = [new() { Id = 7, FirstName = "Fixture", LastName = "Only", Gender = "P", BirthYear = 2010, PhotoPath = photoPath }]
        };

        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => unopened.ImportAsync(data));

        Assert.Contains("profiilikuvan polun", error.Message);
        Assert.IsFalse(Directory.Exists(unopenedRoot));
    }

    public TestContext TestContext { get; set; }
}
