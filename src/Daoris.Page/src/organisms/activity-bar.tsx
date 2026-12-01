import { number, show, ui } from "../core/translate.ts";
import { activityOf, addressOf } from "../core/router.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import type { Glyph } from "../atoms/icon.tsx";
import { PlaceButton } from "../molecules/place-button.tsx";
import "./activity-bar.css";

const glyphs: Record<string, Glyph> = { home: "home", asks: "asks", studio: "studio" };

function Activity({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  if (!row || row.shape === "Status") return null;
  const name = id.replace(/^activity\//, "");
  const count = row.detail?.authored ? Number(row.detail.authored) : undefined;
  return <PlaceButton href={addressOf(id)} glyph={glyphs[name] ?? "home"} label={count ? `${show(row.title)} · ${ui("activity.waiting", { count: number(count) })}` : show(row.title)} current={activityOf(place) === name} count={count} />;
}

/// The places the core's shell row lists, as icons down the left edge; the owner's one count sits on Home. The page lists only the places there are.
export function ActivityBar({ place }: { place: string }) {
  const shell = useRow("place/shell");
  return <Box as="nav" className="activity-bar" label={ui("nav.label")}>{(shell?.children ?? []).map((id) => <Activity key={id} id={id} place={place} />)}</Box>;
}
