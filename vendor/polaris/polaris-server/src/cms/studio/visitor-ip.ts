// Visitor IP behind Cloudflare + Coolify's Traefik.
// Traefik replaces X-Forwarded-For with the address it saw (the TCP peer). When that peer is one of Cloudflare's
// ranges (cloudflare.com/ips-v4 and /ips-v6), the real visitor is in CF-Connecting-IP. Otherwise the peer is the
// visitor, so a request that skips Cloudflare cannot choose its own IP by sending headers.
const CF_RANGES = [
  '173.245.48.0/20', '103.21.244.0/22', '103.22.200.0/22', '103.31.4.0/22', '141.101.64.0/18', '108.162.192.0/18',
  '190.93.240.0/20', '188.114.96.0/20', '197.234.240.0/22', '198.41.128.0/17', '162.158.0.0/15', '104.16.0.0/13',
  '104.24.0.0/14', '172.64.0.0/13', '131.0.72.0/22',
  '2400:cb00::/32', '2606:4700::/32', '2803:f800::/32', '2405:b500::/32', '2405:8100::/32', '2a06:98c0::/29', '2c0f:f248::/32',
];

function v4(ip: string): bigint | null {
  const m = ip.match(/^(\d{1,3})\.(\d{1,3})\.(\d{1,3})\.(\d{1,3})$/);
  if (!m) return null;
  const parts = m.slice(1).map(Number);
  if (parts.some((p) => p > 255)) return null;
  return parts.reduce((a, p) => (a << 8n) | BigInt(p), 0n);
}
function v6(ip: string): bigint | null {
  if (!ip.includes(':') || !/^[0-9a-f:]+$/i.test(ip)) return null;
  const [head, tail, extra] = ip.split('::');
  if (extra !== undefined) return null;
  const h = head ? head.split(':') : [];
  const t = tail !== undefined && tail ? tail.split(':') : [];
  const fill = tail !== undefined ? 8 - h.length - t.length : 0;
  if (fill < 0 || (tail === undefined && h.length !== 8)) return null;
  const groups = [...h, ...Array(fill).fill('0'), ...t];
  if (groups.some((g) => !/^[0-9a-f]{1,4}$/i.test(g))) return null;
  return groups.reduce((a, g) => (a << 16n) | BigInt(parseInt(g, 16)), 0n);
}
/** Parses an address (IPv4, IPv6, IPv4-mapped IPv6) into [bits, value]. */
function parse(ip: string): [number, bigint] | null {
  const s = ip.trim().replace(/^\[|\]$/g, '').replace(/^::ffff:(?=\d+\.)/i, '');
  const a = v4(s);
  if (a !== null) return [32, a];
  const b = v6(s);
  return b !== null ? [128, b] : null;
}
const RANGES = CF_RANGES.map((c) => { const [ip, len] = c.split('/'); const [bits, val] = parse(ip!)!; return { bits, val, len: Number(len) }; });

export function isCloudflare(ip: string): boolean {
  const p = parse(ip);
  if (!p) return false;
  const [bits, val] = p;
  return RANGES.some((r) => r.bits === bits && (val >> BigInt(bits - r.len)) === (r.val >> BigInt(bits - r.len)));
}

/** Our own proxies (Traefik, nginx in the same container): never the visitor. */
const isPrivate = (ip: string) => /^(10\.|127\.|192\.168\.|172\.(1[6-9]|2\d|3[01])\.|::1$|f[cd][0-9a-f]{2}:)/i.test(ip.replace(/^::ffff:(?=\d+\.)/i, ''));

/**
 * The visitor's IP from request headers, or 'unknown'. X-Forwarded-For is read from the right, because a
 * visitor can write anything on the left of it; hops added by our own proxies are skipped.
 */
export function visitorIp(headers: Headers): string {
  const hops = (headers.get('x-forwarded-for') ?? '').split(',').map((h) => h.trim()).filter(Boolean);
  while (hops.length > 1 && isPrivate(hops.at(-1)!)) hops.pop();
  const peer = hops.at(-1) ?? '';
  const cf = headers.get('cf-connecting-ip')?.trim() || '';
  if (peer && isCloudflare(peer) && cf && parse(cf)) return cf;
  return peer && parse(peer) ? peer : 'unknown';
}

/** Rate-limit bucket: one IPv6 visitor owns a whole /64, so the address alone would be no limit at all. */
export function ipBucket(ip: string): string {
  const p = parse(ip);
  if (!p || p[0] === 32) return ip;
  const net = (p[1] >> 64n).toString(16).padStart(16, '0');
  return `${net.match(/.{4}/g)!.map((g) => g.replace(/^0{1,3}/, '')).join(':')}::/64`;
}
