using Loikka.Infrastructure.Database;

namespace Loikka.Tests.Database;

[TestClass]
public sealed class LocalDatabaseTests
{
    [TestMethod]
    public async Task CleanInstallContainsCatalogAndNoAthletes()
    {
        var root = TestData.NewRoot();
        try
        {
            var database = new LocalDatabase(root);
            await database.InitializeAsync();
            Assert.HasCount(63, await database.GetDisciplinesAsync());
            Assert.IsEmpty(await database.GetAthletesAsync());
        }
        finally
        {
            TestData.Delete(root);
        }
    }
}
