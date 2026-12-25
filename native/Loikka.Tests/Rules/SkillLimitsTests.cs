using Loikka.Core.Data;
using Loikka.Core.Models;
using Loikka.Core.Rules;

namespace Loikka.Tests.Rules;

[TestClass]
public sealed class SkillLimitsTests
{
    [TestMethod]
    [DataRow(26L, 2017, 2025, 5.3, 2.0, 1.0, 3.0)]
    [DataRow(27L, 2017, 2025, 12.0, 0.6, 0.5, 0.7)]
    [DataRow(28L, 2017, 2025, 13.5, 400.0, 300.0, 500.0)]
    [DataRow(29L, 2017, 2025, 10.5, 2.5, 2.0, 3.0)]
    [DataRow(26L, 2018, 2026, 4.7, 2.0, 1.0, 3.0)]
    [DataRow(27L, 2018, 2026, 10.0, 0.6, 0.5, 0.7)]
    [DataRow(28L, 2018, 2026, 10.0, 400.0, 300.0, 500.0)]
    [DataRow(29L, 2018, 2026, 9.0, 2.5, 2.0, 3.0)]
    [DataRow(27L, 2012, 2025, 27.0, 0.6, 0.5, 0.75)]
    [DataRow(28L, 2012, 2025, 29.0, 400.0, 300.0, 500.0)]
    [DataRow(29L, 2012, 2025, 27.0, 2.5, 2.0, 3.0)]
    [DataRow(27L, 2010, 2025, 28.0, 0.75, 0.6, 1.0)]
    public void WeightedMarksRequireMatchingKnownWeight(long disciplineId, int birthYear, int year,
        double value, double matchingWeight, double lighterWeight, double heavierWeight)
    {
        var date = new DateOnly(year, 6, 1);
        Assert.AreEqual("A", SkillLimits.CalculateMark(value, disciplineId, birthYear, date, false, matchingWeight));
        Assert.IsNull(SkillLimits.CalculateMark(value, disciplineId, birthYear, date, false, lighterWeight));
        Assert.IsNull(SkillLimits.CalculateMark(value, disciplineId, birthYear, date, false, heavierWeight));
        Assert.IsNull(SkillLimits.CalculateMark(value, disciplineId, birthYear, date, false, null));
    }

    [TestMethod]
    [DataRow(4.7, "A")]
    [DataRow(4.2, "B")]
    [DataRow(3.8, "C")]
    [DataRow(3.79, null)]
    public void MatchingWeightKeepsThresholdBoundaries(double value, string? expected)
    {
        Assert.AreEqual(expected, SkillLimits.CalculateMark(value, 26, 2018, new DateOnly(2026, 1, 1), false, 2));
    }

    [TestMethod]
    [DataRow(1L, 7.2, true, "A")]
    [DataRow(1L, 7.35, true, "B")]
    [DataRow(1L, 7.8, true, "C")]
    [DataRow(1L, 7.81, true, null)]
    [DataRow(22L, 3.3, false, "A")]
    [DataRow(22L, 3.1, false, "B")]
    [DataRow(22L, 2.85, false, "C")]
    [DataRow(22L, 2.84, false, null)]
    [DataRow(16L, 13.2, true, "A")]
    [DataRow(36L, 380.0, true, "A")]
    [DataRow(31L, 400.0, false, "A")]
    public void NonWeightedMarksKeepThresholdsAndComparisonDirection(long disciplineId, double value,
        bool lowerIsBetter, string? expected)
    {
        var date = new DateOnly(2026, 1, 1);
        Assert.AreEqual(expected, SkillLimits.CalculateMark(value, disciplineId, 2018, date, lowerIsBetter, null));
        Assert.AreEqual(expected, SkillLimits.CalculateMark(value, disciplineId, 2018, date, lowerIsBetter, 2));
    }

