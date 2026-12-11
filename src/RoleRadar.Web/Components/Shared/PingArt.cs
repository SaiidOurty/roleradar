namespace RoleRadar.Web.Components.Shared;

public enum PingPose { Happy, Wave, Scan, Think, Read, Cheer, Oops, Sleep }

/// <summary>
/// Ping, Role Radar's one character: a round teal radar creature with an antenna blip.
/// One body for every pose; poses change only eyes, mouth, arms and props. Inline SVG strings,
/// so pages, the favicon and any future share images all draw from the same source.
/// </summary>
public static class PingArt
{
    private const string Body = "#2fb3b8", Shade = "#23999e", Belly = "#e8fafa", Ink = "#22214a",
        Cheek = "#ff9db0", Blip = "#ffc83d", Paper = "#ffffff", Line = "#c9d6f0", Accent = "#5b32d6";

    private static string Eyes(PingPose pose) => pose switch
    {
        PingPose.Think or PingPose.Oops =>
            $"""<circle cx="84" cy="104" r="6.5" fill="{Ink}"/><circle cx="116" cy="104" r="6.5" fill="{Ink}"/><circle cx="86.5" cy="101.5" r="2.2" fill="#fff"/><circle cx="118.5" cy="101.5" r="2.2" fill="#fff"/>""",
        PingPose.Sleep =>
            $"""<path d="M75 106q9 6 18 0M107 106q9 6 18 0" stroke="{Ink}" stroke-width="4.6" stroke-linecap="round" fill="none"/>""",
        _ =>
            $"""<path class="ping-eyes" d="M75 107q9-10 18 0M107 107q9-10 18 0" stroke="{Ink}" stroke-width="5" stroke-linecap="round" fill="none"/>""",
    };

    private static string Mouth(PingPose pose) => pose switch
    {
        PingPose.Cheer => $"""<path d="M91 126q9 13 18 0z" fill="{Ink}"/>""",
        PingPose.Oops => $"""<path d="M92 131q8-7 16 0" stroke="{Ink}" stroke-width="3.6" stroke-linecap="round" fill="none"/>""",
        PingPose.Sleep => $"""<circle cx="100" cy="128" r="3.2" fill="{Ink}"/>""",
        PingPose.Think => $"""<path d="M94 128h12" stroke="{Ink}" stroke-width="3.6" stroke-linecap="round"/>""",
        _ => $"""<path d="M92 125q8 8 16 0" stroke="{Ink}" stroke-width="3.6" stroke-linecap="round" fill="none"/>""",
    };

    private static string Arms(PingPose pose)
    {
        string Arm(double cx, double cy, double rot) =>
            $"""<ellipse cx="{cx}" cy="{cy}" rx="12.5" ry="20" transform="rotate({rot} {cx} {cy})" fill="{Shade}"/>""";
        var left = Arm(36, 150, 22);
        var right = Arm(164, 150, -22);
        var rightUp = $"""<g class="ping-wave">{Arm(166, 106, 32)}</g>""";
        var leftUp = Arm(34, 106, -32);
        return pose switch
        {
            PingPose.Wave => left + rightUp,
            PingPose.Cheer => leftUp + Arm(166, 106, 32),
            PingPose.Think => left + Arm(122, 146, -62),
            PingPose.Read => "",
            _ => left + right,
        };
    }

    private static string Props(PingPose pose) => pose switch
    {
        PingPose.Read =>
            $"""<rect x="56" y="140" width="88" height="56" rx="10" fill="{Paper}"/><path d="M68 156h48M68 168h64M68 180h40" stroke="{Line}" stroke-width="5" stroke-linecap="round"/><circle cx="128" cy="156" r="5" fill="{Accent}"/><ellipse cx="58" cy="166" rx="11" ry="14" fill="{Shade}"/><ellipse cx="142" cy="166" rx="11" ry="14" fill="{Shade}"/>""",
        PingPose.Cheer =>
            $"""<path d="M30 60l4 9 10 1-8 6 3 10-9-6-9 6 3-10-8-6 10-1z" fill="{Blip}"/><path d="M172 58l3 7 8 1-6 5 2 8-7-5-7 5 2-8-6-5 8-1z" fill="{Blip}"/>""",
        PingPose.Oops => $"""<path d="M152 78q6 10 0 14q-6-4 0-14z" fill="#8fd3ff"/>""",
        PingPose.Think => $"""<circle cx="152" cy="62" r="5" fill="{Ink}" opacity=".18"/><circle cx="166" cy="44" r="8" fill="{Ink}" opacity=".18"/>""",
        PingPose.Sleep => $"""<text x="146" y="62" font-family="system-ui,sans-serif" font-weight="800" font-size="22" fill="{Ink}" opacity=".55">z</text>""",
        PingPose.Scan =>
            $"""<g class="ping-rings" fill="none" stroke="{Body}" stroke-linecap="round"><path d="M82 24a18 18 0 0 1 36 0" stroke-width="4" opacity=".6"/><path d="M70 24a30 30 0 0 1 60 0" stroke-width="4" opacity=".32"/></g>""",
        _ => "",
    };

