// One React view per Studio page (the Astro pages fetch the data and pass it in as JSON; see
// src/layouts/Studio.astro and src/cms/studio-mount.tsx). Page headers that were Astro markup in
// the first version live here, so each page is a single client-rendered tree.
import type { ComponentProps } from "react";
import { STUDIO_PATH } from "@cms/journal/config";
import { ButtonLink, Notice, PageHeader } from "./ui";
import { Dashboard } from "./views/Dashboard";
import { ApiDocs } from "./views/ApiDocs";
import { ArticlesList } from "./editor/ArticlesList";
import { ArticleEditor } from "./editor/ArticleEditor";
import { MediaLibrary } from "./tools/MediaLibrary";
import { LinkGenius } from "./tools/LinkGenius";
import { LinkManager } from "./tools/LinkManager";
import { ContentVisualizer } from "./tools/ContentVisualizer";
import { IndexNowManager } from "./tools/IndexNowManager";
import { IndexingChecker } from "./tools/IndexingChecker";
import { BackupManager } from "./tools/BackupManager";
import { SeoAudit } from "./views/SeoAudit";
import { SearchGrowth } from "./views/SearchGrowth";
import { Redirects } from "./views/Redirects";
import { WordPressImport } from "./views/WordPressImport";
import { Security } from "./views/Security";
import { StudioLogin } from "./StudioLogin";

const Frame = ({ children }: { children: React.ReactNode }) => <div className="space-y-6">{children}</div>;

export const VIEWS = {
  login: (p: ComponentProps<typeof StudioLogin>) => <StudioLogin {...p} />,
  dashboard: (p: ComponentProps<typeof Dashboard>) => <Dashboard {...p} />,
  articles: (p: ComponentProps<typeof ArticlesList> & { total: number }) => (
    <Frame>
      <PageHeader
        title="Articles"
        meta={p.total}
        actions={
          <ButtonLink href={`${STUDIO_PATH}/articles/new`} variant="primary" icon="plus">
            New article
          </ButtonLink>
        }
      />
      <ArticlesList articles={p.articles} initialStatus={p.initialStatus} />
    </Frame>
  ),
  editor: (p: ComponentProps<typeof ArticleEditor>) => <ArticleEditor {...p} />,
  media: (p: ComponentProps<typeof MediaLibrary> & { count: number }) => (
    <Frame>
      <PageHeader title="Media" meta={p.count} description="Images for posts. Uploads are resized to 1600px, converted to WebP (SVG figures to lossless WebP) and stored with the site, so URLs never expire." />
      <MediaLibrary initial={p.initial} usage={p.usage} loadError={p.loadError} />
    </Frame>
  ),
  links: (p: ComponentProps<typeof LinkGenius>) => (
    <Frame>
      <PageHeader title="Link Genius" meta={p.rows.length} description="Every live page a post can link to: posts, the pages from polaris.config.json and the blog listings." />
      <LinkGenius rows={p.rows} />
    </Frame>
  ),
  manager: (p: ComponentProps<typeof LinkManager> & { load?: string }) => (
    <Frame>
      <PageHeader title="Link Manager" meta={p.rows.length} description="Every link in every post, drafts included. Outbound shows what each post links to and flags repeats; Inbound shows who links to it, so orphans (no links from other posts) stand out." />
      <LinkManager rows={p.rows} targets={p.targets} />
    </Frame>
  ),
  visualizer: (p: ComponentProps<typeof ContentVisualizer>) => (
    <Frame>
      <PageHeader title="Content visualizer" description="Each pillar with the posts that support it, drafts included, per language. A cluster post should link to its pillar; the ones that don't yet are flagged." />
      <ContentVisualizer graph={p.graph} />
    </Frame>
  ),
  indexnow: (p: ComponentProps<typeof IndexNowManager>) => (
    <Frame>
      <PageHeader title="IndexNow" meta={p.urls.length} description="Ping participating search engines about pages you've added or changed, so they recrawl in minutes instead of days." />
      <IndexNowManager {...p} />
    </Frame>
  ),
  indexing: (p: ComponentProps<typeof IndexingChecker>) => (
    <Frame>
      <PageHeader title="Indexing" meta={p.urls.length} description="Is Google indexing each page? Checks run one at a time against Search Console's URL Inspection API; filter by type to scan a smaller set." />
      <IndexingChecker {...p} />
    </Frame>
  ),
  seo: (p: ComponentProps<typeof SeoAudit>) => <SeoAudit {...p} />,
  search: (p: ComponentProps<typeof SearchGrowth>) => <SearchGrowth {...p} />,
  redirects: (p: ComponentProps<typeof Redirects>) => <Redirects {...p} />,
  import: () => <WordPressImport />,
  security: (p: ComponentProps<typeof Security>) => <Security {...p} />,
  api: (p: ComponentProps<typeof ApiDocs>) => <ApiDocs {...p} />,
  backups: () => (
    <Frame>
      <PageHeader title="Backups" description="Snapshots of posts, kept in the database. Every save and delete takes one automatically and a full snapshot runs daily; restore any of them in place." />
      <BackupManager />
    </Frame>
  ),
  error: (p: { message: string }) => (
    <Frame>
      <PageHeader title="Polaris CMS" />
      <Notice tone="error">{p.message}</Notice>
    </Frame>
  ),
} as const;

export type ViewKey = keyof typeof VIEWS;
