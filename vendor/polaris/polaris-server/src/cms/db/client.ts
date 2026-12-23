import postgres from "postgres";
import { drizzle } from "drizzle-orm/postgres-js";
import * as schema from "./schema";
import { resolveDatabaseUrl, sslFor } from "./url";

type DB = ReturnType<typeof drizzle<typeof schema>>;

const globalForDb = globalThis as unknown as { __pg?: postgres.Sql; __db?: DB };

function create(): DB {
  const url = resolveDatabaseUrl();
  const sql =
    globalForDb.__pg ??
    postgres(url, {
      max: Number(process.env['DATABASE_POOL_MAX'] ?? 10),
      idle_timeout: 20,
      connect_timeout: 10,
      ssl: sslFor(url),
      // PGlite (local dev/tests) multiplexes clients onto one backend, so named statements collide there.
      prepare: process.env['DATABASE_PREPARE'] !== 'false',
    });
  if (process.env["NODE_ENV"] !== "production") globalForDb.__pg = sql;
  return drizzle(sql, { schema });
}

/** Lazily created so the static build never needs a DB connection. */
export function getDb(): DB {
  if (!globalForDb.__db) globalForDb.__db = create();
  return globalForDb.__db;
}
