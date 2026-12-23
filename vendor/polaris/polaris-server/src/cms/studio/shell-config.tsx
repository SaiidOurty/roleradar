// Site-specific parts of the Studio shell: the brand mark and the menu. StudioShell itself is shared.
import { settings } from "@cms/settings";
import type { StudioIconName } from "@cms/components/studio/icons";

export const BRAND_ICON = "/_polaris/polaris.svg";

/** The one colour of this admin. Every tint, in light and dark, is worked out from it in studio/theme.ts. */
export const BRAND_COLOR = settings.site.color;

export interface NavItem {
  href: string;
  label: string;
  icon: StudioIconName;
}

export const NAV: { group: string; items: NavItem[] }[] = [
  {
    group: "Content",
    items: [
      { href: "", label: "Dashboard", icon: "dashboard" },
      { href: "/articles", label: "Articles", icon: "articles" },
      { href: "/media", label: "Media", icon: "media" },
    ],
  },
  {
    group: "SEO",
    items: [
      { href: "/seo", label: "SEO audit", icon: "star" },
      { href: "/search", label: "Search growth", icon: "search" },
      { href: "/redirects", label: "Redirects", icon: "reply" },
    ],
  },
  {
    group: "Links",
    items: [
      { href: "/links", label: "Link Genius", icon: "links" },
      { href: "/manager", label: "Link Manager", icon: "manager" },
      { href: "/visualizer", label: "Visualizer", icon: "visualizer" },
    ],
  },
  {
    group: "Distribution",
    items: [
      { href: "/indexnow", label: "IndexNow", icon: "indexnow" },
      { href: "/indexing", label: "Indexing", icon: "indexing" },
    ],
  },
  {
    group: "System",
    items: [
      { href: "/api", label: "API keys", icon: "keys" },
      { href: "/import", label: "Import", icon: "download" },
      { href: "/backups", label: "Backups", icon: "backups" },
      { href: "/security", label: "Security", icon: "lock" },
    ],
  },
];