    [TestMethod]
    [DataRow(2018, 2025, 2.0, null)]
    [DataRow(2016, 2025, 2.0, "A")]
    [DataRow(2015, 2025, 2.0, "A")]
    [DataRow(2014, 2025, 2.0, "A")]
    [DataRow(2013, 2025, 2.0, null)]
    [DataRow(2012, 2025, 2.0, null)]
    [DataRow(2012, 2025, 2.5, "B")]
    [DataRow(2011, 2025, 3.0, "B")]
    [DataRow(2010, 2025, 3.0, "C")]
    [DataRow(2009, 2025, 3.0, null)]
    [DataRow(2008, 2025, 3.0, null)]
    [DataRow(2017, 2026, 2.0, "A")]
    [DataRow(2013, 2026, 3.0, null)]
    [DataRow(2019, 2027, 2.0, "A")]
    public void WeightedMarksKeepAgeSeriesAndDatasetSelection(int birthYear, int year, double weight, string? expected)
    {
        Assert.AreEqual(expected, SkillLimits.CalculateMark(9, 26, birthYear, new DateOnly(year, 1, 1), false, weight));
    }

    [TestMethod]
    public void MissingDisciplineMappingDoesNotAwardMark()
    {
        Assert.IsNull(SkillLimits.CalculateMark(100, 30, 2018, new DateOnly(2026, 1, 1), false, null));
        Assert.IsNull(SkillLimits.CalculateMark(100, 999, 2018, new DateOnly(2026, 1, 1), false, 2));
    }

    [TestMethod]
    public void ThresholdLookupStillWorksWithoutResultWeight()
    {
        Assert.AreEqual(new SkillLimit(5.3, 4.7, 4.2), SkillLimits.ForDiscipline(26, 2017, 2025));
        Assert.AreEqual(new SkillLimit(4.7, 4.2, 3.8), SkillLimits.ForDiscipline(26, 2018, 2026));
        Assert.AreEqual(new SkillLimit(5.8, 5.2, 4.6), SkillLimits.ForDiscipline(26, 2017, 2026));
    }

    [TestMethod]
    [DataRow(2025, "T", 120)]
    [DataRow(2025, "P", 120)]
    [DataRow(2026, "T", 94)]
    [DataRow(2026, "P", 94)]
    public void EveryPublishedEventIsSelectableAndAwardsAllThreeExactBoundaries(int year, string gender, int expected)
    {
        int count = 0;
        for (int age = 8; age <= 15; age++)
        {
            var athlete = new Athlete { BirthYear = year - age, Gender = gender };
            var selectable = DisciplineCatalog.ForAgeCategory(gender + age, year);
            foreach (var d in DisciplineCatalog.All)
            {
                var limits = SkillLimits.ForDiscipline(d.Id, athlete.BirthYear, year, gender);
                if (limits is null) continue;
                count++;
                Assert.Contains(d, selectable);
                bool boy = gender == "P";
                double? weight = d.Id switch
                {
                    26 => age <= 9 ? 2 : age <= 11 ? (boy ? 2.5 : 2) : age <= 13 ? (boy ? 3 : 2.5) : (boy ? 4 : 3),
                    27 => age >= 14 ? (boy ? 1 : 0.75) : boy && age >= 12 ? 0.75 : 0.6,
                    28 => boy && age >= 14 ? 600 : 400,
                    29 => age >= 14 ? (boy ? 4 : 3) : boy && age >= 12 ? 3 : 2.5,
                    _ => null
                };
                var row = new Result { Date = $"{year}-06-01", DisciplineId = d.Id, Type = "competition", EquipmentWeight = weight };
                string? Mark(double v) => SkillLimits.ForResult(row with { Value = v }, athlete, d);
                Assert.AreEqual("A", Mark(limits.A));
                Assert.AreEqual("B", Mark(limits.B));
                Assert.AreEqual("C", Mark(limits.C));
                Assert.IsNull(Mark(d.LowerIsBetter ? Math.BitIncrement(limits.C) : Math.BitDecrement(limits.C)));
            }
        }
        Assert.AreEqual(expected, count);
    }

