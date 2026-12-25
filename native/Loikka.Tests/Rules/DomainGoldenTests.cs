using System.Text.Json;
using Loikka.Core.Data;
using Loikka.Core.Formatting;
using Loikka.Core.Models;
using Loikka.Core.Rules;

namespace Loikka.Tests.Rules;

[TestClass]
public sealed class DomainGoldenTests
{
    private static Result Row(long id, long discipline, string date, double value) =>
        new() { Id = id, AthleteId = 1, DisciplineId = discipline, Date = date, Value = value };

    [TestMethod]
    public void ProgressOrdersSameDayResultsByIdForChartAndChange()
    {
        var first = new Result { Id = 1, AthleteId = 1, DisciplineId = 3, Date = "2026-04-02", Value = 13 };
        var later = first with { Id = 2, Value = 12 };
        var stats = StatisticsRules.Progress([later, first], 1, DisciplineCatalog.Find(3)!, 2026);
        Assert.AreSequenceEqual(new[] { first, later }, stats.ChartResults.ToArray());
        Assert.AreEqual(1d, stats.Improvement);
    }

    [TestMethod]
    public void LegacyExportRetainsFieldsAndUnknownNestedData()
    {
        const string json = """
        {"version":"1.0.0","exportedAt":"2025-12-31T23:59:59Z","athletes":[{"id":9,"firstName":"A","lastName":"B","birthYear":2012,"gender":"P","futureField":42}],"results":[{"id":17,"athleteId":9,"disciplineId":31,"date":"2025-07-01","value":550,"type":"training","subResults":"[{\"points\":55}]","combinedEventId":8,"notes":"keep","hurdleSpacing":7.5,"status":null}],"competitions":[],"goals":[],"medals":[{"id":1,"athleteId":9,"type":"gold","competitionName":"Cup","date":"2025-07-01"}],"futureRoot":true}
        """;
        var data = JsonSerializer.Deserialize<ExportData>(json, LegacyJson.Options)!;
        var output = JsonSerializer.Serialize(data, LegacyJson.Options);
        using var document = JsonDocument.Parse(output);
        Assert.AreEqual("P", data.Athletes[0].Gender);
        Assert.AreEqual("training", data.Results[0].Type);
        Assert.AreEqual(8L, data.Results[0].CombinedEventId);
        Assert.AreEqual("[{\"points\":55}]", data.Results[0].SubResults);
        Assert.AreEqual("keep", data.Results[0].Notes);
        Assert.AreEqual("gold", data.Medals[0].Type);
        Assert.AreEqual(42, document.RootElement.GetProperty("athletes")[0].GetProperty("futureField").GetInt32());
        Assert.IsTrue(document.RootElement.GetProperty("futureRoot").GetBoolean());
    }

    [TestMethod]
    public void CatalogueKeepsStableMeaningAndAgeMembership()
    {
        Assert.HasCount(63, DisciplineCatalog.All);
        const string catalogue = "1:40 m|2:60 m|3:100 m|4:150 m|5:200 m|6:300 m|7:400 m|8:600 m|9:800 m|10:1000 m|11:1500 m|12:2000 m|13:3000 m|14:5000 m|15:10000 m|16:60 m aidat|17:80 m aidat|18:100 m aidat|19:200 m aidat|20:300 m aidat|21:400 m aidat|22:Pituus|23:Korkeus|24:Kolmiloikka|25:Seiväs|26:Kuula|27:Kiekko|28:Keihäs|29:Moukari|30:Pallo|31:3-ottelu|32:4-ottelu|33:5-ottelu|34:7-ottelu|35:600 m kävely|36:800 m kävely|41:1000 m kävely|37:2000 m kävely|38:3000 m kävely|39:5000 m kävely|40:10 km kävely|42:500 m maasto|43:1 km maasto|44:2 km maasto|45:4 km maasto|46:10 km maasto|47:8x40 m sukkulaviesti|48:4x50 m viesti|49:4x100 m viesti|50:4x200 m viesti|51:4x300 m viesti|52:4x400 m viesti|53:4x800 m viesti|54:Cooper|55:1500 m esteet|56:1,5 km maasto|57:4x600 m viesti|58:4x60 m aitaviesti|59:1 km maantie|60:2 km maantie|61:3 km maantie|62:110 m aidat|63:10-ottelu";
        Assert.AreEqual(catalogue, string.Join('|', DisciplineCatalog.All.Select(x => $"{x.Id}:{x.Name}")));
        Assert.AreEqual("800 m kävely", DisciplineCatalog.Find(36)!.Name);
        Assert.AreEqual("Cooper", DisciplineCatalog.Find(54)!.Name);
        Assert.AreEqual("distance", DisciplineCatalog.Find(31)!.Unit);
        Assert.AreSequenceEqual(new long[] { 1, 22, 30 }, DisciplineCatalog.ForAgeCategory("T3", 2026).Select(x => x.Id).ToArray());
        Assert.Contains(x => x.Id == 46, DisciplineCatalog.ForAgeCategory("N22", 2026));
        Assert.DoesNotContain(x => x.Id == 46, DisciplineCatalog.ForAgeCategory("T9", 2026));
        Assert.IsTrue(DisciplineCatalog.NeedsMinutes(5));
        Assert.IsFalse(DisciplineCatalog.NeedsMinutes(4));
        Assert.IsTrue(DisciplineCatalog.UsesCentimeters(24));
    }

