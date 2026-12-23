import type { Article } from "@cms/journal/types";
import { Panel } from "../ui";

const DAYS = 14;

/** The next two weeks at a glance: how many articles go live each day, so gaps in the queue stand out. */
export function PublishingDays({ upcoming }: { upcoming: Article[] }) {
  const key = (d: Date) => d.toISOString().slice(0, 10);
  const counts = new Map<string, number>();
  for (const a of upcoming) if (a.publishedAt) counts.set(key(new Date(a.publishedAt)), (counts.get(key(new Date(a.publishedAt))) ?? 0) + 1);
  const days = Array.from({ length: DAYS }, (_, i) => new Date(Date.now() + i * 86_400_000));
  const empty = days.filter((d) => !counts.get(key(d))).length;
  const last = upcoming.at(-1)?.publishedAt;
  const fmt = (d: Date, o: Intl.DateTimeFormatOptions) => d.toLocaleDateString("en-GB", { ...o, timeZone: "UTC" });
  return (
    <Panel
      title="Next two weeks"
      description={last ? `${empty ? `${empty} of ${DAYS} days have nothing scheduled.` : "Every day has an article."} The queue ends ${fmt(new Date(last), { day: "numeric", month: "long" })}.` : "Nothing is scheduled yet."}
    >
      <ol className="st-days">
        {days.map((d) => {
          const n = counts.get(key(d)) ?? 0;
          return (
            <li key={key(d)} className={`st-day ${n ? "st-day--on" : ""}`}>
              <span>{fmt(d, { weekday: "short" })}</span>
              <b className="tnum">{d.getUTCDate()}</b>
              <span className="tnum">{n || "·"}</span>
              <span className="sr-only">{n === 1 ? "article" : "articles"}</span>
            </li>
          );
        })}
      </ol>
    </Panel>
  );
}
