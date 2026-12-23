// Stand-ins for next/navigation in the Studio islands (rendered client-only).
export function useRouter() {
  return {
    refresh: () => location.reload(),
    replace: (url: string) => location.replace(url),
    push: (url: string) => location.assign(url),
  };
}
export const usePathname = () => (typeof location === 'undefined' ? '' : location.pathname);
export const useSearchParams = () => new URLSearchParams(typeof location === 'undefined' ? '' : location.search);