    [TestMethod]
    [DataRow("T3", "1,22,30")]
    [DataRow("T4", "1,22,30")]
    [DataRow("T5", "1,22,23,28,30,42")]
    [DataRow("T6", "1,22,23,28,30")]
    [DataRow("T7", "1,2,8,22,23,28,30,42,47,48")]
    [DataRow("T8", "1,4,9,16,22,23,24,25,26,27,28,29,31,32,36,43,47,52,59,60")]
    [DataRow("T9", "1,4,9,16,22,23,24,25,26,27,28,29,31,32,36,43,47,52,59,60")]
    [DataRow("T10", "2,4,9,16,22,23,24,25,26,27,28,29,31,32,41,48,56,57,58,60")]
    [DataRow("T11", "2,4,9,16,22,23,24,25,26,27,28,29,31,32,41,48,56,57,58,60")]
    [DataRow("T12", "2,5,9,11,16,19,22,23,24,25,26,27,28,29,32,33,37,44,49,57,58,61")]
    [DataRow("T13", "2,5,9,11,16,19,22,23,24,25,26,27,28,29,32,33,37,44,49,57,58,61")]
    [DataRow("T14", "3,5,6,7,9,11,12,17,20,22,23,24,25,26,27,28,29,33,38,45,49,53,54,55")]
    [DataRow("T15", "3,5,6,7,9,11,12,13,17,20,22,23,24,25,26,27,28,29,33,38,45,49,53,54,55")]
    [DataRow("M17", "3,5,7,9,11,12,13,14,20,21,22,23,24,25,26,27,28,29,33,34,38,45,49,51,53,54,62,63")]
    [DataRow("N17", "3,5,7,9,11,12,13,14,18,20,21,22,23,24,25,26,27,28,29,33,34,38,45,49,51,53,54")]
    [DataRow("N19", "3,5,7,9,11,13,14,18,21,22,23,24,25,26,27,28,29,34,38,39,45,49,52,53,54")]
    [DataRow("N22", "3,5,7,9,11,13,14,15,18,21,22,23,24,25,26,27,28,29,34,38,39,40,45,46,49,52,53,54")]
    [DataRow("N", "3,5,7,9,11,13,14,15,18,21,22,23,24,25,26,27,28,29,34,38,39,40,45,46,49,52,53,54")]
    public void DisciplineMembershipMatchesCurrentCategories(string category, string expected) => Assert.AreEqual(expected, string.Join(',', DisciplineCatalog.ForAgeCategory(category, 2026).Select(x => x.Id)));
    [TestMethod]
    [DataRow(2020, 2026, "T6", "T6", null)]
    [DataRow(2019, 2026, "T7", "T7", null)]
    [DataRow(2018, 2026, "T8", "T8", "T8")]
    [DataRow(2017, 2026, "T9", "T9", "T9")]
    [DataRow(2016, 2026, "T10", "T10", "T10")]
    [DataRow(2015, 2026, "T11", "T11", "T11")]
    [DataRow(2014, 2026, "T12", "T12", "T12")]
    [DataRow(2013, 2026, "T13", "T13", "T13")]
    [DataRow(2012, 2026, "T14", "T14", null)]
    [DataRow(2011, 2026, "T15", "T15", null)]
    [DataRow(2010, 2026, "N17", "N17", null)]
    [DataRow(2009, 2026, "N17", "N17", null)]
    [DataRow(2008, 2026, "N19", "N19", null)]
    [DataRow(2007, 2026, "N19", "N19", null)]
    [DataRow(2006, 2026, "N22", "N22", null)]
    [DataRow(2004, 2026, "N22", "N22", null)]
    [DataRow(2003, 2026, "N", "N", null)]
    public void DistinctAgeContractsKeepTheirBoundaries(int birth, int year, string display, string available, string? skill)
    {
        Assert.AreEqual(display, AgeRules.DisplayCategory(birth, year));
        Assert.AreEqual(available, AgeRules.DisciplineCategory(birth, year));
        Assert.AreEqual(skill, AgeRules.SkillCategory(birth, year));
    }

