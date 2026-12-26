using Loikka.Core.Models;
using Loikka.Core.Data;
using Loikka.Core.Rules;
using Loikka.Infrastructure.Database;
using Microsoft.Data.Sqlite;
using System.Text.Json;

namespace Loikka.Tests.Database;

[TestClass]
public sealed class PersistenceBehaviorTests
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

    [TestCleanup]
    public void Cleanup() => TestData.Delete(root);

    private Task<Athlete> AthleteAsync(string first = "Test", int birthYear = 2010) => db.SaveAthleteAsync(new() { FirstName = first, LastName = "Fixture", BirthYear = birthYear, Gender = "P" });
    private static Result Result(long athlete, double value = 12) => new()
    {
        AthleteId = athlete,
        DisciplineId = 3,
        Date = "2026-07-01",
        Value = value,
        Type = "competition",
        Status = "valid",
        CompetitionName = "Fixture",
        Placement = 1
    };
    [TestMethod]
    public async Task FractionalHeightsAndAddedEventsSurviveReopenAndJsonExchange()
    {
        var athlete = await AthleteAsync(birthYear: 2014);
        var hurdle = await db.SaveResultAsync(Result(athlete.Id, 11.2) with
        {
            DisciplineId = 16,
            HurdleHeight = 76.2,
            HurdleSpacing = 7.5
        });
        Assert.AreEqual(76.2, hurdle.HurdleHeight);
        await db.SaveResultAsync(Result(athlete.Id, 380) with { DisciplineId = 55 });
        await db.SaveResultAsync(Result(athlete.Id, 381) with { DisciplineId = 55 });
        var reopened = new LocalDatabase(root);
        await reopened.InitializeAsync();
        Assert.AreEqual(76.2, (await reopened.GetResultsAsync()).First().HurdleHeight);
        Assert.HasCount(1, (await reopened.GetDisciplinesAsync()).Where(d => d.Id == 55));
        var json = Path.Combine(root, "export.json");
        await reopened.ExportFileAsync(json);
        var copy = new LocalDatabase(Path.Combine(root, "copy"));
        await copy.InitializeAsync();
        await copy.ImportAsync(await LocalDatabase.ReadImportFileAsync(json, TestContext.CancellationToken));
        var rows = await copy.GetResultsAsync();
        Assert.AreEqual(76.2, rows.First().HurdleHeight);
        Assert.AreEqual("A", SkillLimits.ForResult(rows.First(), athlete, DisciplineCatalog.Find(16)!));
        Assert.HasCount(2, rows.Where(r => r.DisciplineId == 55));
        Assert.AreEqual("1500 m esteet", (await copy.GetDisciplinesAsync()).Single(d => d.Id == 55).Name);
    }

    [TestMethod]
    public async Task TrainingAndDifferentImplementsCannotReplaceCompetitionBests()
    {
        var athlete = await AthleteAsync();
        var shot = DisciplineCatalog.Find(26)!;
        var regular = Result(athlete.Id, 9) with { DisciplineId = 26, EquipmentWeight = 3 };
        await db.SaveResultAsync(regular with { Date = "2025-01-01", Value = 8 });
        await db.SaveResultAsync(regular with { EquipmentWeight = 2, Value = 13 });
        await db.SaveResultAsync(regular with { Type = "training", Value = 14 });
        await db.SaveResultAsync(regular);
        var results = await db.GetResultsAsync();
        var training = results.Single(r => r.Type == "training");
        Assert.IsFalse(training.IsPersonalBest);
        Assert.IsFalse(training.IsSeasonBest);
        Assert.HasCount(2, results.Where(r => r.IsPersonalBest));
        var groups = StatisticsRules.Series(results, athlete, shot, 2026).ToList();
        Assert.HasCount(3, groups);
        var heavy = groups.Single(g => !g.Key.Training && g.Key.Weight == 3);
        var season = StatisticsRules.Season(heavy, athlete.Id, shot, 2026);
        Assert.AreEqual(9.0, season.BestResult);
        Assert.AreEqual(9.0, season.AverageResult);
        Assert.AreEqual(1.0, season.Improvement);
        Assert.AreEqual(9.0, StatisticsRules.Progress(heavy, athlete.Id, shot).AllTimeBest!.Value);
        Assert.IsNull(StatisticsRules.Season(groups.Single(g => g.Key.Weight == 2), athlete.Id, shot, 2026).Improvement);
    }

    [TestMethod]
    public async Task FinnishCultureCreatesSqliteCompatibleUtcTimestamps()
    {
        var previous = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fi-FI");
            var athlete = await AthleteAsync();
            await db.SaveResultAsync(Result(athlete.Id));
            await using var c = new SqliteConnection($"Data Source={db.DatabasePath};Pooling=False");
            await c.OpenAsync(TestContext.CancellationToken);
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "SELECT datetime(created_at),datetime(updated_at) FROM athletes UNION ALL SELECT datetime(created_at),datetime(created_at) FROM results";
            await using var reader = await cmd.ExecuteReaderAsync(TestContext.CancellationToken);
            var rows = 0;
            while (await reader.ReadAsync(TestContext.CancellationToken))
            {
                Assert.IsFalse(reader.IsDBNull(0));
                Assert.IsFalse(reader.IsDBNull(1));
                rows++;
            }

            Assert.AreEqual(2, rows);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = previous;
        }
    }

    [TestMethod]
    public async Task UpsertAthletePreservesChildrenAndOptionalFieldCanBeCleared()
    {
        var a = await AthleteAsync();
        a.ClubName = "Club";
        await db.SaveAthleteAsync(a);
        var r = await db.SaveResultAsync(Result(a.Id));
        a.ClubName = null;
        a.FirstName = "Changed";
        await db.SaveAthleteAsync(a);
        Assert.IsNull((await db.GetAthletesAsync()).Single().ClubName);
        Assert.AreEqual(r.Id, (await db.GetResultsAsync()).Single().Id);
    }

    [TestMethod]
    [DataRow(2013, 2012)]
    [DataRow(2012, 2013)]
    public async Task BirthYearCorrectionRecalculatesWindEligibilityInBothDirections(int originalYear, int correctedYear)
    {
        var athlete = await AthleteAsync(birthYear: originalYear);
        var windy = await db.SaveResultAsync(Result(athlete.Id, 12) with { Wind = 3 });
        var legal = await db.SaveResultAsync(Result(athlete.Id, 13) with { Wind = 2 });
        var before = await db.GetResultsAsync(athlete.Id);
        Assert.AreEqual(originalYear == 2013, before.Single(r => r.Id == windy.Id).IsPersonalBest);
        Assert.AreEqual(originalYear == 2013, before.Single(r => r.Id == windy.Id).IsSeasonBest);
        Assert.AreEqual(originalYear == 2012, before.Single(r => r.Id == legal.Id).IsPersonalBest);
        Assert.AreEqual(originalYear == 2012, before.Single(r => r.Id == legal.Id).IsSeasonBest);

        await db.SaveAthleteAsync(athlete with { BirthYear = correctedYear });

        var after = await db.GetResultsAsync(athlete.Id);
        Assert.AreEqual(correctedYear, (await db.GetAthletesAsync()).Single().BirthYear);
        Assert.AreEqual(correctedYear == 2013, after.Single(r => r.Id == windy.Id).IsPersonalBest);
        Assert.AreEqual(correctedYear == 2013, after.Single(r => r.Id == windy.Id).IsSeasonBest);
        Assert.AreEqual(correctedYear == 2012, after.Single(r => r.Id == legal.Id).IsPersonalBest);
        Assert.AreEqual(correctedYear == 2012, after.Single(r => r.Id == legal.Id).IsSeasonBest);
    }

    [TestMethod]
    public async Task BirthYearCorrectionUsesEachResultsSeason()
    {
        var athlete = await AthleteAsync(birthYear: 2013);
        var previousWindy = await db.SaveResultAsync(Result(athlete.Id, 12) with { Date = "2025-07-01", Wind = 3 });
        await db.SaveResultAsync(Result(athlete.Id, 13) with { Date = "2025-07-01", Wind = 2 });
        var laterWindy = await db.SaveResultAsync(Result(athlete.Id, 11) with { Wind = 3 });
        var laterLegal = await db.SaveResultAsync(Result(athlete.Id, 14) with { Wind = 2 });
        Assert.AreEqual(laterWindy.Id, (await db.GetResultsAsync(athlete.Id)).Single(r => r.IsPersonalBest).Id);

        await db.SaveAthleteAsync(athlete with { BirthYear = 2012 });

        var after = await db.GetResultsAsync(athlete.Id);
        Assert.AreEqual(previousWindy.Id, after.Single(r => r.IsPersonalBest).Id);
        Assert.AreSequenceEqual(new[] { previousWindy.Id, laterLegal.Id }, after.Where(r => r.IsSeasonBest).Select(r => r.Id).ToArray());
    }

    [TestMethod]
    public async Task BirthYearCorrectionPreservesOtherAthletesHistoricalFlags()
    {
        var athlete = await AthleteAsync(birthYear: 2013);
        var other = await AthleteAsync("Other");
        var windy = await db.SaveResultAsync(Result(athlete.Id) with { Wind = 3 });
        var historical = await db.SaveResultAsync(Result(other.Id) with { Wind = 3 });
        await TestData.SqlAsync(db.DatabasePath, $"UPDATE results SET is_personal_best=1,is_season_best=1 WHERE id={historical.Id}", TestContext.CancellationToken);

        var before = await db.GetResultsAsync(other.Id);
        await db.SaveAthleteAsync(athlete with { BirthYear = 2012 });

        Assert.AreSequenceEqual(before, await db.GetResultsAsync(other.Id));
        var after = (await db.GetResultsAsync(athlete.Id)).Single();
        Assert.AreEqual(windy.Id, after.Id);
        Assert.IsFalse(after.IsPersonalBest);
        Assert.IsFalse(after.IsSeasonBest);
    }

    [TestMethod]
    public async Task OnlyChangesRaiseJournalChanged()
    {
        int raised = 0;
        db.JournalChanged += () => raised++;
        await db.ExportAsync();
        Assert.AreEqual(0, raised, "Export only reads.");
        await AthleteAsync();
        Assert.AreEqual(1, raised);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task AthleteCreationOrProfileEditDoesNotRecalculateRecords(bool create)
    {
        var athlete = await AthleteAsync();
        await db.SaveResultAsync(Result(athlete.Id));
        await TestData.SqlAsync(db.DatabasePath, """
            UPDATE results SET is_personal_best=0,is_season_best=0;
            CREATE TRIGGER reject_record_update BEFORE UPDATE OF is_personal_best,is_season_best ON results
            BEGIN SELECT RAISE(ABORT, 'Unexpected record recalculation'); END;
            """, TestContext.CancellationToken);

        var before = await db.GetResultsAsync();
        var edited = athlete with { Id = create ? 0 : athlete.Id, FirstName = "Changed", LastName = "Updated", ClubName = "Club", Gender = "T", PhotoPath = "photos/profile.jpg" };
        await db.SaveAthleteAsync(edited);

        // The update trigger stamps the current second, which may differ from the value held here.
        var saved = (await db.GetAthletesAsync()).Single(a => a.Id == edited.Id);
        Assert.AreEqual(edited with { UpdatedAt = saved.UpdatedAt }, saved);
        Assert.AreSequenceEqual(before, await db.GetResultsAsync());
    }

    [TestMethod]
    public async Task BirthYearCorrectionIncludesCombinedChildrenAndPreservesUnrelatedData()
    {
        var athlete = await AthleteAsync(birthYear: 2013);
        var parent = Result(athlete.Id, 500) with { DisciplineId = 31, SubResults = """[{"disciplineId":3,"value":12,"points":500}]""" };
        var child = Result(athlete.Id) with { Wind = 3, IsNationalRecord = true, Notes = "Retained", CompetitionLevel = "muu", CustomLevelName = "Fixture level", Location = "Fixture venue" };
        await db.SaveCombinedResultAsync(parent, [child]);
        var legal = await db.SaveResultAsync(Result(athlete.Id, 13) with { Wind = 2 });
        var historicalGoal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 13, Status = "active" });
        // Retain a historical active goal to verify that birth-year edits do not evaluate goals.
        await TestData.SqlAsync(db.DatabasePath, $"UPDATE goals SET status='active',achieved_at=NULL WHERE id={historicalGoal.Id}", TestContext.CancellationToken);

        var medal = (await db.GetMedalsAsync()).Single(m => m.ResultId == child.Id);
        await db.SaveMedalAsync(medal with { Type = "bronze", CompetitionName = "Historical medal label" });
        await db.SavePhotoAsync(new() { EntityType = "results", EntityId = child.Id, FilePath = "photos/fixture.jpg", OriginalName = "fixture.jpg" });
        var before = await db.GetResultsAsync();
        var goals = await db.GetGoalsAsync();
        var medals = await db.GetMedalsAsync();
        var photos = await db.GetPhotosAsync();
        Assert.AreEqual("active", goals.Single().Status);
        Assert.IsNull(goals.Single().AchievedAt);
        Assert.IsTrue(before.Single(r => r.Id == child.Id).IsPersonalBest);

        await db.SaveAthleteAsync(athlete with { BirthYear = 2012 });

        var after = await db.GetResultsAsync();
        Assert.IsFalse(after.Single(r => r.Id == child.Id).IsPersonalBest);
        Assert.IsFalse(after.Single(r => r.Id == child.Id).IsSeasonBest);
        Assert.IsTrue(after.Single(r => r.Id == legal.Id).IsPersonalBest);
        Assert.IsTrue(after.Single(r => r.Id == legal.Id).IsSeasonBest);
        Assert.AreSequenceEqual(
            before.Select(r => r with { IsPersonalBest = false, IsSeasonBest = false }).ToArray(),
            after.Select(r => r with { IsPersonalBest = false, IsSeasonBest = false }).ToArray());
        Assert.AreSequenceEqual(goals, await db.GetGoalsAsync());
        Assert.AreSequenceEqual(medals, await db.GetMedalsAsync());
        Assert.AreSequenceEqual(photos, await db.GetPhotosAsync());
    }

    [TestMethod]
    public async Task BirthYearCorrectionPreservesEquipmentGroupsNullGroupsAndTieOrder()
    {
        var athlete = await AthleteAsync(birthYear: 2013);
        var unweighted = await db.SaveResultAsync(Result(athlete.Id, 9) with { DisciplineId = 26 });
        var light = await db.SaveResultAsync(Result(athlete.Id, 8) with { DisciplineId = 26, EquipmentWeight = 2 });
        var heavy = await db.SaveResultAsync(Result(athlete.Id, 7) with { DisciplineId = 26, EquipmentWeight = 3 });
        var unclassified = await db.SaveResultAsync(Result(athlete.Id, 13) with { DisciplineId = 16 });
        var lowHurdles = Result(athlete.Id, 13) with { DisciplineId = 16, HurdleHeight = 60, Wind = 2, HurdleSpacing = 7 };
        await db.SaveResultAsync(lowHurdles with { Date = "2026-07-02" });
        var earliest = await db.SaveResultAsync(lowHurdles with { });
        var wider = await db.SaveResultAsync(lowHurdles with { HurdleSpacing = 8 });
        await db.SaveResultAsync(lowHurdles with { Value = 12, Wind = 3 });
        var highHurdles = await db.SaveResultAsync(lowHurdles with { Value = 14, HurdleHeight = 76 });

        await db.SaveAthleteAsync(athlete with { BirthYear = 2012 });

        var after = await db.GetResultsAsync(athlete.Id);
        long[] expected = [unweighted.Id, light.Id, heavy.Id, unclassified.Id, earliest.Id, wider.Id, highHurdles.Id];
        Assert.AreSequenceEqual(expected, after.Where(r => r.IsPersonalBest).Select(r => r.Id).ToArray());
        Assert.AreSequenceEqual(expected, after.Where(r => r.IsSeasonBest).Select(r => r.Id).ToArray());
    }

    [TestMethod]
    public async Task BirthYearCorrectionRollsBackAthleteAndEarlierRecordUpdatesOnFailure()
    {
        var athlete = await AthleteAsync(birthYear: 2013);
        var windy = await db.SaveResultAsync(Result(athlete.Id) with { Wind = 3 });
        var legal = await db.SaveResultAsync(Result(athlete.Id, 13) with { Wind = 2 });
        var before = await ResultDataSnapshotAsync();
        await TestData.SqlAsync(db.DatabasePath, $"""
            CREATE TRIGGER fail_record_recalculation BEFORE UPDATE OF is_personal_best,is_season_best ON results
            WHEN NEW.id={legal.Id}
                AND (SELECT birth_year FROM athletes WHERE id={athlete.Id})=2012
                AND (SELECT is_personal_best FROM results WHERE id={windy.Id})=0
                AND (SELECT is_season_best FROM results WHERE id={windy.Id})=0
            BEGIN SELECT RAISE(ABORT, 'Synthetic record recalculation failure'); END;
            """, TestContext.CancellationToken);

        var error = await Assert.ThrowsExactlyAsync<SqliteException>(() => db.SaveAthleteAsync(athlete with { BirthYear = 2012 }));

        Assert.Contains("Synthetic record recalculation failure", error.Message);
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task ResultChangeRecalculatesBothOldAndNewAthleteGroups()
    {
        var a = await AthleteAsync();
        var b = await AthleteAsync("Other");
        var fast = await db.SaveResultAsync(Result(a.Id, 11));
        await db.SaveResultAsync(Result(a.Id, 12));
        fast.AthleteId = b.Id;
        await db.SaveResultAsync(fast);
        Assert.IsTrue((await db.GetResultsAsync(a.Id)).Single().IsPersonalBest);
        Assert.IsTrue((await db.GetResultsAsync(b.Id)).Single().IsPersonalBest);
    }

    [TestMethod]
    public async Task ResultMedalUpdatePreservesMedalIdentity()
    {
        var a = await AthleteAsync();
        var r = await db.SaveResultAsync(Result(a.Id));
        var medal = (await db.GetMedalsAsync()).Single();
        r.Placement = 2;
        await db.SaveResultAsync(r);
        var updated = (await db.GetMedalsAsync()).Single();
        Assert.AreEqual(medal.Id, updated.Id);
        Assert.AreEqual("silver", updated.Type);
        Assert.AreEqual(medal with { Type = "silver" }, updated);
    }

    [TestMethod]
    [DataRow("valid")]
    [DataRow(null)]
    public async Task RepeatedUnchangedResultSavesPreserveSingleLinkedMedal(string? status)
    {
        var athlete = await AthleteAsync();
        var result = await db.SaveResultAsync(Result(athlete.Id) with { Status = status });
        var medal = (await db.GetMedalsAsync()).Single();

        for (int i = 0; i < 3; i++)
        {
            await db.SaveResultAsync(result with { });
            Assert.AreEqual(medal, (await db.GetMedalsAsync()).Single());
            Assert.AreEqual(result, (await db.GetResultsAsync()).Single());
        }
    }

    [TestMethod]
    public async Task ResultDeletionPreservesStandaloneMedalHistoryAndClearsOwnedPhotos()
    {
        var a = await AthleteAsync();
        var r = await db.SaveResultAsync(Result(a.Id));
        var medal = (await db.GetMedalsAsync()).Single();
        await db.SavePhotoAsync(new() { EntityType = "results", EntityId = r.Id, FilePath = "photos/a.jpg", OriginalName = "a.jpg" });
        await db.DeleteResultAsync(r.Id);
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsEmpty(await db.GetPhotosAsync());
        Assert.IsNull((await db.GetMedalsAsync()).Single().ResultId);
        Assert.AreEqual(medal with { ResultId = null }, (await db.GetMedalsAsync()).Single());
    }

    [TestMethod]
    public async Task ReassignmentNeverPartiallyMovesOrRecreatesMissingPhotos()
    {
        var athlete = await AthleteAsync();
        var competition = await db.SaveCompetitionAsync(new() { Name = "Fixture", Date = "2026-07-01" });
        var photo = await db.SavePhotoAsync(new() { EntityType = "athletes", EntityId = athlete.Id, FilePath = "photos/a.jpg", OriginalName = "a.jpg" });
        var other = await db.SavePhotoAsync(photo with { Id = 0, FilePath = "photos/b.jpg" });
        var before = await db.GetPhotosAsync();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ReassignPhotosAsync([photo.Id, 999], "competitions", competition.Id));
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ReassignPhotosAsync([photo.Id, other.Id], "competitions", 999));
        Assert.AreSequenceEqual(before, await db.GetPhotosAsync());
        await db.ReassignPhotosAsync([photo.Id, other.Id], "competitions", competition.Id);
        Assert.AreSequenceEqual(before.Select(p => p with { EntityType = "competitions", EntityId = competition.Id }), await db.GetPhotosAsync());
    }

    [TestMethod]
    [DataRow("goals")]
    [DataRow("competitions")]
    [DataRow("photos")]
    public async Task BulkDeleteIsAtomicAndOnlySignalsOnce(string table)
    {
        var athlete = await AthleteAsync();
        for (int i = 0; i < 2; i++)
        {
            await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
            var competition = await db.SaveCompetitionAsync(new() { Name = "Fixture", Date = "2026-07-01" }, [new() { AthleteId = athlete.Id }]);
            await db.SavePhotoAsync(new() { EntityType = "competitions", EntityId = competition.Id, FilePath = $"photos/{i}.jpg", OriginalName = "test.jpg" });
        }
        Task Delete() => table switch
        {
            "competitions" => db.DeleteCompetitionsAsync([1, 2]),
            "goals" => db.DeleteGoalsAsync([1, 2]),
            _ => db.DeletePhotosAsync([1, 2])
        };
        var signals = 0;
        db.JournalChanged += () => signals++;
        await TestData.SqlAsync(db.DatabasePath, $"CREATE TRIGGER stop_delete BEFORE DELETE ON {table} WHEN OLD.id=2 BEGIN SELECT RAISE(ABORT,'stop'); END;", TestContext.CancellationToken);
        await Assert.ThrowsExactlyAsync<SqliteException>(Delete);
        Assert.AreEqual(0, signals);
        Assert.HasCount(2, await db.GetGoalsAsync(athlete.Id));
        Assert.HasCount(2, await db.GetParticipantsAsync());
        Assert.HasCount(2, await db.GetPhotosAsync());

        await TestData.SqlAsync(db.DatabasePath, "DROP TRIGGER stop_delete", TestContext.CancellationToken);
        await Delete();
        Assert.AreEqual(1, signals);
        Assert.HasCount(table == "goals" ? 0 : 2, await db.GetGoalsAsync());
        Assert.HasCount(table == "competitions" ? 0 : 2, await db.GetCompetitionsAsync());
        Assert.HasCount(table == "competitions" ? 0 : 1, await db.GetParticipantsAsync(1));
        Assert.HasCount(table == "goals" ? 2 : 0, await db.GetPhotosAsync());
    }

    [TestMethod]
    public async Task CompetitionParticipantBatchRollsBackWhenOneParticipantIsInvalid()
    {
        var a = await AthleteAsync();
        var c = await db.SaveCompetitionAsync(new() { Name = "Original", Date = "2026-07-01" }, [new() { AthleteId = a.Id }]);
        c.Name = "Changed";
        await Assert.ThrowsAsync<SqliteException>(() => db.SaveCompetitionAsync(c, [new() { AthleteId = 999999 }]));

        Assert.AreEqual("Original", (await db.GetCompetitionsAsync()).Single().Name);
        Assert.AreEqual(a.Id, (await db.GetParticipantsAsync(c.Id)).Single().AthleteId);
    }

    [TestMethod]
    public async Task SavingCompetitionKeepsTheRowsOfUnchangedParticipants()
    {
        var kept = await AthleteAsync();
        var removed = await AthleteAsync();
        var added = await AthleteAsync();
        var c = await db.SaveCompetitionAsync(new() { Name = "Fixture", Date = "2026-07-01" }, [new() { AthleteId = removed.Id }, new() { AthleteId = kept.Id }]);
        var original = (await db.GetParticipantsAsync(c.Id)).Single(p => p.AthleteId == kept.Id);

        await db.SaveCompetitionAsync(c, [new() { AthleteId = added.Id }, new() { AthleteId = kept.Id, DisciplinesPlanned = [1] }]);

        var saved = await db.GetParticipantsAsync(c.Id);
        Assert.AreSequenceEqual(new[] { kept.Id, added.Id }, saved.Select(p => p.AthleteId).ToArray());
        Assert.AreEqual(original.Id, saved[0].Id);
        Assert.AreSequenceEqual(new long[] { 1 }, saved[0].DisciplinesPlanned!);
    }

    [TestMethod]
    public async Task CombinedSaveRollsBackAllWritesOnInvalidChild()
    {
        var a = await AthleteAsync();
        var parent = Result(a.Id);
        parent.DisciplineId = 31;
        await Assert.ThrowsAsync<InvalidDataException>(() => db.SaveCombinedResultAsync(parent, [Result(999999)]));

        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsEmpty(await db.GetMedalsAsync());
    }

    [TestMethod]
    public async Task CombinedParentCycleIsRejected()
    {
        var a = await AthleteAsync();
        var parent = await db.SaveResultAsync(Result(a.Id));
        var child = Result(a.Id);
        child.CombinedEventId = parent.Id;
        await db.SaveResultAsync(child);
        parent.CombinedEventId = child.Id;
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(parent));
        Assert.IsNull((await db.GetResultsAsync()).Single(r => r.Id == parent.Id).CombinedEventId);
    }

    [TestMethod]
    public async Task MovingCombinedParentToAnotherAthleteRejectsWithoutChangingRows()
    {
        var a = await AthleteAsync();
        var b = await AthleteAsync("Other");
        var parent = await db.SaveResultAsync(Result(a.Id) with { DisciplineId = 31 });
        var child = await db.SaveResultAsync(Result(a.Id) with { CombinedEventId = parent.Id });
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(parent with { AthleteId = b.Id }));
        var rows = await db.GetResultsAsync();
        Assert.AreEqual(a.Id, rows.Single(r => r.Id == parent.Id).AthleteId);
        Assert.AreEqual(a.Id, rows.Single(r => r.Id == child.Id).AthleteId);
        Assert.AreEqual(parent.Id, rows.Single(r => r.Id == child.Id).CombinedEventId);
        await db.DeleteAthleteAsync(b.Id);
        Assert.HasCount(2, await db.GetResultsAsync(a.Id));
    }

    [TestMethod]
    public async Task StandaloneResultCanStillBeEditedAndDeleted()
    {
        var athlete = await AthleteAsync();
        var original = await db.SaveResultAsync(Result(athlete.Id));
        await db.SaveResultAsync(original with { Value = 11, Notes = "Updated" });
        var saved = (await db.GetResultsAsync()).Single();
        Assert.AreEqual(11d, saved.Value);
        Assert.AreEqual("Updated", saved.Notes);
        await db.DeleteResultAsync(saved.Id);
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsNull((await db.GetMedalsAsync()).Single().ResultId);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OrdinarySaveRejectsCombinedParentEvenWhenDisciplineAndBreakdownAreCleared(bool disguiseParent)
    {
        var (parent, _, _) = await CombinedFamilyAsync();
        var before = await ResultDataSnapshotAsync();
        var edited = parent with { Value = 600, Placement = 3, Notes = "Changed" };
        if (disguiseParent)
        {
            edited.DisciplineId = 3;
            edited.SubResults = null;
        }

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(edited));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    [DataRow(31)]
    [DataRow(63)]
    public async Task OrdinarySaveCannotConvertExistingResultIntoCombinedEvent(int disciplineId)
    {
        var athlete = await AthleteAsync();
        var original = await db.SaveResultAsync(Result(athlete.Id));
        var before = await ResultDataSnapshotAsync();

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(original with
        {
            DisciplineId = disciplineId,
            Value = 900,
            Notes = "Unsupported ordinary-editor conversion"
        }));

        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task OrdinarySaveRejectsCombinedChildIncludingDetachment(bool detach)
    {
        var (_, child, _) = await CombinedFamilyAsync();
        var before = await ResultDataSnapshotAsync();
        var edited = child with { Value = 8, Placement = 1, Notes = "Changed" };
        if (detach)
        {
            edited.CombinedEventId = null;
            edited.DisciplineId = 16;
        }

        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(edited));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    [DataRow(31, null)]
    [DataRow(31, "[]")]
    [DataRow(3, "[]")]
    [DataRow(3, "unreadable historical breakdown")]
    public async Task OrdinarySaveProtectsChildlessParentByStoredDisciplineOrBreakdown(int disciplineId, string? breakdown)
    {
        var athlete = await AthleteAsync();
        var parent = await db.SaveCombinedResultAsync(Result(athlete.Id, 300) with { DisciplineId = disciplineId, SubResults = breakdown }, []);
        var before = await ResultDataSnapshotAsync();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(parent with
        {
            DisciplineId = 3,
            SubResults = null,
            Value = 11,
            Placement = 2
        }));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task OrdinarySaveProtectsParentIdentifiedOnlyByExistingChildren()
    {
        var athlete = await AthleteAsync();
        var parent = await db.SaveCombinedResultAsync(Result(athlete.Id), [Result(athlete.Id, 13)]);
        var before = await ResultDataSnapshotAsync();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.SaveResultAsync(parent with { Value = 11 }));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task BulkDeletionAcceptsGrandchildCoveredBySelectedRoot()
    {
        var (parent, first, second) = await CombinedFamilyAsync();
        await TestData.SqlAsync(db.DatabasePath, $"UPDATE results SET combined_event_id={first.Id} WHERE id={second.Id}", TestContext.CancellationToken);
        await db.DeleteResultsAsync([second.Id, parent.Id]);
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsEmpty(await db.GetPhotosAsync());
    }

    [TestMethod]
    public async Task DirectChildDeletionRejectsWithoutChangingFamilyOrRelatedData()
    {
        var (_, child, _) = await CombinedFamilyAsync();
        var before = await ResultDataSnapshotAsync();
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.DeleteResultAsync(child.Id));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task ParentDeletionRemovesFamilyAndPhotosButRetainsMedalHistory()
    {
        var (parent, _, _) = await CombinedFamilyAsync();
        var medals = await db.GetMedalsAsync();
        var goals = await db.GetGoalsAsync();
        await db.DeleteResultAsync(parent.Id);
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsEmpty(await db.GetPhotosAsync());
        Assert.AreSequenceEqual(medals.Select(m => m with { ResultId = null }).ToArray(), (await db.GetMedalsAsync()).ToArray());
        Assert.AreSequenceEqual(goals, await db.GetGoalsAsync());
        Assert.HasCount(1, await db.GetAthletesAsync());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BulkDeletionAcceptsParentWithChildrenAndStandaloneRegardlessOfSelectionOrder(bool childrenFirst)
    {
        var (parent, first, second) = await CombinedFamilyAsync();
        var standalone = await db.SaveResultAsync(Result(parent.AthleteId, 14));
        var medals = await db.GetMedalsAsync();
        long[] selection = childrenFirst ? [first.Id, second.Id, parent.Id, parent.Id, standalone.Id] : [standalone.Id, parent.Id, first.Id, second.Id, parent.Id];
        await db.DeleteResultsAsync(selection);
        Assert.IsEmpty(await db.GetResultsAsync());
        Assert.IsEmpty(await db.GetPhotosAsync());
        Assert.AreSequenceEqual(medals.Select(m => m with { ResultId = null }).ToArray(), (await db.GetMedalsAsync()).ToArray());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task BulkDeletionRejectsUnsupportedChildBeforeDeletingAnySelectedRows(bool childFirst)
    {
        var (_, child, _) = await CombinedFamilyAsync();
        var (otherParent, otherChild, _) = await CombinedFamilyAsync();
        var standalone = await db.SaveResultAsync(Result(otherParent.AthleteId, 14));
        var before = await ResultDataSnapshotAsync();
        long[] selection = childFirst ? [child.Id, standalone.Id, otherParent.Id, otherChild.Id] : [standalone.Id, otherParent.Id, otherChild.Id, child.Id];
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.DeleteResultsAsync(selection));
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task TransactionalFamilySaveCanStillUpdateParentAndRemoveChild()
    {
        var (parent, first, second) = await CombinedFamilyAsync();
        const string breakdown = """[{"disciplineId":3,"value":11,"points":150}]""";
        var removedMedal = (await db.GetMedalsAsync()).Single(m => m.ResultId == second.Id);
        await db.SaveCombinedResultAsync(parent with { Value = 150, SubResults = breakdown }, [first with { Value = 11 }]);
        var rows = await db.GetResultsAsync();
        Assert.HasCount(2, rows);
        Assert.AreEqual(150d, rows.Single(r => r.Id == parent.Id).Value);
        Assert.AreEqual(breakdown, rows.Single(r => r.Id == parent.Id).SubResults);
        Assert.AreEqual(11d, rows.Single(r => r.Id == first.Id).Value);
        Assert.AreEqual(parent.Id, rows.Single(r => r.Id == first.Id).CombinedEventId);
        Assert.DoesNotContain(p => p.EntityId == second.Id, await db.GetPhotosAsync());
        Assert.AreEqual(removedMedal with { ResultId = null }, (await db.GetMedalsAsync()).Single(m => m.Id == removedMedal.Id));
    }

    private async Task<(Result Parent, Result First, Result Second)> CombinedFamilyAsync()
    {
        var athlete = await AthleteAsync();
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 31, TargetValue = 500, Status = "active" });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        var parent = Result(athlete.Id, 300) with
        {
            DisciplineId = 31,
            SubResults = """[{"disciplineId":3,"value":12,"points":100},{"disciplineId":2,"value":13,"points":200}]"""
        };
        var first = Result(athlete.Id) with { Placement = 2 };
        var second = Result(athlete.Id, 13) with { DisciplineId = 2, Placement = 3 };
        await db.SaveCombinedResultAsync(parent, [first, second]);
        foreach (var row in new[] { parent, first, second })
        {
            await db.SavePhotoAsync(new() { EntityType = "results", EntityId = row.Id, FilePath = $"photos/{row.Id}.jpg", OriginalName = "fixture.jpg" });
        }

        var saved = await db.GetResultsAsync(athlete.Id);
        return (saved.Single(r => r.Id == parent.Id), saved.Single(r => r.Id == first.Id), saved.Single(r => r.Id == second.Id));
    }

    private async Task<string> ResultDataSnapshotAsync()
    {
        var data = await db.ExportAsync();
        return JsonSerializer.Serialize(new { data.Athletes, data.Results, data.Competitions, data.Goals, data.Medals, Photos = await db.GetPhotosAsync() });
    }

    [TestMethod]
    public async Task ImportRollsBackEarlierUpsertsOnUnresolvedDiscipline()
    {
        var a = await AthleteAsync();
        var data = await db.ExportAsync();
        data.Athletes[0].FirstName = "Changed";
        data.Results.Add(Result(a.Id) with { Id = 88, DisciplineId = 999999 });
        await Assert.ThrowsExactlyAsync<InvalidDataException>(() => db.ImportAsync(data));
        Assert.AreEqual("Test", (await db.GetAthletesAsync()).Single().FirstName);
        Assert.IsEmpty(await db.GetResultsAsync());
    }

    [TestMethod]
    public async Task UnrelatedHistoricalFlagsRemainUnchangedWhenSavingAnotherGroup()
    {
        var a = await AthleteAsync();
        var b = await AthleteAsync("Other");
        var old = await db.SaveResultAsync(Result(a.Id));
        await TestData.SqlAsync(db.DatabasePath, $"UPDATE results SET is_personal_best=0,is_season_best=0 WHERE id={old.Id}", TestContext.CancellationToken);

        await db.SaveResultAsync(Result(b.Id));
        var historical = (await db.GetResultsAsync(a.Id)).Single();
        Assert.IsFalse(historical.IsPersonalBest);
        Assert.IsFalse(historical.IsSeasonBest);
    }

    [TestMethod]
    [DataRow(3, 11d, 12d)]
    [DataRow(3, 12d, 12d)]
    [DataRow(22, 550d, 500d)]
    [DataRow(22, 500d, 500d)]
    public async Task GoalCreationAchievesExistingResultInBothDirectionsIncludingEquality(int disciplineId, double resultValue, double target)
    {
        var athlete = await AthleteAsync();
        var result = await db.SaveResultAsync(Result(athlete.Id, resultValue) with { DisciplineId = disciplineId, Date = "2024-07-01" });

        var goal = await db.SaveGoalAsync(new()
        {
            AthleteId = athlete.Id,
            DisciplineId = disciplineId,
            TargetValue = target,
            TargetDate = "2023-01-01",
            Status = "active",
            CreatedAt = "2026-10-28 12:00:00"
        });

        Assert.AreEqual("achieved", goal.Status);
        Assert.AreEqual(result.Date, goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow(3, 11d, 12d, 13d)]
    [DataRow(22, 550d, 500d, 450d)]
    public async Task GoalCreationUsesEarliestQualifyingDateRatherThanBestValueOrInsertionOrder(int disciplineId, double better, double target, double worse)
    {
        var athlete = await AthleteAsync();
        await db.SaveResultAsync(Result(athlete.Id, better) with { DisciplineId = disciplineId, Date = "2026-07-03" });
        await db.SaveResultAsync(Result(athlete.Id, worse) with { DisciplineId = disciplineId, Date = "2023-07-01" });
        await db.SaveResultAsync(Result(athlete.Id, target) with { DisciplineId = disciplineId, Date = "2024-07-01" });
        await db.SaveResultAsync(Result(athlete.Id, better) with { DisciplineId = disciplineId, Date = "2022-07-01", Status = "dq" });

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = disciplineId, TargetValue = target, Status = "active" });

        Assert.AreEqual("achieved", goal.Status);
        Assert.AreEqual("2024-07-01", goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow(3, null, 12d)]
    [DataRow(3, 13d, 12d)]
    [DataRow(22, 450d, 500d)]
    public async Task GoalCreationStaysActiveWithoutQualifyingResults(int disciplineId, double? resultValue, double target)
    {
        var athlete = await AthleteAsync();
        if (resultValue.HasValue)
        {
            await db.SaveResultAsync(Result(athlete.Id, resultValue.Value) with { DisciplineId = disciplineId });
        }

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = disciplineId, TargetValue = target, Status = "active" });

        Assert.AreEqual("active", goal.Status);
        Assert.IsNull(goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow("nm")]
    [DataRow("dns")]
    [DataRow("dnf")]
    [DataRow("dq")]
    public async Task GoalCreationIgnoresInvalidResultStatuses(string status)
    {
        var athlete = await AthleteAsync();
        await db.SaveResultAsync(Result(athlete.Id, 11) with { Status = status });

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "active" });

        Assert.AreEqual("active", goal.Status);
        Assert.IsNull(goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task GoalCreationRequiresMatchingAthleteAndDiscipline(bool otherAthlete)
    {
        var athlete = await AthleteAsync();
        var other = await AthleteAsync("Other");
        await db.SaveResultAsync(Result(otherAthlete ? other.Id : athlete.Id, 11) with { DisciplineId = otherAthlete ? 3 : 2 });

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "active" });

        Assert.AreEqual("active", goal.Status);
        Assert.IsNull(goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow(3, "valid", "competition", 11d, 12d)]
    [DataRow(3, null, "competition", 11d, 12d)]
    [DataRow(3, "valid", "training", 11d, 12d)]
    [DataRow(3, null, "training", 11d, 12d)]
    [DataRow(16, null, "training", 11d, 12d)]
    [DataRow(26, null, "training", 8d, 7d)]
    public async Task GoalCreationPreservesValidNullTrainingWindAndEquipmentSemantics(int disciplineId, string? status, string type, double resultValue, double target)
    {
        var athlete = await AthleteAsync();
        var result = await db.SaveResultAsync(Result(athlete.Id, resultValue) with
        {
            DisciplineId = disciplineId,
            Status = status,
            Type = type,
            Wind = 3,
            EquipmentWeight = disciplineId == 26 ? 3 : null,
            HurdleHeight = disciplineId == 16 ? 76 : null,
            HurdleSpacing = disciplineId == 16 ? 8 : null
        });

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = disciplineId, TargetValue = target, Status = "active" });

        Assert.AreEqual("achieved", goal.Status);
        Assert.AreEqual(result.Date, goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    [DataRow("achieved", "2020-02-01", 11d)]
    [DataRow("achieved", "2020-02-01", 13d)]
    [DataRow("abandoned", null, 11d)]
    [DataRow("abandoned", null, 13d)]
    public async Task GoalSavePreservesAchievedAndAbandonedStates(string status, string? achievedAt, double resultValue)
    {
        var athlete = await AthleteAsync();
        await db.SaveResultAsync(Result(athlete.Id, resultValue));

        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = status, AchievedAt = achievedAt });

        Assert.AreEqual(status, goal.Status);
        Assert.AreEqual(achievedAt, goal.AchievedAt);
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
        Assert.AreEqual(goal, await db.SaveGoalAsync(goal));
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
    }

    [TestMethod]
    public async Task GoalCreationPreservesOtherGoalsRecordsMedalsAndAthletes()
    {
        var athlete = await AthleteAsync();
        var other = await AthleteAsync("Other");
        await db.SaveResultAsync(Result(athlete.Id, 11));
        await db.SaveResultAsync(Result(other.Id, 11));
        await db.SaveResultAsync(Result(athlete.Id, 8) with { DisciplineId = 26, EquipmentWeight = 3 });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        await db.SaveGoalAsync(new() { AthleteId = other.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 26, TargetValue = 9, Status = "active" });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "achieved", AchievedAt = "2020-02-01" });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "abandoned" });
        await TestData.SqlAsync(db.DatabasePath, """
            UPDATE goals SET target_value=CASE discipline_id WHEN 26 THEN 7 ELSE 12 END WHERE status='active';
            UPDATE results SET is_personal_best=0,is_season_best=0;
            """, TestContext.CancellationToken);

        var before = await db.ExportAsync();
        var goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "active" });
        var after = await db.ExportAsync();

        Assert.AreEqual("achieved", goal.Status);
        Assert.AreEqual("2026-07-01", goal.AchievedAt);
        Assert.AreEqual(goal, after.Goals.Single(g => g.Id == goal.Id));
        Assert.AreSequenceEqual(before.Goals.ToArray(), after.Goals.Where(g => g.Id != goal.Id).ToArray());
        Assert.AreSequenceEqual(before.Results, after.Results);
        Assert.AreSequenceEqual(before.Medals, after.Medals);
        Assert.AreSequenceEqual(before.Athletes, after.Athletes);
        Assert.AreSequenceEqual(before.Competitions, after.Competitions);
    }

    [TestMethod]
    public async Task GoalCreationRollsBackInsertionWhenAchievementUpdateFails()
    {
        var athlete = await AthleteAsync();
        await db.SaveResultAsync(Result(athlete.Id, 11));
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        var before = await ResultDataSnapshotAsync();
        await TestData.SqlAsync(db.DatabasePath, """
            CREATE TRIGGER fail_goal_achievement BEFORE UPDATE OF status,achieved_at ON goals
            WHEN OLD.status='active' AND NEW.status='achieved'
            BEGIN SELECT RAISE(ABORT, 'Synthetic goal achievement failure'); END;
            """, TestContext.CancellationToken);

        var error = await Assert.ThrowsExactlyAsync<SqliteException>(() => db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "active" }));

        Assert.Contains("Synthetic goal achievement failure", error.Message);
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task GoalDeadlineDoesNotPreventQualifyingSavedResultAchievement()
    {
        var a = await AthleteAsync();
        await db.SaveGoalAsync(new() { AthleteId = a.Id, DisciplineId = 3, TargetValue = 12, TargetDate = "2025-01-01", Status = "active" });
        await db.SaveResultAsync(Result(a.Id, 11));
        Assert.AreEqual("achieved", (await db.GetGoalsAsync()).Single().Status);
    }

    [TestMethod]
    [DataRow(4, "competition", "valid")]
    [DataRow(1, "training", "valid")]
    [DataRow(1, "competition", "dq")]
    public async Task LosingAndRegainingMedalEligibilityOnlyChangesLinkedMedals(int placement, string type, string status)
    {
        var a = await AthleteAsync();
        var r = await db.SaveResultAsync(Result(a.Id));
        var medal = (await db.GetMedalsAsync()).Single();
        await db.SaveResultAsync(Result(a.Id));
        await db.SaveMedalAsync(medal with { Id = 0, ResultId = null });
        var preserved = (await db.GetMedalsAsync()).Where(m => m.Id != medal.Id).ToArray();

        var ineligible = await db.SaveResultAsync(r with { Placement = placement, Type = type, Status = status });
        Assert.AreEqual(placement, ineligible.Placement);
        Assert.AreEqual(type, ineligible.Type);
        Assert.AreEqual(status, ineligible.Status);
        Assert.HasCount(2, await db.GetResultsAsync());
        Assert.AreSequenceEqual(preserved, (await db.GetMedalsAsync()).ToArray());

        await db.SaveResultAsync(ineligible with { });
        Assert.AreSequenceEqual(preserved, (await db.GetMedalsAsync()).ToArray());

        await db.SaveResultAsync(r with { });
        var medals = await db.GetMedalsAsync();
        var recovered = medals.Single(m => m.ResultId == r.Id);
        Assert.AreNotEqual(medal.Id, recovered.Id);
        Assert.AreEqual(medal with { Id = recovered.Id, CreatedAt = recovered.CreatedAt }, recovered);
        Assert.AreSequenceEqual(preserved, medals.Where(m => m.ResultId != r.Id).ToArray());

        await db.SaveResultAsync(r with { });
        Assert.AreSequenceEqual(medals, await db.GetMedalsAsync());
    }

    [TestMethod]
    [DataRow(1, 4)]
    [DataRow(1, 2)]
    [DataRow(4, 1)]
    public async Task ResultSaveRollsBackResultAndMedalChangesWhenLaterGoalUpdateFails(int originalPlacement, int correctedPlacement)
    {
        var athlete = await AthleteAsync();
        var result = await db.SaveResultAsync(Result(athlete.Id) with { Placement = originalPlacement });
        await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        var before = await ResultDataSnapshotAsync();
        await TestData.SqlAsync(db.DatabasePath, """
            CREATE TRIGGER fail_after_medal_change BEFORE UPDATE OF status,achieved_at ON goals
            WHEN OLD.status='active' AND NEW.status='achieved'
            BEGIN SELECT RAISE(ABORT, 'Synthetic failure after medal change'); END;
            """, TestContext.CancellationToken);

        var error = await Assert.ThrowsExactlyAsync<SqliteException>(() => db.SaveResultAsync(result with { Value = 9, Placement = correctedPlacement }));

        Assert.Contains("Synthetic failure after medal change", error.Message);
        Assert.AreEqual(before, await ResultDataSnapshotAsync());
    }

    [TestMethod]
    public async Task JsonExportRoundTripsAllFiveCollectionsAndStableIds()
    {
        var a = await AthleteAsync();
        await db.SaveResultAsync(Result(a.Id));
        await db.SaveCompetitionAsync(new() { Name = "Fixture", Date = "2026-07-01" });
        await db.SaveGoalAsync(new() { AthleteId = a.Id, DisciplineId = 3, TargetValue = 10, Status = "active" });
        var data = await db.ExportAsync();
        await db.ImportAsync(data);
        Assert.HasCount(1, await db.GetAthletesAsync());
        Assert.HasCount(1, await db.GetResultsAsync());
        Assert.HasCount(1, await db.GetGoalsAsync());
        Assert.HasCount(1, await db.GetMedalsAsync());
    }

    public TestContext TestContext { get; set; }
}
