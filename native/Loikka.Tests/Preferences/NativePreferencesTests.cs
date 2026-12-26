using System.Text;
using System.Text.Json;
using Loikka.Infrastructure.Preferences;

namespace Loikka.Tests.Preferences;

[TestClass]
public sealed class NativePreferencesTests
{
    private string root = null!;
    private string path = null!;
    private NativePreferences preferences = null!;

    [TestInitialize]
    public void Setup()
    {
        root = TestData.NewRoot();
        Directory.CreateDirectory(root);
        path = Path.Combine(root, "native-preferences.json");
        preferences = new(root);
    }

    [TestCleanup]
    public void Cleanup() => TestData.Delete(root);

    [TestMethod]
    public async Task PeekText_ReadsSavedText()
    {
        await preferences.SetAsync("loikka-theme", "light", TestContext.CancellationToken);

        Assert.AreEqual("light", NativePreferences.PeekText(root, "loikka-theme"));
        Assert.IsNull(NativePreferences.PeekText(root, "missing"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{broken}")]
    [DataRow("[]")]
    [DataRow("{\"loikka-theme\":1}")]
    public async Task PeekText_ReturnsNullWithoutChangingUnusableFiles(string? content)
    {
        if (content is not null) await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);

        Assert.IsNull(NativePreferences.PeekText(root, "loikka-theme"));
        Assert.IsNull(NativePreferences.PeekText(null, "loikka-theme"));
        if (content is null) Assert.IsFalse(File.Exists(path));
        else Assert.AreEqual(content, await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsEmpty(Directory.GetFiles(root, "*.recovery-*"));
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{\"unfinished\":")]
    [DataRow("{broken}")]
    [DataRow("[]")]
    [DataRow("null")]
    [DataRow("true")]
    [DataRow("42")]
    [DataRow("\"text\"")]
    public async Task InvalidDocument_IsPreservedAndReplacedWithAnObject(string content)
    {
        // Include a BOM to check preservation of the original bytes, not reserialized text.
        var original = Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(content)).ToArray();
        await File.WriteAllBytesAsync(path, original, TestContext.CancellationToken);

        var result = await preferences.ReadAsync(TestContext.CancellationToken);

        Assert.IsEmpty(result.Values);
        Assert.IsNotNull(result.RecoveryPath);
        Assert.AreSequenceEqual(original, await File.ReadAllBytesAsync(result.RecoveryPath, TestContext.CancellationToken));
        using var repaired = JsonDocument.Parse(await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.AreEqual(JsonValueKind.Object, repaired.RootElement.ValueKind);
        Assert.IsEmpty(repaired.RootElement.EnumerateObject());
        Assert.IsNull((await preferences.ReadAsync(TestContext.CancellationToken)).RecoveryPath);
        Assert.HasCount(1, Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    [DataRow("null")]
    [DataRow("true")]
    [DataRow("1")]
    [DataRow("\"goals\"")]
    [DataRow("{}")]
    [DataRow("[1,\"2\"]")]
    [DataRow("[1,null]")]
    [DataRow("[1,true]")]
    [DataRow("[1,{}]")]
    [DataRow("[1,[]]")]
    [DataRow("[1,2.5]")]
    [DataRow("[1,9223372036854775808]")]
    [DataRow("[1,-9223372036854775809]")]
    public async Task InvalidCelebratedGoals_RemovesOnlyThatKeyForFirstInitialization(string goals)
    {
        const string unrelated = "{\"keep\":[1,\"value\",null]}";
        var content = "{\"loikka-celebrated-goals\":" + goals + ",\"loikka-backups-expanded\":true,\"custom\":" + unrelated + "}";
        await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);

        var result = await preferences.ReadAsync(TestContext.CancellationToken);

        Assert.IsNotNull(result.RecoveryPath);
        Assert.AreEqual(content, await File.ReadAllTextAsync(result.RecoveryPath, TestContext.CancellationToken));
        Assert.HasCount(2, result.Values);
        Assert.IsFalse(result.Values.ContainsKey("loikka-celebrated-goals"));
        Assert.IsTrue(result.Values["loikka-backups-expanded"].GetBoolean());
        Assert.AreEqual(unrelated, result.Values["custom"].GetRawText());
        var reread = await preferences.ReadAsync(TestContext.CancellationToken);
        Assert.IsNull(reread.RecoveryPath);
        Assert.IsFalse(reread.Values.ContainsKey("loikka-celebrated-goals"));
        Assert.AreEqual(unrelated, reread.Values["custom"].GetRawText());

        // The existing initialization saves achieved goal IDs when the key is missing.
        Assert.IsNull(await preferences.SetAsync("loikka-celebrated-goals", new long[] { 7, 11 }, TestContext.CancellationToken));
        var initialized = await preferences.ReadAsync(TestContext.CancellationToken);
        Assert.AreSequenceEqual(new long[] { 7, 11 }, initialized.Values["loikka-celebrated-goals"].EnumerateArray().Select(id => id.GetInt64()).ToArray());
        Assert.IsTrue(initialized.Values["loikka-backups-expanded"].GetBoolean());
        Assert.AreEqual(unrelated, initialized.Values["custom"].GetRawText());
    }

    [TestMethod]
    public async Task RepeatedRecovery_KeepsDistinctOriginalCopies()
    {
        await File.WriteAllTextAsync(path, "{first", TestContext.CancellationToken);
        var first = await preferences.ReadAsync(TestContext.CancellationToken);
        await File.WriteAllTextAsync(path, "{second", TestContext.CancellationToken);

        var second = await preferences.ReadAsync(TestContext.CancellationToken);

        Assert.IsNotNull(first.RecoveryPath);
        Assert.IsNotNull(second.RecoveryPath);
        Assert.AreNotEqual(first.RecoveryPath, second.RecoveryPath);
        Assert.AreEqual("{first", await File.ReadAllTextAsync(first.RecoveryPath, TestContext.CancellationToken));
        Assert.AreEqual("{second", await File.ReadAllTextAsync(second.RecoveryPath, TestContext.CancellationToken));
        Assert.HasCount(2, Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    [DataRow("[]")]
    [DataRow("[0,-1,9223372036854775807,-9223372036854775808,7,7]")]
    public async Task ValidPreferences_AreReadUnchangedAndRetainedWhenAnotherKeyIsSet(string goals)
    {
        var content = "{ \"loikka-celebrated-goals\": " + goals + ", \"custom\": null }";
        await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);

        var result = await preferences.ReadAsync(TestContext.CancellationToken);

        Assert.IsNull(result.RecoveryPath);
        Assert.AreEqual(content, await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.AreEqual(goals, result.Values["loikka-celebrated-goals"].GetRawText());
        Assert.IsNull(await preferences.SetAsync("loikka-backups-expanded", true, TestContext.CancellationToken));
        var saved = await preferences.ReadAsync(TestContext.CancellationToken);
        Assert.AreEqual(goals, saved.Values["loikka-celebrated-goals"].GetRawText());
        Assert.AreEqual(JsonValueKind.Null, saved.Values["custom"].ValueKind);
        Assert.IsTrue(saved.Values["loikka-backups-expanded"].GetBoolean());
        Assert.IsEmpty(Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("{}")]
    [DataRow("{\"custom\":true}")]
    public async Task MissingGoalHistory_UsesFirstSaveWithoutRecovery(string? content)
    {
        if (content is not null)
        {
            await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);
        }

        var result = await preferences.ReadAsync(TestContext.CancellationToken);

        Assert.IsFalse(result.Values.ContainsKey("loikka-celebrated-goals"));
        Assert.IsNull(result.RecoveryPath);
        Assert.AreEqual(content is not null, File.Exists(path));
        if (content is not null)
        {
            Assert.AreEqual(content, await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        }

        Assert.IsNull(await preferences.SetAsync("loikka-celebrated-goals", new long[] { 7 }, TestContext.CancellationToken));
        var saved = await preferences.ReadAsync(TestContext.CancellationToken);
        Assert.AreEqual(7L, saved.Values["loikka-celebrated-goals"][0].GetInt64());
        if (result.Values.ContainsKey("custom"))
        {
            Assert.IsTrue(saved.Values["custom"].GetBoolean());
        }

        Assert.IsEmpty(Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    [DataRow("{broken}")]
    [DataRow("{\"loikka-celebrated-goals\":false,\"custom\":23}")]
    public async Task SetPreference_RecoversBeforeWritingTheRequestedValue(string content)
    {
        await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);

        var recoveryPath = await preferences.SetAsync("loikka-backups-expanded", true, TestContext.CancellationToken);

        Assert.IsNotNull(recoveryPath);
        Assert.AreEqual(content, await File.ReadAllTextAsync(recoveryPath, TestContext.CancellationToken));
        var saved = await preferences.ReadAsync(TestContext.CancellationToken);
        Assert.IsNull(saved.RecoveryPath);
        Assert.IsTrue(saved.Values["loikka-backups-expanded"].GetBoolean());
        Assert.IsFalse(saved.Values.ContainsKey("loikka-celebrated-goals"));
        if (content.Contains("custom", StringComparison.Ordinal))
        {
            Assert.AreEqual(23, saved.Values["custom"].GetInt32());
        }
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task PreservationFailure_PropagatesWithoutChangingTheOriginal(bool permissionFailure)
    {
        const string content = "{broken}";
        await File.WriteAllTextAsync(path, content, TestContext.CancellationToken);
        Exception failure = permissionFailure ? new UnauthorizedAccessException("Preservation denied") : new IOException("Preservation failed");
        var failing = new NativePreferences(root, (_, _) => throw failure);

        var error = await Assert.ThrowsExactlyAsync<IOException>(() => failing.SetAsync("custom", true, TestContext.CancellationToken));

        Assert.AreSame(failure, error.InnerException);
        Assert.AreEqual("Virheellistä asetustiedostoa ei voitu säilyttää palautuskopiona. Alkuperäistä tiedostoa ei muutettu.", error.Message);
        Assert.AreEqual(content, await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsFalse(File.Exists(path + ".tmp"));
        Assert.IsEmpty(Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    public async Task RecoveryDestinationCollision_DoesNotOverwriteEitherFile()
    {
        await File.WriteAllTextAsync(path, "{broken}", TestContext.CancellationToken);
        string? recoveryPath = null;
        var collision = new NativePreferences(root, (source, destination) =>
        {
            recoveryPath = destination;
            File.WriteAllText(destination, "existing recovery");
            File.Copy(source, destination, false);
        });

        await Assert.ThrowsExactlyAsync<IOException>(() => collision.ReadAsync(TestContext.CancellationToken));

        Assert.IsNotNull(recoveryPath);
        Assert.AreEqual("existing recovery", await File.ReadAllTextAsync(recoveryPath, TestContext.CancellationToken));
        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsFalse(File.Exists(path + ".tmp"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancellationBeforeReadOrSet_DoesNotChangeTheOriginal(bool set)
    {
        await File.WriteAllTextAsync(path, "{broken}", TestContext.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();

        await Assert.ThrowsAsync<OperationCanceledException>(() => set
            ? (Task)preferences.SetAsync("custom", true, cancellation.Token)
            : preferences.ReadAsync(cancellation.Token));

        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsFalse(File.Exists(path + ".tmp"));
        Assert.IsEmpty(Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task CancellationAfterPreservation_DoesNotReplaceTheOriginal(bool set)
    {
        await File.WriteAllTextAsync(path, "{broken}", TestContext.CancellationToken);
        using var cancellation = new CancellationTokenSource();
        string? recoveryPath = null;
        var cancelled = new NativePreferences(root, (source, destination) =>
        {
            File.Copy(source, destination, false);
            recoveryPath = destination;
            cancellation.Cancel();
        });

        await Assert.ThrowsAsync<OperationCanceledException>(() => set
            ? (Task)cancelled.SetAsync("custom", true, cancellation.Token)
            : cancelled.ReadAsync(cancellation.Token));

        Assert.IsNotNull(recoveryPath);
        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(recoveryPath, TestContext.CancellationToken));
        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        Assert.IsFalse(File.Exists(path + ".tmp"));
    }

    [TestMethod]
    public async Task UnreadablePreferencePath_PropagatesWithoutRecovery()
    {
        Directory.CreateDirectory(path);

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => preferences.ReadAsync(TestContext.CancellationToken));

        Assert.IsTrue(Directory.Exists(path));
        Assert.IsEmpty(Directory.GetFiles(root, "native-preferences.json.recovery-*"));
    }

    [TestMethod]
    public async Task MissingDataDirectory_IsNotTreatedAsMissingPreferences()
    {
        var missing = new NativePreferences(Path.Combine(root, "missing"));

        await Assert.ThrowsExactlyAsync<DirectoryNotFoundException>(() => missing.ReadAsync(TestContext.CancellationToken));

        Assert.IsEmpty(Directory.GetFileSystemEntries(root));
    }

    [TestMethod]
    public async Task ReplacementWriteFailure_LeavesTheOriginalAndRecoveryCopyIntact()
    {
        await File.WriteAllTextAsync(path, "{broken}", TestContext.CancellationToken);
        Directory.CreateDirectory(path + ".tmp");

        await Assert.ThrowsExactlyAsync<UnauthorizedAccessException>(() => preferences.ReadAsync(TestContext.CancellationToken));

        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(path, TestContext.CancellationToken));
        var recoveryPath = Directory.GetFiles(root, "native-preferences.json.recovery-*").Single();
        Assert.AreEqual("{broken}", await File.ReadAllTextAsync(recoveryPath, TestContext.CancellationToken));
    }

    public TestContext TestContext { get; set; } = null!;
}
