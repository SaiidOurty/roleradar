namespace RoleRadar.Infrastructure.Places;

/// <summary>
/// Who a place lookup is for, so <see cref="VisitorCallBudget"/> can give each visitor a share of the postcodes.io calls
/// (#63). The web app makes it the client's IP address for a request and leaves a fresh key per circuit on an
/// interactive page; anything else (a background job) gets a key of its own per scope.
/// </summary>
public sealed record VisitorKey(string Value)
{
    public VisitorKey() : this($"scope:{Guid.NewGuid():N}") { }
}
