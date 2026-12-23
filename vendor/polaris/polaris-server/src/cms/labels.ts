// Words that appear on the public pages, per language. "labels" in polaris.config.json overrides any of them.
export interface Labels {
  blog: string;
  inShort: string;
  onThisPage: string;
  related: string;
  readMore: string;
  /** {n} is the number of minutes. */
  minutes: string;
  updated: string;
  by: string;
  newer: string;
  older: string;
  allPosts: string;
  noPosts: string;
  unavailable: string;
  linkToSection: string;
  table: string;
  chart: string;
  chartData: string;
  chartError: string;
  footnotes: string;
  backToContent: string;
}

const en: Labels = {
  blog: "Blog", inShort: "In short", onThisPage: "On this page", related: "Related posts", readMore: "Read more", minutes: "{n} min read",
  updated: "Updated", by: "By", newer: "Newer posts", older: "Older posts", allPosts: "All posts", noPosts: "No posts here yet.",
  unavailable: "The posts cannot be loaded right now. Please try again in a minute.", linkToSection: "Link to section", table: "Table",
  chart: "Chart", chartData: "Chart data", chartError: "Chart: could not read the data", footnotes: "Footnotes", backToContent: "Back to content",
};
const BUILT_IN: Record<string, Labels> = {
  en,
  pl: {
    blog: "Blog", inShort: "W skrócie", onThisPage: "Na tej stronie", related: "Podobne wpisy", readMore: "Czytaj dalej", minutes: "{n} min czytania",
    updated: "Aktualizacja", by: "Autor:", newer: "Nowsze wpisy", older: "Starsze wpisy", allPosts: "Wszystkie wpisy", noPosts: "Nie ma tu jeszcze wpisów.",
    unavailable: "Nie można teraz wczytać wpisów. Spróbuj ponownie za minutę.", linkToSection: "Link do sekcji", table: "Tabela",
    chart: "Wykres", chartData: "Dane wykresu", chartError: "Wykres: nie udało się odczytać danych", footnotes: "Przypisy", backToContent: "Wróć do treści",
  },
  de: {
    blog: "Blog", inShort: "Kurz gesagt", onThisPage: "Auf dieser Seite", related: "Ähnliche Beiträge", readMore: "Weiterlesen", minutes: "{n} Min. Lesezeit",
    updated: "Aktualisiert", by: "Von", newer: "Neuere Beiträge", older: "Ältere Beiträge", allPosts: "Alle Beiträge", noPosts: "Hier gibt es noch keine Beiträge.",
    unavailable: "Die Beiträge können gerade nicht geladen werden. Bitte versuchen Sie es in einer Minute erneut.", linkToSection: "Link zum Abschnitt", table: "Tabelle",
    chart: "Diagramm", chartData: "Diagrammdaten", chartError: "Diagramm: Die Daten konnten nicht gelesen werden", footnotes: "Fußnoten", backToContent: "Zurück zum Text",
  },
};

export const LABEL_KEYS = Object.keys(en) as (keyof Labels)[];
export const labelsFor = (lang: string, own: Partial<Labels> = {}): Labels => ({ ...en, ...BUILT_IN[lang.slice(0, 2)], ...own });