    [TestMethod]
    public void OfficialValuesAreSpecificToEventYearAndSeries()
    {
        Assert.AreEqual(new SkillLimit(260, 290, 330), SkillLimits.ForDiscipline(35, 2016, 2025));
        Assert.AreEqual(new SkillLimit(780, 890, 990), SkillLimits.ForDiscipline(37, 2012, 2025));
        Assert.AreEqual(new SkillLimit(460, 490, 520), SkillLimits.ForDiscipline(12, 2010, 2025));
        Assert.AreEqual(new SkillLimit(1170, 1260, 1380), SkillLimits.ForDiscipline(38, 2010, 2025));
        Assert.AreEqual(new SkillLimit(390, 415, 450), SkillLimits.ForDiscipline(55, 2011, 2025));
        Assert.AreEqual(new SkillLimit(3.9, 3.65, 3.35), SkillLimits.ForDiscipline(22, 2016, 2026));
        Assert.AreEqual(new SkillLimit(339, 360, 386), SkillLimits.ForDiscipline(11, 2014, 2026));
        Assert.AreEqual(new SkillLimit(329, 348, 370), SkillLimits.ForDiscipline(11, 2013, 2026));
        Assert.AreEqual(new SkillLimit(8.4, 8.85, 9.35), SkillLimits.ForDiscipline(2, 2013, 2026, "P"));
        Assert.AreEqual(new SkillLimit(350, 388, 445), SkillLimits.ForDiscipline(36, 2017, 2026));
        Assert.IsNull(SkillLimits.ForDiscipline(1, 2016, 2024));
        Assert.IsNull(SkillLimits.ForDiscipline(22, 2000, 2013));
        Assert.IsNull(SkillLimits.ForDiscipline(22, 2012, 2026));
        Assert.IsNull(SkillLimits.ForDiscipline(22, 2009, 2025));
        Assert.AreEqual("P12", AgeRules.DisplayCategory(2013, 2025, "P"));
        Assert.AreEqual("M17", AgeRules.DisplayCategory(2010, 2026, "P"));
        Assert.AreEqual("M19", AgeRules.DisplayCategory(2008, 2026, "P"));
        Assert.AreEqual("M22", AgeRules.DisplayCategory(2004, 2026, "P"));
        Assert.AreEqual("M", AgeRules.DisplayCategory(2003, 2026, "P"));
        Assert.DoesNotContain(x => x.Id == 9, DisciplineCatalog.ForAgeCategory("T11", 2025));
        Assert.DoesNotContain(x => x.Id == 10, DisciplineCatalog.ForAgeCategory("T11", 2026));
    }

    [TestMethod]
    public void WindTrainingAndHurdleConditionsUseTheEventYear()
    {
        var athlete = new Athlete { BirthYear = 2014, Gender = "T" };
        var d = DisciplineCatalog.Find(16)!;
        var row = new Result { Date = "2026-12-31", Type = "competition", Value = 11.2, DisciplineId = 16, HurdleHeight = 76.2, HurdleSpacing = 7.5 };
        Assert.AreEqual("A", SkillLimits.ForResult(row, athlete, d));
        Assert.IsNull(SkillLimits.ForResult(row with { HurdleHeight = 60 }, athlete, d));
        Assert.IsNull(SkillLimits.ForResult(row with { HurdleSpacing = 6.5 }, athlete, d));
        Assert.IsNull(SkillLimits.ForResult(row with { Type = "training" }, athlete, d));
        var next = row with { Date = "2027-01-01" };
        Assert.IsNull(SkillLimits.ForResult(next, athlete, d));
        Assert.AreEqual("B", SkillLimits.ForResult(next with { Wind = 2 }, athlete, d));
        Assert.AreEqual("B", SkillLimits.ForResult(next with { CompetitionLevel = "hallikisat" }, athlete, d));
        Assert.IsNull(SkillLimits.ForResult(next with { Wind = 2.1 }, athlete, d));
        Assert.IsFalse(RecordRules.IsEligible(next, athlete with { BirthYear = 2015 }, d));
        Assert.IsTrue(RecordRules.IsEligible(next, athlete with { BirthYear = 2016 }, d));
    }
}
