namespace Polaris.Cms.Blazor;

/// <summary>Settings from the "Polaris" section of appsettings.json or from AddPolaris(o => …).</summary>
public sealed class PolarisOptions
{
    /// <summary>Address of the Polaris server as this app reaches it, for example http://polaris:4321.</summary>
    public string ServerUrl { get; set; } = "";

    /// <summary>The server's POLARIS_CONTENT_KEY, if it has one.</summary>
    public string? ContentKey { get; set; }

    /// <summary>
    /// How long posts are kept in memory. Saving in the admin empties the memory at once; this is the longest wait
    /// for scheduled posts, and for changes when several copies of the site run.
    /// </summary>
    public TimeSpan CacheFor { get; set; } = TimeSpan.FromSeconds(60);

    /// <summary>How long to wait for the Polaris server before giving up.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(10);
}
