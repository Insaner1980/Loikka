namespace Loikka.Infrastructure.Database;

// An import can give the id of one athlete to another, and it keeps the creation time of the replaced row.
// The name and the birth year therefore decide who an athlete is.
internal readonly record struct AthleteIdentity(string? FirstName, string? LastName, string? BirthYear, string? CreatedAt)
{
    public T? FindIn<T>(IEnumerable<T> athletes, T? sameId, Func<T, AthleteIdentity> identify) where T : class
    {
        var wanted = this;
        bool SameName(T row) => identify(row) with { CreatedAt = wanted.CreatedAt } == wanted;
        if (sameId != null && SameName(sameId)) return sameId;
        var matches = athletes.Where(SameName).ToList();
        return matches.Find(row => identify(row) == wanted) ?? matches.FirstOrDefault()
            ?? (sameId != null && IsRenamed(identify(sameId)) ? sameId : null);
    }

    private bool IsRenamed(AthleteIdentity other) =>
        (string.IsNullOrEmpty(CreatedAt) || CreatedAt == other.CreatedAt) && BirthYear == other.BirthYear &&
        (FirstName == other.FirstName || LastName == other.LastName);
}
