namespace RoleRadar.Infrastructure.Data;

/// <summary>
/// One run of a background step that works through adverts in batches: reading advert details (round 3, PR 01), and
/// checking advert pages (PR 02). Kept so /status can show how far each has got and why a run stopped, which the logs
/// alone hid.
/// </summary>
public sealed class StepRun
{
    public const string Details = "details";
    public const string Pages = "pages";

    /// <summary>Longest <see cref="Stopped"/> kept.</summary>
    public const int StoppedMaxLength = 200;

    public int Id { get; set; }

    /// <summary><see cref="Details"/> or <see cref="Pages"/>.</summary>
    public string Step { get; set; } = "";

    public DateTimeOffset StartedAt { get; set; }
    public DateTimeOffset FinishedAt { get; set; }

    /// <summary>Adverts due when the run started.</summary>
    public int Due { get; set; }

    /// <summary>Adverts read, or pages checked, successfully.</summary>
    public int Done { get; set; }

    /// <summary>Adverts closed by the run (the board no longer has the job, or its page has gone).</summary>
    public int Closed { get; set; }

    /// <summary>Calls that failed or said nothing (rate limited, blocked, timed out), retries included.</summary>
    public int Failed { get; set; }

    /// <summary>Why the run ended before reaching every due advert, in plain words; null when it finished them all.</summary>
    public string? Stopped { get; set; }
}

