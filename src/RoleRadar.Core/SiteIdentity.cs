namespace RoleRadar.Core;

/// <summary>
/// Who Role Radar is and who runs it (#190): shown on the About, Contact, Privacy and Terms pages, in the contact form's
/// email and in the Organization structured data. Scentro runs it, as it runs its other sites.
/// </summary>
public static class SiteIdentity
{
    public const string Name = "Role Radar";

    /// <summary>Who runs the site and is its data controller.</summary>
    public const string Operator = "Scentro";

    /// <summary>The inbox people write to, and where the contact form delivers.</summary>
    public const string ContactEmail = "hello@roleradar.uk";
}
