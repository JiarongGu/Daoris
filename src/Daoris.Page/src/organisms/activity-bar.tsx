import { show, ui } from "../core/translate.ts";
import { addressOf } from "../core/router.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import type { Glyph } from "../atoms/icon.tsx";
import { PlaceButton } from "../molecules/place-button.tsx";
import "./activity-bar.css";

/// Which glyph draws each place the core may name (a drawing, not a judgement; a place with none is drawn with Home's).
const glyphs: Record<string, Glyph> = { home: "home", asks: "asks", studio: "studio", settings: "gear" };

function Activity({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  const here = useRow(`place/${place}`);
  if (!row || row.shape !== "Activity" || !row.opens) return null;
  const count = row.detail ? show(row.detail) : undefined;
  return <PlaceButton href={addressOf(row.opens)} glyph={glyphs[row.opens] ?? "home"} label={count ? `${show(row.title)} · ${count}` : show(row.title)} current={here?.subject === row.opens} count={count} />;
}

/// The places the core's shell row lists, as icons down the left edge; the owner's one count sits on Home, as the row says it. The current one is the activity the
/// open place's own row says it belongs to. The page lists only the places there are.
export function ActivityBar({ place }: { place: string }) {
  const shell = useRow("place/shell");
  return <Box as="nav" className="activity-bar" label={ui("nav.label")}>{(shell?.children ?? []).map((id) => <Activity key={id} id={id} place={place} />)}</Box>;
}