    [TestMethod]
    [DataRow(12.34, "12.34")]
    [DataRow(83.45, "1:23.45")]
    [DataRow(3754.56, "1:02:34.56")]
    [DataRow(-1, "0.00")]
    public void TimeDisplayKeepsLegacyPrecision(double value, string expected) => Assert.AreEqual(expected, ResultFormatter.Time(value));
    [TestMethod]
    public void NumericBoundariesDoNotRescaleCooperOrPoints()
    {
        Assert.AreEqual(83.45, SegmentedInput.ToStoredValue(8345, DisciplineCatalog.Find(9)!), 0.000001);
        Assert.AreEqual(5.5, SegmentedInput.ToStoredValue(550, DisciplineCatalog.Find(22)!), 0.000001);
        Assert.AreEqual(2500.0, SegmentedInput.ToStoredValue(2500, DisciplineCatalog.Find(54)!));
        Assert.AreEqual(450.0, SegmentedInput.ToStoredValue(450, DisciplineCatalog.Find(31)!));
        Assert.AreEqual(8345, SegmentedInput.FromStoredValue(83.45, DisciplineCatalog.Find(9)!));
        Assert.AreEqual("550 cm", ResultFormatter.Distance(5.5, centimeters: true));
        Assert.AreEqual("2500 m", ResultFormatter.Value(2500, DisciplineCatalog.Find(54)!));
        Assert.AreEqual("150 m", ResultFormatter.Change(DisciplineCatalog.Find(54)!, -150));
        Assert.AreEqual("12 cm", ResultFormatter.Change(new Discipline { Unit = "distance" }, .12));
        Assert.AreEqual("0,25 s", ResultFormatter.Change(new Discipline { Unit = "time" }, -.25));
        Assert.AreEqual("30 p", ResultFormatter.Change(DisciplineCatalog.Find(31)!, 30));
        Assert.AreEqual("450 p", ResultFormatter.Value(450, DisciplineCatalog.Find(31)!));
        Assert.AreEqual(5.5, SegmentedInput.ParseDecimal("5,50"));
        Assert.AreEqual(5.5, SegmentedInput.ParseDecimal("5.50"));
        Assert.IsNull(SegmentedInput.ParseDecimal("5,5.0"));
    }

    [TestMethod]
    public void SegmentsRetainTypingAndBlurDifferences()
    {
        Assert.IsNull(SegmentedInput.CombineTime("", "", ""));
        Assert.AreEqual(8304, SegmentedInput.CombineTime("1", "23", "4"));
        Assert.AreEqual(8340, SegmentedInput.CombineTime("1", "23", "4", finalize: true));
        Assert.AreEqual(540, SegmentedInput.CombineDistance("5", "4"));
        Assert.AreEqual("59", SegmentedInput.SecondsText("999", true));
        Assert.AreEqual("123", SegmentedInput.SecondsText("1234", false));
    }

