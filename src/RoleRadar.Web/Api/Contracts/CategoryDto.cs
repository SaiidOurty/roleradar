using RoleRadar.Core;

namespace RoleRadar.Web.Api.Contracts;

/// <summary>A tracked category as /api/categories returns it: its key for the other endpoints, its name, and the job-board searches behind it.</summary>
public sealed record CategoryDto(string Key, string Name, IReadOnlyList<string> Searches)
{
    public static CategoryDto From(JobCategory c) => new(c.Key, c.Name, c.Searches);
}
