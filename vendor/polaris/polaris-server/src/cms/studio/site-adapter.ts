// What differs between sites and the shared Polaris code needs to know, taken from polaris.config.json.
import { settings } from '@cms/settings';
import { articleHref, asLang } from '@cms/journal/config';

/** An article, or any part of one. */
type Ref = { slug: string; lang?: string | undefined };

/** Public path of an article. */
export const urlOf = (a: Ref): string => articleHref(a.slug, asLang(a.lang));
/** Folders that hold only articles (used to spot links to articles that do not exist). */
export const ARTICLE_FOLDERS: string[] = settings.languages.map((l) => l.blogPath);
/** Languages an article can be saved in, or empty for a site with one language. */
export const ARTICLE_LANGS: string[] = settings.languages.length > 1 ? settings.languages.map((l) => l.code) : [];
/** Redirects work on the whole site: the site asks this server about every address it cannot find. */
export const REDIRECT_FOLDERS: string[] | null = null;
/** Address of the Markdown copy for AI assistants, or undefined for articles hidden from search. */
export const markdownOf = (a: Ref & { noindex?: boolean | undefined }): string | undefined => (a.noindex ? undefined : `${urlOf(a).replace(/\/$/, '')}.md`);
