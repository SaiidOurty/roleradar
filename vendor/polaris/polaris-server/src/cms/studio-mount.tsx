// Client entry for every Polaris CMS admin page (/studio/*): read the page's JSON data block, render the view inside the
// Studio shell. Bundled by Astro into /_astro/*.js (script-src 'self'); no inline script anywhere.
import { createRoot } from "react-dom/client";
import { StudioShell } from "./components/studio/StudioShell";
import type { StudioLook } from "./studio/theme";
import { VIEWS, type ViewKey } from "./components/studio/pages";

interface Boot {
  view: string;
  props: Record<string, unknown>;
  pathname: string;
}

const root = document.getElementById("studio-root");
const raw = document.getElementById("studio-data")?.textContent ?? "{}";
if (root) {
  let boot: Boot;
  try {
    boot = JSON.parse(raw) as Boot;
  } catch {
    boot = { view: "error", props: { message: "Could not read the page data." }, pathname: location.pathname };
  }
  const key = (boot.view in VIEWS ? boot.view : "error") as ViewKey;
  const View = VIEWS[key] as (p: Record<string, unknown>) => React.ReactElement;
  const props = key === "error" && !boot.props["message"] ? { message: `Unknown Polaris CMS view "${boot.view}".` } : boot.props;
  const look = { ...document.documentElement.dataset } as unknown as StudioLook; // written by the server from the saved cookie
  root.textContent = "";
  createRoot(root).render(key === "login" ? <View {...props} /> : <StudioShell pathname={boot.pathname} look={look}><View {...props} /></StudioShell>);
}