    [TestMethod]
    public void WindUsesEventYearAndBothExistingEventNameSpellings()
    {
        Assert.IsFalse(RecordRules.IsWindAssisted(2.1, "100m", 2012, 2025));
        Assert.IsTrue(RecordRules.IsWindAssisted(2.1, "100m", 2012, 2026));
        Assert.IsTrue(RecordRules.IsWindAssisted(2.1, "100 m", 2012, 2026));
        Assert.IsTrue(RecordRules.IsWindAssisted(2.1, "60 m aidat", 2012, 2026));
        Assert.IsFalse(RecordRules.IsWindAssisted(2.0, "Pituus", 2012, 2026));
        Assert.IsFalse(RecordRules.IsWindAssisted(4, "400 m", 2012, 2026));
        Assert.IsFalse(RecordRules.IsWindAssisted(null, "Pituus", 2012, 2026));
    }

    [TestMethod]
    public void RecalculationUsesEligibleCandidatesAndDeterministicTies()
    {
        var athlete = new Athlete
        {
            Id = 1,
            BirthYear = 2012
        };
        Result[] input =
        [
            Row(3, 3, "2026-06-01", 12) with { Wind = 2.1 },
            Row(2, 3, "2025-06-01", 13) with { Wind = 3 },
            Row(1, 3, "2025-06-01", 13),
            Row(4, 3, "2026-07-01", 10) with { Status = "dnf", IsPersonalBest = true },
            Row(5, 3, "2026-07-02", 14) with { Type = "training" }
        ];
        var output = RecordRules.Recalculate(input, [athlete], [DisciplineCatalog.Find(3)!]);
        Assert.AreSequenceEqual(new long[] { 1 }, output.Where(x => x.IsPersonalBest).Select(x => x.Id).ToArray());
        Assert.AreSequenceEqual(new long[] { 1 }, output.Where(x => x.IsSeasonBest).Select(x => x.Id).Order().ToArray());
        Assert.IsTrue(input[3].IsPersonalBest, "Pure rule must not mutate stored/source flags.");
    }

    [TestMethod]
    public void EquipmentGroupsKeepNullAndDifferentHurdleSpacingsSeparate()
    {
        var rows = new[]
        {
            Row(1, 26, "2025-01-01", 8) with { EquipmentWeight = 2 },
            Row(2, 26, "2025-01-01", 7) with { EquipmentWeight = 3 },
            Row(3, 26, "2025-01-01", 9),
            Row(4, 16, "2025-01-01", 15) with { HurdleHeight = 60, HurdleSpacing = 7 },
            Row(5, 16, "2025-01-01", 14) with { HurdleHeight = 60, HurdleSpacing = 8 }
        };
        var output = RecordRules.Recalculate(rows, [new Athlete { Id = 1, BirthYear = 2015 }], DisciplineCatalog.All);
        Assert.AreSequenceEqual(new long[] { 1, 2, 3, 4, 5 }, output.Where(x => x.IsPersonalBest).Select(x => x.Id).ToArray());
    }

    [TestMethod]
    public void GoalProgressPreservesFormulaButAchievementRejectsInvalidAndAbandonedGoals()
    {
        var goal = new Goal
        {
            AthleteId = 1,
            DisciplineId = 1,
            TargetValue = 10,
            Status = "active"
        };
        Assert.AreEqual(50.0, GoalRules.Progress(goal, 11), 0.000001);
        Assert.AreEqual(0.0, GoalRules.Progress(goal, 15));
        Assert.AreEqual(100.0, GoalRules.Progress(goal, 9));
        Assert.AreEqual(0.0, GoalRules.Progress(goal, null));
        Assert.AreEqual(100.0, GoalRules.Progress(goal with { TargetValue = 0 }, 0));
        Assert.AreEqual(0.0, GoalRules.Progress(goal with { TargetValue = 0 }, 1));
        Assert.AreEqual(75.0, GoalRules.Progress(goal with { DisciplineId = 22, TargetValue = 4 }, 3));
        Assert.AreEqual(1.0, GoalRules.Remaining(goal, 11));
    }

