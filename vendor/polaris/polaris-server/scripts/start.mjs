// Starts Polaris: checks the config, updates the database, then runs the server.
//   node scripts/start.mjs         the built server (npm run build first)
//   node scripts/start.mjs --dev   astro dev
import { spawn, spawnSync } from "node:child_process";
import { join } from "node:path";
import { setTimeout as wait } from "node:timers/promises";
import { loadConfig } from "./config.mjs";

const root = join(import.meta.dirname, "..");
const stop = (message) => {
  console.error(`[polaris] ${message}`);
  process.exit(1);
};
let config;
try {
  config = loadConfig(process.env.POLARIS_CONFIG ?? join(process.cwd(), "polaris.config.json"));
} catch (e) {
  stop(e.message);
}
process.env.POLARIS_SETTINGS = JSON.stringify(config);
if (!process.env.DATABASE_URL) stop("DATABASE_URL is not set");
if (!process.env.ADMIN_USERNAME || !process.env.ADMIN_PASSWORD) console.warn("[polaris] ADMIN_USERNAME and ADMIN_PASSWORD are not set: nobody can sign in to /studio");

// The database may still be starting next to us: retry for about a minute.
for (let n = 1; ; n++) {
  if (spawnSync(process.execPath, [join(root, "scripts/db-migrate.mjs")], { stdio: "inherit" }).status === 0) break;
  if (n === 20) stop("The database could not be updated; see the errors above");
  await wait(3000);
}

process.env.PORT ??= "4321";
process.env.HOST ??= "0.0.0.0";
if (process.argv.includes("--dev")) {
  spawn("npx", ["astro", "dev", "--port", process.env.PORT], { cwd: root, stdio: "inherit" }).on("exit", (code) => process.exit(code ?? 1));
} else {
  process.env.NODE_ENV = "production";
  console.log(`[polaris] ${config.site.name} (${config.site.url}), languages: ${config.languages.map((l) => l.code).join(", ")}`);
  await import("../dist/server/entry.mjs");
}
