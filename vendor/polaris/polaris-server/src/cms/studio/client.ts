/** Client-side helper for the Studio's POST {action} APIs. Throws Error(message) on non-2xx. */
export async function cms<T = Record<string, unknown>>(path: `/api/${string}`, body: Record<string, unknown>): Promise<T> {
  const res = await fetch(path, { method: "POST", headers: { "Content-Type": "application/json" }, body: JSON.stringify(body) });
  const data = (await res.json().catch(() => ({}))) as T & { error?: string };
  if (!res.ok) throw new Error(data.error || `Request failed (${res.status})`);
  return data;
}