    [TestMethod]
    public void StatisticsContractsKeepSeasonPercentAndPeriodDifferenceDistinct()
    {
        var rows = new[]
        {
            Row(1, 1, "2024-06-01", 20) with { Type = "competition" },
            Row(2, 1, "2025-06-01", 18) with { Type = "competition" },
            Row(3, 1, "2025-08-01", 16) with { Type = "training" },
            Row(4, 1, "2025-09-01", 0) with { Status = "dns" }
        };
        var season = StatisticsRules.Season(rows, 1, DisciplineCatalog.Find(1)!, 2025);
        Assert.AreEqual(16.0, season.BestResult);
        Assert.AreEqual(17.0, season.AverageResult);
        Assert.AreEqual(1, season.CompetitionCount);
        Assert.AreEqual(20.0, season.ImprovementPercent);
        Assert.AreEqual(4.0, season.Improvement);
        var progress = StatisticsRules.Progress(rows, 1, DisciplineCatalog.Find(1)!, 2025);
        Assert.AreEqual(2.0, progress.Improvement);
        Assert.AreEqual(2, progress.Count);
        Assert.HasCount(2, progress.ChartResults);
        Assert.IsNull(StatisticsRules.Season(rows, 1, DisciplineCatalog.Find(1)!, 2027).ImprovementPercent);
        Assert.AreEqual(0.0, StatisticsRules.Season([rows[3] with { Status = null }], 1, DisciplineCatalog.Find(1)!, 2025).BestResult);
        Assert.AreEqual(0, StatisticsRules.Progress([rows[3] with { Status = null }], 1, DisciplineCatalog.Find(1)!, 2025).Count);
    }

    [TestMethod]
    [DataRow(true, 20.0, 16.0, 4.0, 20.0)]
    [DataRow(false, 4.0, 5.0, 1.0, 25.0)]
    [DataRow(true, 16.0, 20.0, -4.0, -25.0)]
    [DataRow(false, 5.0, 4.0, -1.0, -20.0)]
    [DataRow(true, 20.0, 20.0, 0.0, 0.0)]
    [DataRow(false, 5.0, 5.0, 0.0, 0.0)]
    [DataRow(true, -10.0, 5.0, -15.0, -150.0)]
    [DataRow(false, -2.0, 2.0, 4.0, 200.0)]
    public void SeasonImprovementUsesDirectionalDifferenceAndPreviousBaseline(bool lower, double previousValue, double currentValue, double expectedChange, double expectedPercent)
    {
        var discipline = DisciplineCatalog.Find(lower ? 1 : 22)!;
        var previous = new Result { AthleteId = 1, DisciplineId = discipline.Id, Date = "2024-06-01", Value = previousValue };
        var current = previous with { Date = "2025-06-01", Value = currentValue };

        var season = StatisticsRules.Season([previous, current], 1, discipline, 2025);

        Assert.AreEqual(expectedChange, season.Improvement);
        Assert.AreEqual(expectedPercent, season.ImprovementPercent);
    }

    [TestMethod]
    [DataRow(true, 5.0, -5.0)]
    [DataRow(false, 5.0, 5.0)]
    [DataRow(true, 0.0, 0.0)]
    [DataRow(false, 0.0, 0.0)]
    public void SeasonZeroBaselineKeepsUnitChangeWithoutInventingPercent(bool lower, double currentValue, double expectedChange)
    {
        var discipline = DisciplineCatalog.Find(lower ? 1 : 22)!;
        var previous = new Result { AthleteId = 1, DisciplineId = discipline.Id, Date = "2024-06-01", Value = 0, Type = "competition" };
        var current = previous with { Date = "2025-06-01", Value = currentValue, Status = "valid" };

        var season = StatisticsRules.Season([previous, current], 1, discipline, 2025);

        Assert.AreEqual(expectedChange, season.Improvement);
        Assert.IsNull(season.ImprovementPercent);
        Assert.AreEqual(currentValue, season.BestResult);
        Assert.AreEqual(currentValue, season.AverageResult);
        Assert.AreEqual(1, season.CompetitionCount);
    }

    [TestMethod]
    [DataRow(true, 1e-310, 1.0, -1.0)]
    [DataRow(false, 1e-310, 1.0, 1.0)]
    [DataRow(true, 1.0, 1e307, -1e307)]
    [DataRow(false, 1.0, 1e307, 1e307)]
    public void SeasonOverflowingPercentKeepsFiniteUnitChange(bool lower, double previousValue, double currentValue, double expectedChange)
    {
        var discipline = DisciplineCatalog.Find(lower ? 1 : 22)!;
        var previous = new Result { AthleteId = 1, DisciplineId = discipline.Id, Date = "2024-06-01", Value = previousValue };
        var current = previous with { Date = "2025-06-01", Value = currentValue };

        var season = StatisticsRules.Season([previous, current], 1, discipline, 2025);

        Assert.AreEqual(expectedChange, season.Improvement);
        Assert.IsNull(season.ImprovementPercent);
    }

