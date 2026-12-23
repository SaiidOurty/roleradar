// Local Postgres for development and tests, without installing Postgres: PGlite (Postgres compiled
// to WASM) behind a wire-protocol socket, so postgres.js connects to it as usual. Dev only.
// Usage: node scripts/dev-db.mjs [port] [dataDir]   (default 5544, .pglite; "memory" = throwaway)
// Then: DATABASE_URL=postgres://postgres@127.0.0.1:5544/postgres?sslmode=disable DATABASE_POOL_MAX=1 DATABASE_PREPARE=false
// (PGlite multiplexes clients onto one backend: keep one connection, no named statements.)
import { PGlite } from "@electric-sql/pglite";
import { PGLiteSocketServer } from "@electric-sql/pglite-socket";

const port = Number(process.argv[2] ?? 5544);
const dataDir = process.argv[3] ?? ".pglite";
const db = await PGlite.create(dataDir === "memory" ? undefined : dataDir);
const server = new PGLiteSocketServer({ db, port, host: "127.0.0.1", maxConnections: 20 });
await server.start();
console.log(`dev db ready on 127.0.0.1:${port} (${dataDir})`);

const stop = async () => {
  await server.stop();
  await db.close();
  process.exit(0);
};
process.on("SIGINT", stop);
process.on("SIGTERM", stop);
