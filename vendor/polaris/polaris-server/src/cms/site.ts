// The CMS's view of the site (client-safe). Canonical URLs, RSS and share data always use this address.
import { settings } from "./settings";

export const site = {
  name: settings.site.name,
  url: settings.site.url,
  domain: new URL(settings.site.url).host,
  locale: settings.languages[0]!.locale,
};
