/** The Postgres URL (DATABASE_URL). Coolify's internal network URL carries ?sslmode=disable. */
export function resolveDatabaseUrl(env: NodeJS.ProcessEnv = process.env): string {
  const url = env['DATABASE_URL'];
  if (!url) throw new Error('No database URL: set DATABASE_URL.');
  return url;
}

/** TLS unless the URL opts out (Docker network, localhost). */
export function sslFor(url: string): false | 'require' {
  if (/[?&]sslmode=disable(&|$)/.test(url)) return false;
  if (/@(localhost|127\.0\.0\.1)(:|\/)/.test(url)) return false;
  return 'require';
}
