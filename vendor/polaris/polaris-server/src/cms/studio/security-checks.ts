import type { SetupCheck } from "@cms/components/studio/views/Security";

/** Pass/fail only: values never leave the server. */
export function securityChecks(): SetupCheck[] {
  const env = (k: string) => process.env[k] ?? "";
  const password = env("ADMIN_PASSWORD");
  return [
    { label: "The admin password is long enough", ok: password.length >= 14, fix: "Use at least 14 characters in ADMIN_PASSWORD, then redeploy." },
    { label: "The admin username is hard to guess", ok: !/^(admin|administrator|root|user|test)$/i.test(env("ADMIN_USERNAME")), fix: "Change ADMIN_USERNAME to something other than a default name." },
    { label: "The daily backup task has a strong secret", ok: env("CRON_SECRET").length >= 24, fix: "Set CRON_SECRET to at least 24 random characters. Without it the nightly backup does not run." },
    { label: "Cookies are sent over HTTPS only", ok: env("NODE_ENV") === "production", fix: "Run the server with NODE_ENV=production." },
  ];
}