    [TestMethod]
    [DataRow(double.NaN, 1.0)]
    [DataRow(double.PositiveInfinity, 1.0)]
    [DataRow(1.0, double.NegativeInfinity)]
    [DataRow(-double.MaxValue, double.MaxValue)]
    public void SeasonNonFiniteDifferenceDoesNotInventComparison(double previousValue, double currentValue)
    {
        var discipline = DisciplineCatalog.Find(22)!;
        var previous = new Result { AthleteId = 1, DisciplineId = discipline.Id, Date = "2024-06-01", Value = previousValue };
        var current = previous with { Date = "2025-06-01", Value = currentValue };

        var season = StatisticsRules.Season([previous, current], 1, discipline, 2025);

        Assert.IsNull(season.Improvement);
        Assert.IsNull(season.ImprovementPercent);
        Assert.AreEqual(currentValue, season.BestResult);
    }

    [TestMethod]
    [DataRow(false, true, null, null)]
    [DataRow(true, false, null, null)]
    [DataRow(false, false, null, null)]
    [DataRow(true, true, "dns", null)]
    [DataRow(true, true, null, "dns")]
    [DataRow(true, true, "", null)]
    [DataRow(true, true, null, "")]
    public void SeasonComparisonRequiresEligibleResultsInBothYears(bool includePrevious, bool includeCurrent, string? previousStatus, string? currentStatus)
    {
        var previous = new Result { AthleteId = 1, DisciplineId = 1, Date = "2024-06-01", Value = 20, Type = "competition", Status = previousStatus };
        var current = previous with { Date = "2025-06-01", Value = 16, Status = currentStatus };
        var rows = new List<Result>();
        if (includePrevious) rows.Add(previous);
        if (includeCurrent) rows.Add(current);

        var season = StatisticsRules.Season(rows, 1, DisciplineCatalog.Find(1)!, 2025);

        Assert.IsNull(season.Improvement);
        Assert.IsNull(season.ImprovementPercent);
        if (includeCurrent && currentStatus is null)
        {
            Assert.AreEqual(16.0, season.BestResult);
            Assert.AreEqual(16.0, season.AverageResult);
            Assert.AreEqual(1, season.CompetitionCount);
        }
        else
        {
            Assert.IsNull(season.BestResult);
            Assert.IsNull(season.AverageResult);
            Assert.AreEqual(0, season.CompetitionCount);
        }
    }

    [TestMethod]
    public void SeasonComparisonDoesNotSkipGapYear()
    {
        var previous = new Result { AthleteId = 1, DisciplineId = 1, Date = "2023-06-01", Value = 20, Type = "competition" };
        var current = previous with { Date = "2025-06-01", Value = 16 };

        var season = StatisticsRules.Season([previous, current], 1, DisciplineCatalog.Find(1)!, 2025);

        Assert.IsNull(season.Improvement);
        Assert.IsNull(season.ImprovementPercent);
        Assert.AreEqual(16.0, season.BestResult);
        Assert.AreEqual(16.0, season.AverageResult);
        Assert.AreEqual(1, season.CompetitionCount);
    }

    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void SeasonComparisonPreservesEligibilityBestAverageAndCompetitionCount(bool lower)
    {
        var discipline = DisciplineCatalog.Find(lower ? 1 : 22)!;
        var previous = new Result { AthleteId = 1, DisciplineId = discipline.Id, Date = "2024-06-01", Value = lower ? 20 : 4, Type = "competition" };
        var current = previous with { Date = "2025-06-01", Value = lower ? 16 : 5, Status = "valid" };
        var rows = new List<Result>
        {
            previous,
            previous with { Date = "2024-08-01", Value = lower ? 22 : 3, Type = "training", Status = "valid" },
            current,
            current with { Date = "2025-08-01", Value = lower ? 18 : 4, Type = "training", Status = null },
            current with { Date = "2025-09-01", Value = 0, Status = null }
        };
        foreach (var candidate in new[] { previous, current })
        {
            var better = candidate with { Value = lower ? -100 : 100 };
            foreach (var status in new[] { "", "dns", "dnf", "nm", "dq" })
            {
                rows.Add(better with { Status = status });
            }

            rows.Add(better with { AthleteId = 2 });
            rows.Add(better with { DisciplineId = 99 });
        }

        var season = StatisticsRules.Season(rows, 1, discipline, 2025);

        Assert.AreEqual(lower ? 0.0 : 5.0, season.BestResult);
        Assert.AreEqual(lower ? 34.0 / 3 : 3.0, season.AverageResult);
        Assert.AreEqual(2, season.CompetitionCount);
        Assert.AreEqual(lower ? 20.0 : 1.0, season.Improvement);
        Assert.AreEqual(lower ? 100.0 : 25.0, season.ImprovementPercent);
    }

