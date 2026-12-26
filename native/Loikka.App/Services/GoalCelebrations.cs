using System.Text.Json;
using Loikka_App.Pages;

namespace Loikka_App.Services;

public sealed class GoalCelebrations
{
    private readonly AppSession session;
    private readonly HashSet<long> celebrated = [];
    public GoalCelebrations(AppSession session) => this.session = session;
    public async Task Initialize(Dictionary<string, JsonElement> preferences)
    {
        celebrated.Clear();
        if (preferences.TryGetValue("loikka-celebrated-goals", out var value))
        {
            foreach (var id in value.EnumerateArray()) celebrated.Add(id.GetInt64());
        }
        else
        {
            foreach (var goal in await session.Run(db => db.GetGoalsAsync())) if (goal.Status == "achieved") celebrated.Add(goal.Id);
            await Save();
        }
    }
    private Task Save() => session.SetPreference("loikka-celebrated-goals", celebrated.Order().ToArray());
    public async Task ShowNew()
    {
        var goals = await session.Run(db => db.GetGoalsAsync());
        var achieved = goals.Where(g => g.Status == "achieved" && !celebrated.Contains(g.Id)).ToList();
        if (achieved.Count == 0) return;
        var (athletes, disciplines) = await session.Run(async db => (await db.GetAthletesAsync(), await db.GetDisciplinesAsync()));
        var text = string.Join("\n\n", achieved.Select(g =>
        {
            var athlete = athletes.FirstOrDefault(a => a.Id == g.AthleteId); var discipline = disciplines.FirstOrDefault(d => d.Id == g.DisciplineId);
            return $"{Ui.Name(athlete)}: {discipline?.Name} {(discipline is null ? g.TargetValue.ToString() : Ui.Value(g.TargetValue, discipline))}";
        }));
        foreach (var goal in achieved) celebrated.Add(goal.Id);
        await Save();
        await session.Notify("Tavoite saavutettu!", text);
    }
}
