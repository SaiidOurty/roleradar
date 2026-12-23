// Smaller copies of uploaded blog images: /media/<id>/<name>?w=480 (see src/pages/media).
export const MEDIA_WIDTHS = [480, 800, 1200];
/** srcset for an uploaded image; undefined for any other address or an image that is already small. */
export function mediaSet(src: string, full = 1600): string | undefined {
  if (!src.startsWith("/media/") || src.includes("?")) return undefined;
  const w = MEDIA_WIDTHS.filter((x) => x < full);
  return w.length ? [...w.map((x) => `${src}?w=${x} ${x}w`), `${src} ${full}w`].join(", ") : undefined;
}
/** The same for the images inside a post's HTML (they carry their width). */
export const withMediaSets = (html: string, sizes: string) =>
  html.replace(/<img\b[^>]*>/g, (tag) => {
    const src = /\ssrc="(\/media\/[^"]+)"/.exec(tag)?.[1];
    const width = Number(/\swidth="(\d+)"/.exec(tag)?.[1]);
    const set = src && width && !/\ssrcset=/.test(tag) ? mediaSet(src, width) : undefined;
    return set ? tag.replace(/^<img/, `<img srcset="${set}" sizes="${sizes}"`) : tag;
  });
