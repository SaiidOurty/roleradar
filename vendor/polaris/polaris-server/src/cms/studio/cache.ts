// React cache() memoised per server request in Next. Astro renders each request once, so identity is enough.
export const cache = <T extends (...args: never[]) => unknown>(fn: T): T => fn;