    private static readonly int[] seasonYears = new[]
    {
        2010,
        2015,
        2020,
        2024,
        2026
    };
    [TestMethod]
    public void ComparisonSelectsLatestFourYearsWithResults()
    {
        var rows = seasonYears.Select(y => new Result { AthleteId = 1, DisciplineId = 1, Date = $"{y}-06-01", Value = 12 });
        Assert.AreSequenceEqual(expectedComparisonYears, StatisticsRules.Comparison(rows, 1, DisciplineCatalog.Find(1)!).Select(x => x.Year).ToArray());
    }

    [TestMethod]
    public void ProgressAllTimeBadgeAndPeriodStatisticsRetainDifferentLegacyValueEligibility()
    {
        Result[] rows =
        [
            Row(1, 1, "2025-06-01", -1),
            Row(2, 1, "2025-07-01", 12)
        ];
        var progress = StatisticsRules.Progress(rows, 1, DisciplineCatalog.Find(1)!, 2025);
        Assert.AreEqual(1L, progress.AllTimeBest!.Id);
        Assert.AreEqual(2L, progress.SeasonBest!.Id);
        Assert.AreEqual(1, progress.Count);
    }

    private static readonly int[] comparisonYears = new[]
    {
        2010,
        2015,
        2020,
        2024
    };
    private static readonly int[] expectedComparisonYears = new[] { 2015, 2020, 2024, 2026 };

    private static readonly int[] expectedProgressYears = [2015, 2020, 2024];

    [TestMethod]
    public void ProgressComparisonLimitsYearsBeforeDiscardingInvalidOnlySeasons()
    {
        var rows = comparisonYears.Select(y => new Result { AthleteId = 1, DisciplineId = 1, Date = $"{y}-06-01", Value = 12 }).ToList();
        rows.Add(new Result { AthleteId = 1, DisciplineId = 1, Date = "2026-06-01", Value = 0, Status = "dns" });
        Assert.AreSequenceEqual(comparisonYears, StatisticsRules.Comparison(rows, 1, DisciplineCatalog.Find(1)!).Select(x => x.Year).ToArray());
        Assert.AreSequenceEqual(expectedProgressYears, StatisticsRules.ProgressComparison(rows, 1, DisciplineCatalog.Find(1)!).Select(x => x.Year).ToArray());
    }

    [TestMethod]
    public void SkillCutoffSwitchesToUpdatedThresholds()
    {
        Assert.AreEqual("A", SkillLimits.CalculateMark(6.95, 1, 2016, new DateOnly(2025, 12, 31), true, null));
        Assert.AreEqual("B", SkillLimits.CalculateMark(6.95, 1, 2017, new DateOnly(2026, 1, 1), true, null));
        Assert.AreEqual("A", SkillLimits.CalculateMark(27.3, 4, 2018, new DateOnly(2026, 1, 1), true, null));
        Assert.IsNull(SkillLimits.CalculateMark(27.3, 4, 2017, new DateOnly(2025, 12, 31), true, null));
        Assert.AreEqual("B", SkillLimits.CalculateMark(4.2, 26, 2018, new DateOnly(2026, 1, 1), false, 2));
        Assert.AreEqual(4.7, SkillLimits.ForDiscipline(26, 2018, 2026)!.A);
    }
}
