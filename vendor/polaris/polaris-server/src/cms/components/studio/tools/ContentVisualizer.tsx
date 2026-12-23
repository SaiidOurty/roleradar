/**
 * Pillar → cluster tree in plain CSS (no graph library), as in Polaris. Server component: no state.
 * Each pillar card sits on a 1px connector over a tray of its cluster cards; every card opens the editor.
 */
import { categoryLabel, STUDIO_PATH } from "@cms/journal/config";
import type { ClusterNode, ContentGraph, PillarNode } from "@cms/journal/content-graph";
import { Icon } from "../icons";
import { Notice, SeoScore, Stat, StatusTag, Tag } from "../ui";

const VIA: Record<NonNullable<ClusterNode["via"]>, string> = {
  manual: "Set in editor",
  link: "Joined by link",
  score: "Topic match",
};

export function ContentVisualizer({ graph }: { graph: ContentGraph }) {
  const clusters = graph.pillars.flatMap((p) => p.clusters);
  const clusteredIds = new Set(clusters.map((c) => c.id));
  const linked = clusters.filter((c) => c.linksToPillar).length;
  const unlinked = clusters.length - linked;

  return (
    <div className="space-y-8">
      <div className="st-nums">
        <Stat label="Pillars" value={graph.pillars.length} tone={graph.pillars.length ? "neutral" : "warn"} />
        <Stat label="Clustered" value={clusteredIds.size} hint="articles under a pillar" />
        <Stat label="Not linked yet" value={unlinked} tone={unlinked ? "warn" : clusters.length ? "good" : "neutral"} hint={`${linked} link to their pillar`} />
        <Stat label="Unclustered" value={graph.unclustered.length} tone={graph.unclustered.length ? "warn" : "neutral"} />
      </div>

      {!graph.pillars.length ? (
        <Notice tone="warn" title="No pillar articles yet">
          A pillar is the broad guide a topic hangs from (for example &ldquo;How to start seeds indoors&rdquo;). Open an article in the editor and tick{" "}
          <strong className="font-medium text-ink">This is a pillar article</strong>; related articles then gather under it here, by the pillar you pick for them, by linking to it, or by sharing its category and tags.
        </Notice>
      ) : (
        <p className="flex flex-wrap items-center gap-x-4 gap-y-1 text-xs text-ink-3">
          <span className="inline-flex items-center gap-1.5">
            <Icon name="check" size={13} className="text-positive" /> links to its pillar
          </span>
          <span className="inline-flex items-center gap-1.5">
            <Icon name="warning" size={13} className="text-ink" /> grouped under the pillar but no link yet: add one
          </span>
          <span>Unlinked articles come first, then lowest SEO score.</span>
        </p>
      )}

      {graph.pillars.map((p) => (
        <PillarTree key={p.id} pillar={p} />
      ))}

      {graph.unclustered.length > 0 && (
        <section className="space-y-3 border-t border-line pt-8">
          <h2 className="font-display text-xl">
            Unclustered articles <span className="tnum text-ink-3">{graph.unclustered.length}</span>
          </h2>
          <p className="max-w-[70ch] text-sm text-ink-2">
            These belong to no pillar. Pick a pillar for them in the editor, link them to one, or make one of them a pillar.
          </p>
          <div className="flex flex-wrap gap-3">
            {graph.unclustered.map((c) => (
              <ClusterCard key={c.id} node={c} standalone />
            ))}
          </div>
        </section>
      )}
    </div>
  );
}

function PillarTree({ pillar }: { pillar: PillarNode }) {
  const linked = pillar.clusters.filter((c) => c.linksToPillar).length;
  return (
    <section aria-label={`Pillar: ${pillar.title}`} className="flex flex-col items-center">
      <a
        href={`${STUDIO_PATH}/articles/${pillar.id}`}
        className="block w-full max-w-[22rem] rounded-md border border-ink bg-raised p-4 transition-colors hover:bg-sunken"
      >
        <div className="flex items-start justify-between gap-3">
          <div className="flex flex-wrap items-center gap-1.5">
            <Tag solid icon="star">
              Pillar
            </Tag>
            <StatusTag status={pillar.status} />
          </div>
          <SeoScore score={pillar.seoScore} size="sm" />
        </div>
        <p className="mt-2 font-display text-lg leading-tight">{pillar.title}</p>
        <p className="mt-1.5 text-xs text-ink-3">
          {pillar.lang.toUpperCase()} · {categoryLabel(pillar.category, pillar.lang)} · <span className="tnum">{pillar.clusters.length}</span> cluster article{pillar.clusters.length === 1 ? "" : "s"} ·{" "}
          <span className="tnum">{linked}</span> linked
        </p>
      </a>
      <span aria-hidden className="block h-6 w-px bg-line-strong" />
      {pillar.clusters.length ? (
        <div className="flex w-full flex-wrap justify-center gap-3 rounded-md border border-line bg-sunken p-3">
          {pillar.clusters.map((c) => (
            <ClusterCard key={`${pillar.id}-${c.id}`} node={c} />
          ))}
        </div>
      ) : (
        <p className="rounded-md border border-dashed border-line-strong px-4 py-3 text-center text-sm text-ink-3">
          No cluster articles yet. Link related articles to this pillar, or pick it as their pillar in the editor.
        </p>
      )}
    </section>
  );
}

function ClusterCard({ node, standalone }: { node: ClusterNode; standalone?: boolean }) {
  return (
    <a
      href={`${STUDIO_PATH}/articles/${node.id}`}
      className="flex w-[calc(50%-0.375rem)] flex-col st-card p-3 transition-colors hover:border-ink sm:w-52"
    >
      <div className="flex items-start justify-between gap-2">
        <span className="label pt-0.5">{node.lang.toUpperCase()} · {categoryLabel(node.category, node.lang)}</span>
        <SeoScore score={node.seoScore} size="sm" />
      </div>
      <p className="mt-1.5 line-clamp-2 text-sm font-medium leading-snug text-ink">{node.title || "(untitled)"}</p>
      <div className="mt-auto pt-2.5">
        {!standalone && (
          <p className={`flex items-center gap-1 text-xs ${node.linksToPillar ? "text-positive" : "text-ink"}`}>
            <Icon name={node.linksToPillar ? "check" : "warning"} size={12} />
            {node.linksToPillar ? "Links to pillar" : "Not linked yet"}
          </p>
        )}
        <div className="mt-1.5 flex flex-wrap items-center gap-1.5">
          <StatusTag status={node.status} />
          {node.via && <span className="text-[0.6875rem] text-ink-3">{VIA[node.via]}</span>}
        </div>
      </div>
    </a>
  );
}
