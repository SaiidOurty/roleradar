namespace RoleRadar.Infrastructure.Ingestion;

/// <summary>
/// Whether this copy of the app has finished starting (round 4, PR 08): <see cref="SnapshotWarmUp"/> has tried to build
/// the analysis, so the first visitor doesn't wait for it. /health answers 503 until then, so during a rolling deploy
/// the new copy gets no traffic until it is warm. A failed build still counts as finished: the pages then say the data
/// can't be shown, as they would at any other time, rather than the copy never coming up.
/// </summary>
public sealed class StartupReadiness(bool ready)
{
    private volatile bool _ready = ready;

    public bool IsReady => _ready;

    public void MarkReady() => _ready = true;
}
