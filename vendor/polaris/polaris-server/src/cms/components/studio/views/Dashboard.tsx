import { journalPath, BLOG_LANGS, categoryLabel, STUDIO_PATH } from "@cms/journal/config";
import { isLive, type Article } from "@cms/journal/types";
import { Art, ButtonLink, Calm, Panel, PanelLink, SeoScore, Stat, Stats, StatusTag, fmtDate, timeAgo } from "../ui";
import { Icon } from "../icons";
import { PublishingDays } from "./PublishingDays";


export interface DashboardData {
  all: Article[];
  media: { n: number; bytes: number } | null;
}

/** Studio home. Data comes from the page; plain links, no client state. */
export function Dashboard({ all, media }: DashboardData) {
  const live = all.filter((a) => isLive(a));
  const upcoming = all
    .filter((a) => a.status === "scheduled" && !isLive(a))
    .sort((a, b) => Date.parse(a.publishedAt!) - Date.parse(b.publishedAt!));
  const next = upcoming[0];
  const drafts = all.filter((a) => a.status === "draft");
  const avgSeo = all.length ? Math.round(all.reduce((s, a) => s + a.seoScore, 0) / all.length) : 0;

  // What to fix next: weakest SEO first, then missing images/excerpts on live articles.
  const attention = all
    .map((a) => {
      const issues: string[] = [];
      if (a.seoScore < 50) issues.push(`SEO ${a.seoScore}`);
      if (isLive(a) && !a.featuredImage) issues.push("no featured image");
      if (isLive(a) && !a.excerpt) issues.push("no excerpt");
      return { a, issues };
    })
    .filter((x) => x.issues.length)
    .sort((x, y) => x.a.seoScore - y.a.seoScore)
    .slice(0, 6);

  return (
    <div className="space-y-4">
      <div className="st-paint st-hero">
        <div className="st-hero-in">
          <h1>Welcome back</h1>
          <p className="st-hero-sum">
            <a href={`${STUDIO_PATH}/articles?status=scheduled`}>{next ? `Next article ${fmtDate(next.publishedAt, true)}` : "Nothing scheduled"}</a>
            {drafts.length > 0 && <a href={`${STUDIO_PATH}/articles?status=draft`}>{drafts.length === 1 ? "1 draft to finish" : `${drafts.length} drafts to finish`}</a>}
            {attention.length > 0 && <a href={`${STUDIO_PATH}/seo`}>See what needs work</a>}
          </p>
          <div className="mt-5 flex flex-wrap gap-2">
            <ButtonLink href={`${STUDIO_PATH}/articles/new`} variant="primary" icon="plus">
              New article
            </ButtonLink>
            <ButtonLink href={journalPath()} variant="outline" icon="external" external>
              Open blog
            </ButtonLink>
          </div>
        </div>
        <p className="st-torn">
          <time>{new Date().toLocaleDateString("en-GB", { weekday: "long", day: "numeric", month: "long" })}</time>
        </p>
      </div>

      <Stats>
        <Stat label="Live" value={live.length} hint="articles" href={`${STUDIO_PATH}/articles?status=published`} />
        <Stat label="Scheduled" value={upcoming.length} hint="go live on their own" href={`${STUDIO_PATH}/articles?status=scheduled`} />
        <Stat label="Drafts" value={drafts.length} hint="not public" href={`${STUDIO_PATH}/articles?status=draft`} />
        <Stat label="Average SEO" value={avgSeo} tone={avgSeo >= 80 ? "good" : avgSeo >= 50 ? "neutral" : all.length ? "bad" : "neutral"} hint="out of 100" href={`${STUDIO_PATH}/seo`} />
        {BLOG_LANGS.length > 1 && <Stat label={BLOG_LANGS.map((l) => l.toUpperCase()).join(" / ")} value={BLOG_LANGS.map((l) => live.filter((a) => a.lang === l).length).join(" / ")} hint="live posts" />}
        <Stat label="Media" value={media?.n ?? "-"} hint={media ? `${(media.bytes / 1024 / 1024).toFixed(1)} MB` : undefined} href={`${STUDIO_PATH}/media`} />
      </Stats>

      <PublishingDays upcoming={upcoming} />

      <div className="grid gap-4 lg:grid-cols-2">
        <Panel title="Needs attention" actions={<PanelLink href={`${STUDIO_PATH}/seo`}>SEO audit</PanelLink>}>
          {attention.length === 0 ? (
            <Calm art="blossom">{all.length ? "Nothing flagged. Every article passes the basics." : "No articles yet."}</Calm>
          ) : (
            <ul className="st-list">
              {attention.map(({ a, issues }) => (
                <li key={a.id}>
                  <a href={`${STUDIO_PATH}/articles/${a.id}`} >
                    <SeoScore score={a.seoScore} size="sm" />
                    <span className="min-w-0 flex-1">
                      <span className="block truncate text-[0.9375rem] font-medium">{a.title}</span>
                      <span className="block truncate text-[0.84375rem] text-ink-3">{issues.join(" · ")}</span>
                    </span>
                    <Icon name="chevronRight" className="text-ink-3" />
                  </a>
                </li>
              ))}
            </ul>
          )}
        </Panel>

        <Panel title="Coming up" actions={<PanelLink href={`${STUDIO_PATH}/articles?status=scheduled`}>Scheduled</PanelLink>}>
          {upcoming.length === 0 ? (
            <Calm art="bud">Nothing scheduled.</Calm>
          ) : (
            <ul className="st-list">
              {upcoming.slice(0, 6).map((a) => (
                <li key={a.id}>
                  <a href={`${STUDIO_PATH}/articles/${a.id}`} >
                    <span className="tnum w-32 max-sm:w-24 shrink-0 text-[0.84375rem] text-ink-2">{fmtDate(a.publishedAt, true)}</span>
                    <span className="min-w-0 flex-1 truncate text-[0.9375rem] font-medium">{a.title}</span>
                    <span className="text-[0.84375rem] text-ink-3">{a.lang.toUpperCase()} · {categoryLabel(a.category, a.lang)}</span>
                  </a>
                </li>
              ))}
            </ul>
          )}
        </Panel>
      </div>

      <Panel
        title="Recently edited"
        actions={
          <PanelLink href={`${STUDIO_PATH}/articles`}>All articles</PanelLink>
        }
      >
        {all.length === 0 ? (
          <div className="flex flex-col items-center py-6 text-center">
            <Art />
            <p className="mt-3 text-lg font-medium tracking-tight">Write the first article</p>
            <p className="mx-auto mt-2 max-w-[46ch] text-sm text-ink-2">Your first post starts here. It opens on the blog as soon as you publish it.</p>
            <div className="mt-5">
              <ButtonLink href={`${STUDIO_PATH}/articles/new`} variant="primary" icon="plus">
                New article
              </ButtonLink>
            </div>
          </div>
        ) : (
          <ul className="st-list">
            {all.slice(0, 8).map((a) => (
              <li key={a.id}>
                <a href={`${STUDIO_PATH}/articles/${a.id}`} className="flex-wrap gap-y-1">
                  <StatusTag status={a.status} publishedAt={a.publishedAt} />
                  <span className="min-w-0 flex-1 truncate text-[0.9375rem] font-medium max-sm:order-first max-sm:basis-full">{a.title}</span>
                  <span className="text-[0.84375rem] text-ink-3">{a.lang.toUpperCase()} · {categoryLabel(a.category, a.lang)}</span>
                  <span className="tnum max-sm:ml-auto w-20 text-right text-[0.84375rem] text-ink-3">{timeAgo(a.updatedAt)}</span>
                </a>
              </li>
            ))}
          </ul>
        )}
      </Panel>
    </div>
  );
}
