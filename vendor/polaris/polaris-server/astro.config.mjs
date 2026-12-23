import { defineConfig } from "astro/config";
import node from "@astrojs/node";
import react from "@astrojs/react";
import tailwindcss from "@tailwindcss/vite";

// Everything is rendered per request. The site in front of this server passes these addresses through:
// /studio, /_polaris (the admin's own files), /api/cms, /api/mcp, /api/cron and /media.
export default defineConfig({
  trailingSlash: "ignore",
  output: "server",
  adapter: node({ mode: "standalone" }),
  integrations: [react({ include: ["src/cms/**/*.tsx"] })],
  // The admin's CSP allows no inline styles or scripts from the build.
  build: { inlineStylesheets: "never", assets: "_polaris" },
  devToolbar: { enabled: false },
  // Every write checks the session and its origin itself; agents upload files without an Origin header.
  security: { checkOrigin: false },
  vite: { plugins: [tailwindcss()], build: { assetsInlineLimit: 0 } },
});
