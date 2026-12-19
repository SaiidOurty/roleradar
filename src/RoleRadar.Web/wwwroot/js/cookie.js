// Remembers one page setting in a first-party cookie the server reads on the next load (#100). Nothing personal.
export function set(name, value, maxAgeSeconds) {
    try {
        const secure = location.protocol === "https:" ? "; Secure" : "";
        document.cookie = `${encodeURIComponent(name)}=${encodeURIComponent(value)}; Max-Age=${maxAgeSeconds}; Path=/; SameSite=Lax${secure}`;
        return true;
    } catch { return false; }
}
