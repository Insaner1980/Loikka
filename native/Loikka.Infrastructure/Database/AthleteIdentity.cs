namespace Loikka.Infrastructure.Database;

// Imports can reassign local IDs. Use creation time to distinguish namesakes before falling back to the ID.
internal readonly record struct AthleteIdentity(string? FirstName, string? LastName, string? BirthYear, string? CreatedAt)
{
    public T? FindIn<T>(IEnumerable<T> athletes, T? sameId, Func<T, AthleteIdentity> identify) where T : class
    {
        var wanted = this;
        bool SameName(T row) => identify(row) with { CreatedAt = wanted.CreatedAt } == wanted;
        var matches = athletes.Where(SameName).ToList();
        var exact = matches.Where(row => identify(row) == wanted).Take(2).ToList();
        if (exact.Count == 1) return exact[0];
        if (sameId != null && SameName(sameId)) return sameId;
        if (matches.Count == 1) return matches[0];
        return sameId != null && IsRenamed(identify(sameId)) ? sameId : null;
    }

    private bool IsRenamed(AthleteIdentity other) =>
        (string.IsNullOrEmpty(CreatedAt) || CreatedAt == other.CreatedAt) && BirthYear == other.BirthYear &&
        (FirstName == other.FirstName || LastName == other.LastName);
}
