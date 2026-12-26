using Loikka.Core.Models;
using Loikka.Infrastructure.Database;
using Microsoft.Data.Sqlite;

namespace Loikka.Tests.Database;

[TestClass]
public sealed class LocalDatabaseInitializationTests
{
    private string root = null!;
    private LocalDatabase db = null!;
    private Athlete athlete = null!;
    private Goal goal = null!;

    [TestInitialize]
    public async Task Setup()
    {
        root = TestData.NewRoot();
        db = new(root);
        await db.InitializeAsync();
        athlete = await db.SaveAthleteAsync(new() { FirstName = "Synthetic", LastName = "Fixture", BirthYear = 2010, Gender = "P" });
        goal = await db.SaveGoalAsync(new() { AthleteId = athlete.Id, DisciplineId = 3, TargetValue = 12, Status = "active" });
    }

    [TestCleanup]
    public void Cleanup() => TestData.Delete(root);

    [TestMethod]
    public async Task ExistingForeignKeyViolationRejectsInitializationWithoutChangingData()
    {
        // Disable enforcement only while creating the synthetic corrupt fixture.
        // InitializeAsync opens its own connection with its normal safeguards.
        await using (var c = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = db.DatabasePath, ForeignKeys = false, Pooling = false }.ToString()))
        {
            await c.OpenAsync(TestContext.CancellationToken);
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "DELETE FROM athletes WHERE id=$id";
            cmd.Parameters.AddWithValue("$id", athlete.Id);
            await cmd.ExecuteNonQueryAsync(TestContext.CancellationToken);
            cmd.CommandText = "PRAGMA integrity_check";
            Assert.AreEqual("ok", await cmd.ExecuteScalarAsync(TestContext.CancellationToken));
            cmd.CommandText = "PRAGMA foreign_key_check";
            await using var reader = await cmd.ExecuteReaderAsync(TestContext.CancellationToken);
            Assert.IsTrue(await reader.ReadAsync(TestContext.CancellationToken));
            Assert.AreEqual("goals", reader.GetString(0));
            Assert.AreEqual(goal.Id, reader.GetInt64(1));
            Assert.AreEqual("athletes", reader.GetString(2));
            Assert.IsFalse(await reader.ReadAsync(TestContext.CancellationToken));
        }

        var before = await File.ReadAllBytesAsync(db.DatabasePath, TestContext.CancellationToken);
        var reopened = new LocalDatabase(root);
        var error = await Assert.ThrowsExactlyAsync<InvalidDataException>(() => reopened.InitializeAsync());

        Assert.Contains("foreign-key", error.Message);
        Assert.Contains("goals", error.Message);
        Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(db.DatabasePath, TestContext.CancellationToken));
        Assert.AreEqual(goal, (await db.GetGoalsAsync()).Single());
        Assert.IsEmpty(await db.GetAthletesAsync());
    }

    [TestMethod]
    public async Task ValidExistingDatabaseInitializesWithoutChangingData()
    {
        var before = await File.ReadAllBytesAsync(db.DatabasePath, TestContext.CancellationToken);
        var reopened = new LocalDatabase(root);

        await reopened.InitializeAsync();

        Assert.AreSequenceEqual(before, await File.ReadAllBytesAsync(db.DatabasePath, TestContext.CancellationToken));
        Assert.AreEqual(athlete, (await reopened.GetAthletesAsync()).Single());
        Assert.AreEqual(athlete, await reopened.GetAthleteAsync(athlete.Id));
        Assert.IsNull(await reopened.GetAthleteAsync(athlete.Id + 1));
        Assert.AreEqual(goal, (await reopened.GetGoalsAsync()).Single());
        Assert.HasCount(63, await reopened.GetDisciplinesAsync());
    }

    public TestContext TestContext { get; set; }
}
