import http from "node:http";
import https from "node:https";
import { lookup as dnsLookup } from "node:dns";
import { BlockList, isIP, type LookupFunction } from "node:net";

/**
 * Downloads a file from an address somebody else wrote (an export file, a post). Only public web servers:
 * every address a name resolves to is checked at the moment of connecting, on every redirect, so a name
 * cannot point the server at itself, its network or a cloud's metadata service.
 */
export class FetchError extends Error {
  /** The server did not answer at all; asking it for the next file is likely pointless. */
  readonly down: boolean;
  constructor(message: string, down = false) {
    super(message);
    this.down = down;
  }
}

const blocked = new BlockList();
for (const [net, bits] of [["0.0.0.0", 8], ["10.0.0.0", 8], ["100.64.0.0", 10], ["127.0.0.0", 8], ["169.254.0.0", 16], ["172.16.0.0", 12], ["192.0.0.0", 24], ["192.0.2.0", 24], ["192.88.99.0", 24], ["192.168.0.0", 16], ["198.18.0.0", 15], ["198.51.100.0", 24], ["203.0.113.0", 24], ["224.0.0.0", 3]] as const) blocked.addSubnet(net, bits, "ipv4");
// Tunnels and documentation ranges inside the public IPv6 space; everything outside 2000::/3 is refused below.
for (const [net, bits] of [["2001::", 23], ["2001:db8::", 32], ["2002::", 16], ["3fff::", 20]] as const) blocked.addSubnet(net, bits, "ipv6");
const publicV6 = new BlockList();
publicV6.addSubnet("2000::", 3, "ipv6");

export function isPublicIp(ip: string) {
  const kind = isIP(ip);
  if (kind === 4) return !blocked.check(ip, "ipv4");
  return kind === 6 && publicV6.check(ip, "ipv6") && !blocked.check(ip, "ipv6");
}

/** "host:port" pairs the owner allows although they are private, for a WordPress on the same network. */
const allowed = () => (process.env["POLARIS_IMPORT_HOSTS"] ?? "").split(",").map((h) => h.trim().toLowerCase()).filter(Boolean);

const guardedLookup: LookupFunction = (hostname, options, callback) => {
  dnsLookup(hostname, { ...options, all: true }, (error, list) => {
    if (error) return callback(error, "", 4);
    if (!list.length || list.some((a) => !isPublicIp(a.address))) return callback(Object.assign(new Error("private address"), { code: "EPRIVATE" }), "", 4);
    if ((options as { all?: boolean }).all) return (callback as unknown as (e: null, a: typeof list) => void)(null, list);
    callback(null, list[0]!.address, list[0]!.family);
  });
};

function once(url: URL, max: number, signal: AbortSignal): Promise<{ redirect: string } | { body: Buffer; type: string }> {
  return new Promise((resolve, reject) => {
    const trusted = allowed().includes(url.host.toLowerCase());
    const host = url.hostname.replace(/^\[|\]$/g, "");
    if (!trusted && ((isIP(host) && !isPublicIp(host)) || (url.port && url.port !== "80" && url.port !== "443"))) return reject(new FetchError("The address is not a public website"));
    const req = (url.protocol === "https:" ? https : http).get(url, { signal, agent: false, headers: { "User-Agent": "PolarisCMS", Accept: "image/*,*/*;q=0.5", "Accept-Encoding": "identity" }, ...(trusted ? {} : { lookup: guardedLookup }) }, (res) => {
      const status = res.statusCode ?? 0;
      const stop = (e: FetchError) => {
        res.destroy();
        reject(e);
      };
      if (status >= 300 && status < 400 && res.headers.location) {
        res.destroy();
        return resolve({ redirect: res.headers.location });
      }
      if (status !== 200) return stop(new FetchError(status === 404 || status === 410 ? "The old site no longer has this file" : `The old site answered with error ${status}`));
      if (Number(res.headers["content-length"] ?? 0) > max) return stop(new FetchError("The file is too large"));
      const parts: Buffer[] = [];
      let size = 0;
      res.on("data", (chunk: Buffer) => {
        size += chunk.length;
        if (size > max) stop(new FetchError("The file is too large"));
        else parts.push(chunk);
      });
      res.on("end", () => resolve({ body: Buffer.concat(parts), type: String(res.headers["content-type"] ?? "").split(";")[0]!.trim().toLowerCase() }));
      res.on("error", () => reject(new FetchError("The download broke off")));
    });
    req.on("error", (e: NodeJS.ErrnoException) => {
      if (e.code === "EPRIVATE") return reject(new FetchError("The address is not a public website"));
      reject(new FetchError(signal.aborted ? "The old site took too long to answer" : "The old site could not be reached", true));
    });
  });
}

export async function fetchPublicFile(address: string, { maxBytes, timeoutMs = 20_000 }: { maxBytes: number; timeoutMs?: number }) {
  const signal = AbortSignal.timeout(timeoutMs);
  let url: URL;
  try {
    url = new URL(address);
  } catch {
    throw new FetchError("The address is not valid");
  }
  for (let hop = 0; hop < 5; hop++) {
    if (!/^https?:$/.test(url.protocol) || url.username || url.password) throw new FetchError("The address is not a public website");
    const r = await once(url, maxBytes, signal);
    if ("body" in r) return { ...r, url: url.href };
    try {
      url = new URL(r.redirect, url);
    } catch {
      throw new FetchError("The old site redirects to an address that is not valid");
    }
  }
  throw new FetchError("The old site redirects too many times");
}
