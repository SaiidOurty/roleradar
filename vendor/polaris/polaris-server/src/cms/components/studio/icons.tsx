/** 24px line icons for the Studio (1.5 stroke, currentColor). Paths drawn for this project. */
const PATHS = {
  dashboard: "M4 4h7v9H4zM13 4h7v5h-7zM13 11h7v9h-7zM4 15h7v5H4z",
  lock: "M6 11h12v9H6zM8.5 11V8a3.5 3.5 0 0 1 7 0v3M12 14.5v2",
  articles: "M7 3h7l5 5v13H7zM14 3v5h5M10 12h6M10 16h6",
  media: "M4 5h16v14H4zM4 15l4.5-4.5 4 4 2.5-2.5L20 17M15.5 9.5h.01",
  comments: "M4 5h16v11H9l-5 4z",
  links: "M10 14a4 4 0 0 0 5.66 0l3-3a4 4 0 0 0-5.66-5.66l-1 1M14 10a4 4 0 0 0-5.66 0l-3 3a4 4 0 0 0 5.66 5.66l1-1",
  manager: "M5 6h4v4H5zM15 4h4v4h-4zM15 16h4v4h-4zM9 8l6-2M9 8l6 10",
  visualizer: "M12 4v5M12 9l-6 6M12 9l6 6M10 2h4v4h-4zM4 15h4v4H4zM16 15h4v4h-4z",
  ads: "M4 10v4h3l6 4V6L7 10zM16 9a4 4 0 0 1 0 6M18.5 6.5a8 8 0 0 1 0 11",
  keys: "M14.5 9.5a4 4 0 1 1-1.2-2.8M14.5 9.5 21 16v3h-3v-2h-2v-2h-2l-1.2-1.2",
  backups: "M12 3l8 3v6c0 4.5-3.4 8-8 9-4.6-1-8-4.5-8-9V6zM8.5 12l2.5 2.5 4.5-5",
  indexnow: "M13 3 5 13h6l-1 8 8-10h-6z",
  indexing: "M10.5 17a6.5 6.5 0 1 1 0-13 6.5 6.5 0 0 1 0 13zM15.5 15.5 20 20M8 10.5l2 2 3.5-3.5",
  external: "M14 4h6v6M20 4l-9 9M18 14v6H4V6h6",
  logout: "M10 4H5v16h5M14 8l4 4-4 4M18 12H9",
  plus: "M12 5v14M5 12h14",
  search: "M10.5 17a6.5 6.5 0 1 1 0-13 6.5 6.5 0 0 1 0 13zM15.5 15.5 20 20",
  check: "M5 12.5 10 17 19 7",
  close: "M6 6l12 12M18 6 6 18",
  trash: "M4 7h16M9 7V4h6v3M6 7l1 13h10l1-13M10 11v6M14 11v6",
  eye: "M2.5 12S6 5 12 5s9.5 7 9.5 7-3.5 7-9.5 7-9.5-7-9.5-7zM12 15a3 3 0 1 0 0-6 3 3 0 0 0 0 6z",
  eyeOff: "M3 3l18 18M10.6 5.1A9.8 9.8 0 0 1 12 5c6 0 9.5 7 9.5 7a16 16 0 0 1-3 3.7M6.6 6.6C3.9 8.4 2.5 12 2.5 12s3.5 7 9.5 7a9.3 9.3 0 0 0 4.4-1.1M9.9 9.9a3 3 0 0 0 4.2 4.2",
  refresh: "M20 11a8 8 0 0 0-14.7-4.4L4 8M4 4v4h4M4 13a8 8 0 0 0 14.7 4.4L20 16M20 20v-4h-4",
  copy: "M8 8h12v12H8zM16 8V4H4v12h4",
  upload: "M12 16V4M7 9l5-5 5 5M4 16v4h16v-4",
  download: "M12 4v12M7 11l5 5 5-5M4 16v4h16v-4",
  restore: "M4 12a8 8 0 1 0 2.4-5.7L4 8.6M4 4v4.6h4.6",
  chevronLeft: "M15 6l-6 6 6 6",
  chevronRight: "M9 6l6 6-6 6",
  chevronDown: "M6 9l6 6 6-6",
  star: "M12 4l2.4 5 5.6.6-4.2 3.8 1.2 5.5L12 16.2 7 18.9l1.2-5.5L4 9.6 9.6 9z",
  pin: "M9 4h6l-1 6 3 3H7l3-3zM12 13v7",
  reply: "M10 8 5 12l5 4M5 12h9a5 5 0 0 1 5 5v1",
  bold: "M7 5h6a3.5 3.5 0 0 1 0 7H7zM7 12h7a3.5 3.5 0 0 1 0 7H7z",
  italic: "M11 5h7M6 19h7M14 5l-4 14",
  h2: "M4 6v12M11 6v12M4 12h7M15 10a2.5 2.5 0 1 1 4 2l-4 6h5",
  h3: "M4 6v12M11 6v12M4 12h7M15 7h5l-3 4a3 3 0 1 1-2 5",
  list: "M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01",
  listOrdered: "M10 6h10M10 12h10M10 18h10M4 5l1.5-1V9M4 13.5a1.5 1.5 0 0 1 3 0c0 1-3 2.5-3 3.5h3",
  quote: "M6 16c-1.5 0-2-1-2-2.5C4 10 6 8 8 7M14 16c-1.5 0-2-1-2-2.5 0-3.5 2-5.5 4-6.5",
  code: "M9 8l-4 4 4 4M15 8l4 4-4 4",
  link: "M10 14a4 4 0 0 0 5.66 0l3-3a4 4 0 0 0-5.66-5.66l-1 1M14 10a4 4 0 0 0-5.66 0l-3 3a4 4 0 0 0 5.66 5.66l1-1",
  image: "M4 5h16v14H4zM4 15l4.5-4.5 4 4 2.5-2.5L20 17M15.5 9.5h.01",
  table: "M4 5h16v14H4zM4 10h16M4 15h16M10 5v14",
  chart: "M4 20V4M4 20h16M8 16v-5M12 16V8M16 16v-3M20 16V6",
  codeBlock: "M4 5h16v14H4zM9 10l-2 2 2 2M15 10l2 2-2 2",
  divider: "M4 12h16",
  calendar: "M4 6h16v14H4zM4 10h16M8 3v4M16 3v4",
  crop: "M12 20v-8m0 0c0-3.5-2.6-6-6.5-6 0 3.6 2.6 6 6.5 6Zm0 0c0-3 2.2-5.2 5.8-5.2 0 3.1-2.3 5.2-5.8 5.2ZM7 20h10",
  zone: "M4 7.5 9 5l6 2.5L20 5v11.5L15 19l-6-2.5L4 19zM9 5v11.5M15 7.5V19",
  tool: "M14.5 4.5 19.5 9.5M17 7l-6.5 6.5m0 0-2.2-.4-3.1 3.1a2 2 0 0 0 0 2.8l.8.8a2 2 0 0 0 2.8 0l3.1-3.1-.4-2.2Z",
  warning: "M12 4 2.5 20h19zM12 10v4M12 17h.01",
  menu: "M4 7h16M4 12h16M4 17h16",
  arrow: "M5 12h14M13.5 6.5 19 12l-5.5 5.5",
  side: "M3.5 5h17v14h-17zM9.5 5v14",
  look: "M12 3.8a8.2 8.2 0 1 0 0 16.4c1.6 0 2-1 1.5-2.1-.7-1.5.2-2.9 1.9-2.9h1.8c2 0 3-1.3 3-3.2 0-4.5-3.6-8.2-8.2-8.2M7.8 11.5v.01M10.5 7.8v.01M15 8.3v.01",
  sun: "M12 15.8a3.8 3.8 0 1 0 0-7.6 3.8 3.8 0 0 0 0 7.6M12 3v2M12 19v2M3 12h2M19 12h2M5.6 5.6 7 7M17 17l1.4 1.4M18.4 5.6 17 7M7 17l-1.4 1.4",
  moon: "M19.5 14.2A8 8 0 0 1 9.8 4.5a8 8 0 1 0 9.7 9.7",
  system: "M3.5 5h17v11h-17zM9 20h6M12 16v4",
} as const;

export type StudioIconName = keyof typeof PATHS;

export function Icon({ name, size = 16, className = "" }: { name: StudioIconName; size?: number; className?: string }) {
  return (
    <svg
      aria-hidden
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.6}
      strokeLinecap="round"
      strokeLinejoin="round"
      className={`shrink-0 ${className}`}
    >
      <path d={PATHS[name]} />
    </svg>
  );
}
