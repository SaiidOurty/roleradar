// Applies migrations/*.sql in name order, once each, recorded in cms_migrations.
// Runs at container start (docker-entrypoint.sh, before the server) and locally:
//   DATABASE_URL=postgres://… node scripts/db-migrate.mjs
// Each file runs in its own transaction. Plain JS so the runtime image needs no TypeScript.
import postgres from "postgres";
import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";

const url = process.env.DATABASE_URL;
if (!url) {
  console.error("DATABASE_URL is not set");
  process.exit(1);
}
// TLS unless the URL opts out (Coolify's internal network URL, localhost); same rule as src/cms/db/url.ts.
const ssl = /[?&]sslmode=disable(&|$)/.test(url) || /@(localhost|127\.0\.0\.1)(:|\/)/.test(url) ? false : "require";
const dir = join(import.meta.dirname, "..", "migrations");
const sql = postgres(url, { max: 1, ssl, onnotice: () => {}, prepare: process.env.DATABASE_PREPARE !== "false" });

try {
  await sql`create table if not exists cms_migrations (name text primary key, applied_at timestamptz not null default now())`;
  const done = new Set((await sql`select name from cms_migrations`).map((r) => r.name));
  const files = readdirSync(dir).filter((f) => f.endsWith(".sql")).sort();
  let applied = 0;
  for (const f of files) {
    if (done.has(f)) continue;
    const text = readFileSync(join(dir, f), "utf8");
    await sql.begin(async (tx) => {
      await tx.unsafe(text);
      await tx`insert into cms_migrations (name) values (${f})`;
    });
    console.log(`migrated ${f}`);
    applied++;
  }
  console.log(applied ? `${applied} migration(s) applied` : "database up to date");
} finally {
  await sql.end();
}
