// Redirects and the missing-page log (migrations/polaris_0002_seo.sql). Same file on every site.
import { boolean, index, integer, pgTable, serial, smallint, timestamp, uniqueIndex, varchar } from 'drizzle-orm/pg-core';

export const redirects = pgTable(
  'cms_redirects',
  {
    id: serial('id').primaryKey(),
    /** Path without a trailing slash, lower case. */
    fromPath: varchar('from_path', { length: 500 }).notNull(),
    toUrl: varchar('to_url', { length: 1000 }).notNull(),
    code: smallint('code').notNull().default(301),
    /** Made by the CMS when a live article changed its slug. */
    auto: boolean('auto').notNull().default(false),
    hits: integer('hits').notNull().default(0),
    lastHitAt: timestamp('last_hit_at', { withTimezone: true }),
    createdAt: timestamp('created_at', { withTimezone: true }).defaultNow().notNull(),
  },
  (t) => [uniqueIndex('cms_redirects_from_uq').on(t.fromPath)],
);

export const notFound = pgTable(
  'cms_not_found',
  {
    path: varchar('path', { length: 500 }).primaryKey(),
    hits: integer('hits').notNull().default(1),
    referrer: varchar('referrer', { length: 500 }).notNull().default(''),
    firstAt: timestamp('first_at', { withTimezone: true }).defaultNow().notNull(),
    lastAt: timestamp('last_at', { withTimezone: true }).defaultNow().notNull(),
  },
  (t) => [index('cms_not_found_last_idx').on(t.lastAt)],
);
