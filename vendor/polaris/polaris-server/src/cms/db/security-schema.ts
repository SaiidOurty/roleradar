// Admin sessions and the sign-in log (migrations/polaris_0001_security.sql). Same file on every site.
import { boolean, index, pgTable, serial, timestamp, uniqueIndex, varchar } from 'drizzle-orm/pg-core';

const at = (name: string) => timestamp(name, { withTimezone: true });

export const studioSessions = pgTable(
  'studio_sessions',
  {
    id: serial('id').primaryKey(),
    /** sha256 of the cookie value; the value itself is never stored. */
    tokenHash: varchar('token_hash', { length: 64 }).notNull(),
    /** HMAC of the admin login at sign-in time: a new username or password ends the session. */
    credential: varchar('credential', { length: 64 }).notNull(),
    ip: varchar('ip', { length: 64 }).notNull().default(''),
    userAgent: varchar('user_agent', { length: 300 }).notNull().default(''),
    createdAt: at('created_at').defaultNow().notNull(),
    lastSeenAt: at('last_seen_at').defaultNow().notNull(),
    expiresAt: at('expires_at').notNull(),
  },
  (t) => [uniqueIndex('studio_sessions_token_uq').on(t.tokenHash)],
);

export const studioLogins = pgTable(
  'studio_logins',
  {
    id: serial('id').primaryKey(),
    ip: varchar('ip', { length: 64 }).notNull().default(''),
    userAgent: varchar('user_agent', { length: 300 }).notNull().default(''),
    ok: boolean('ok').notNull().default(false),
    createdAt: at('created_at').defaultNow().notNull(),
  },
  (t) => [index('studio_logins_ip_created_idx').on(t.ip, t.createdAt), index('studio_logins_created_idx').on(t.createdAt)],
);
