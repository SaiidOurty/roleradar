using RoleRadar.Core;

namespace RoleRadar.Infrastructure.Sources;

public interface IJobSource
{
    JobSource Source { get; }
    bool IsConfigured { get; }
    Task<IReadOnlyList<JobListing>> SearchAsync(string keywords, string? location, CancellationToken ct);
}
