import { useState } from "react";
import { displayChinese, displayEnglish, DisplayList, DisplayProvider, type Display } from "@daoris/ui/displays";
import type { Row } from "../gen/views.ts";
import { displays } from "../core/desk.ts";
import { leads, outside, phrase, type Tone } from "../core/display.ts";
import { panelsOf } from "../core/extensions.ts";
import type { Visit } from "../core/navigation.ts";
import type { Store } from "../core/store.ts";
import { lang, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Blocks } from "../molecules/display/blocks.tsx";
import "../molecules/display/standard.tsx";
import "./panels.css";

const tones = { plain: "neutral", live: "accent", good: "success", warn: "warning", bad: "danger" } as const satisfies Record<Tone, Display["tone"]>;
const placeOf = (to: string) => outside(to) ? { outside: true, href: to } : leads(to) ? { outside: false, href: "#" + to } : undefined;

/// A panel as the components take it. Its blocks go to the window's own renderers, where a kind a plugin brings is added as well. The slot gives
/// the page's sheets their way back into a component.
function shown({ id, at, panel }: Row, visit: Visit): Display {
  const { title, summary, tone = "plain", trouble, target, blocks } = panel!;
  return { id, title: phrase(title) ?? id, summary: phrase(summary), tone: tones[tone], state: trouble ? "stopped" : "idle", trouble, updatedAt: at,
    blocks: [], content: blocks.length > 0 ? <Box data-page-slot="" layout="stack"><Blocks blocks={blocks} visit={visit} /></Box> : undefined,
    target: target === undefined ? undefined : { to: target, label: ui("inspect.show") } };
}

/// Some panels, one line each, with the open one below its line. A new value changes an open one in place, and one that stopped says why.
export function PanelList({ rows, open, turn, visit }: { rows: Row[]; open?: string; turn?: (id: string | null) => void; visit: Visit }) {
  return <DisplayProvider words={lang === "zh-Hans" ? displayChinese : displayEnglish} places={placeOf}
    onVisit={({ to, outside }) => { if (!outside) visit(to); }}>
    <DisplayList single level={2} label={ui("views.panels")} displays={rows.map(row => shown(row, visit))}
      open={turn && (open === undefined ? [] : [open])} onOpenChange={turn && (now => turn(now[0] ?? null))} />
  </DisplayProvider>;
}

/// What the installed extensions show for the page that is open. The first one stands open until the person turns to another or closes it. The one
/// they turned to stays open while its content changes, and is open again when they come back to a page that has it. One that was asked for by name
/// comes first.
export const Panels = part(function Panels({ store, visit }: { store: Store; visit: Visit }) {
  const [choice, choose] = useState<{ asked?: string; open: string | null }>();
  const here = displays(store.read()), pane = store.pane(), asked = pane?.tab === "displays" ? pane.path : undefined;
  const turned = choice?.asked === asked ? choice?.open : undefined;
  const open = here.find(({ id }) => id === turned) ?? (turned === null ? undefined : panelsOf(here, asked)[0] ?? here[0]);
  return <>
    <Box region="panels"><PanelList rows={here} open={open?.id} turn={open => choose({ asked, open })} visit={visit} /></Box>
    <Box layout="toolbar" padding="compact" edge="top">
      <Button variant="ghost" onClick={() => visit("settings", "extensions")}><Text tone="muted">{ui("beside.manage")}</Text></Button>
    </Box>
  </>;
});