    /// <summary>The whole character. Width in px; the viewBox is 200 x 224.</summary>
    public static string Svg(PingPose pose = PingPose.Happy, int size = 200, string? title = "Ping, the Role Radar mascot")
    {
        var a11y = title is null ? "aria-hidden=\"true\"" : $"role=\"img\" aria-label=\"{System.Net.WebUtility.HtmlEncode(title)}\"";
        var name = pose.ToString().ToLowerInvariant();
        return $"""
            <svg xmlns="http://www.w3.org/2000/svg" viewBox="0 -14 200 224" width="{size}" height="{(int)Math.Round(size * 1.12)}" {a11y} class="ping ping--{name}">
            <ellipse cx="100" cy="202" rx="54" ry="7" fill="{Ink}" opacity=".08"/>
            <path d="M100 50V30" stroke="{Shade}" stroke-width="6" stroke-linecap="round"/>
            <circle class="ping-blip" cx="100" cy="24" r="9" fill="{Blip}"/>
            {(pose == PingPose.Scan ? Props(pose) : "")}
            <ellipse cx="72" cy="192" rx="18" ry="10" fill="{Shade}"/><ellipse cx="128" cy="192" rx="18" ry="10" fill="{Shade}"/>
            <g class="ping-body">
            <circle cx="100" cy="122" r="74" fill="{Body}"/>
            <path d="M30 145a74 74 0 0 0 140 0a84 64 0 0 1-140 0z" fill="{Shade}" opacity=".5"/>
            <ellipse cx="100" cy="160" rx="44" ry="30" fill="{Belly}"/>
            <path d="M78 176a26 26 0 0 1 44 0M88 176a14 14 0 0 1 24 0" stroke="{Body}" stroke-width="3" stroke-linecap="round" fill="none" opacity=".35"/>
            {Eyes(pose)}{Mouth(pose)}
            <circle cx="68" cy="124" r="9" fill="{Cheek}" opacity=".75"/><circle cx="132" cy="124" r="9" fill="{Cheek}" opacity=".75"/>
            </g>
            {Arms(pose)}{(pose == PingPose.Scan ? "" : Props(pose))}
            </svg>
            """;
    }

    /// <summary>Face only, with the antenna blip: the logo mark and favicon. Reads at 16 px.</summary>
    public static string FaceSvg(int size = 64) => $"""
        <svg xmlns="http://www.w3.org/2000/svg" viewBox="24 10 152 152" width="{size}" height="{size}" aria-hidden="true">
        <path d="M100 52V32" stroke="{Shade}" stroke-width="8" stroke-linecap="round"/><circle cx="100" cy="24" r="12" fill="{Blip}"/>
        <circle cx="100" cy="104" r="62" fill="{Body}"/>
        <path d="M74 103q10-11 20 0M106 103q10-11 20 0" stroke="{Ink}" stroke-width="6" stroke-linecap="round" fill="none"/>
        <circle cx="70" cy="122" r="10" fill="{Cheek}" opacity=".8"/><circle cx="130" cy="122" r="10" fill="{Cheek}" opacity=".8"/>
        <path d="M91 124q9 9 18 0" stroke="{Ink}" stroke-width="4.5" stroke-linecap="round" fill="none"/>
        </svg>
        """;

    /// <summary>The face as a data URI for the favicon.</summary>
    public static string FaceDataUri() =>
        "data:image/svg+xml," + Uri.EscapeDataString(FaceSvg(64).Replace("\n", "").Replace("        ", ""));
}
