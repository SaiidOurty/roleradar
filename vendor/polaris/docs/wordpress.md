---
title: Import from WordPress
description: Move a WordPress blog to Polaris CMS with its export file. Posts, pictures, categories, tags, dates, SEO texts and redirects come over; you check the list first.
nav: Import from WordPress
---

**Admin → Import** reads the export file every WordPress site can make. It turns the posts into Markdown, copies the pictures and redirects the old addresses. No plugin is needed on the WordPress side.

The importer is in the Polaris server, so [.NET Blazor](/docs/blazor/) sites have it today. Astro sites get it with their next update.

## Move a site

1. In WordPress, open **Tools → Export**, choose **All content** and download the file.
2. In Polaris, open **Import** and choose that `.xml` file. If WordPress gave you several files, choose them all.
3. Check the list: which posts, which category each one goes to, and how many are already here. Nothing has changed yet.
4. Press **Import**. A backup of all your articles is saved first, then the posts come in one by one.
5. Read the report. It names every post that needs a look, and says why.

Keep the old site online until the import is done, because pictures are copied from it. If the old domain already opens your new site, enter the address where WordPress can be reached now.

## What comes over

| From WordPress | In Polaris |
|---|---|
| Posts from the block editor or the classic editor | Articles in Markdown |
| Pages | Articles, only if you turn it on |
| Published, scheduled, draft | The same state. Private, pending and password-protected posts become drafts |
| Publish and update dates | Kept, so old posts don't look new |
| Pictures, galleries, the featured image | Copied at full size as WebP, with alt texts and captions |
| Categories | The category you choose, a tag, or nothing |
| Tags and author names | Kept |
| Title, description, focus keyword, noindex and canonical from Yoast SEO, Rank Math or SEOPress; title and description from All in One SEO | The search fields of the article |
| Links between your posts | Changed to the new addresses |
| Old addresses of posts and category pages | A `301` redirect to the new ones |
| Footnotes, tables, code, reusable blocks | Kept |
| Languages and translations set with Polylang | The matching language, with translations paired |

YouTube and Vimeo players become links, because an article never contains raw HTML.

## What stays behind

- Comments, menus, users, widgets and theme settings.
- Post types from plugins, such as products or events. The list shows how many there are.
- Shortcodes and blocks that only work with a plugin or theme, such as contact forms. The text around them stays, and the report names each one.
- Pictures from other websites. They keep loading from where they are.

## Run it again

Choose the same file again at any time. Posts that are already here are left as they are, so an import that was stopped continues where it ended. Choose **Replace them** to bring the WordPress text back over an article. A backup of the current version is kept, and a picture is never copied twice.

## Redirects

An old address such as `/2019/05/my-post/` leads to the new one as soon as the new site answers on the old domain. A redirect you made by hand is never changed. See [Redirects](/docs/seo/#redirects).

Search engines are not told about imported posts. When you have checked them, send the addresses from **Admin → IndexNow**.

## Limits and safety

- Files up to 400 MB. The file is read in your browser and never uploaded as a whole.
- Pictures up to 12 MB each, and texts up to 100,000 characters. A longer text is refused, not cut.
- Only a signed-in admin can import. An API key can't.
- The server copies pictures from public websites only, never from private network addresses. For a WordPress on your own network, set `POLARIS_IMPORT_HOSTS` to its host and port, for example `wordpress.local:8080`.
