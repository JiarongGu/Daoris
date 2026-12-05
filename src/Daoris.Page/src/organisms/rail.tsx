import { useState, type KeyboardEvent, type PointerEvent } from "react";
import { number, show, ui } from "../core/translate.ts";
import { close } from "../core/overlay.ts";
import { clampWidth, draggedWidth, rowsShown } from "../core/pane.ts";
import { useKeepTab, useKeepWidth, useTab, useWidth, type Kind } from "../core/panel.ts";
import { showRail, toggleRail, useSheetOpen } from "../core/rail.ts";
import { go } from "../core/router.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Count } from "../atoms/chip.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Meter } from "../atoms/meter.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Text } from "../atoms/text.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Boundary } from "./boundary.tsx";
import { RowView } from "./row-view.tsx";
import "./rail.css";

/// A row under a row that is opened: a well (an output) is drawn as it is, any other row in the one anatomy.
function Nested({ id }: { id: string }) {
  const row = useRow(id);
  return row?.shape === "Well" ? <RowView id={id} /> : <PaneRow id={id} />;
}

/// What a start's own reports are called before the start's name (the three rows of one start carry the same title): the page names the kinds the core stands under a part, nothing else.
function kindWord(kind: string): string {
  return kind === "context" ? `${ui("pane.kind.context")}: ` : kind === "mcp" ? `${ui("pane.kind.mcp")}: ` : kind === "usage" ? `${ui("pane.kind.usage")}: ` : "";
}

/// The one anatomy of every row in every pane: its mark, its words, a detail line, a trailing value (how long) and a chevron. A press opens the row in place, under it: what it waits on, its acts, how it is known, the
/// rows it names, and where it goes (a session, the audit). Nothing is opened over the pane and nothing goes back.
function PaneRow({ id }: { id: string }) {
  const row = useRow(id);
  const press = usePress();
  const [open, setOpen] = useState(false);
  if (!row) return null;
  return (
    <Box className="pane-row" data-row={id} data-state={row.state} data-open={open ? "" : undefined}>
      <Button size="sm" variant="ghost" aria-expanded={open} onClick={() => setOpen(!open)}>
        <StateMark state={row.state} quiet />
        <Box className="pane-words">
          <Text tone="strong">{kindWord(row.kind)}{show(row.title)}</Text>
          {row.detail || row.waitsOn ? <Text tone="faint">{[row.waitsOn, row.detail].filter((t) => t).map((t) => show(t!)).join(" · ")}</Text> : null}
        </Box>
        {row.since ? <Age iso={row.since} /> : null}
        <Icon name="chevron" />
      </Button>
      {open ? (
        <Box className="pane-body">
          <RowActs row={row} press={press} primary={false} />
          {row.opens ? <Button size="sm" variant="primary" onClick={() => go(row.opens!)}>{ui("pane.open")}</Button> : null}
          <EvidenceLine evidence={row.evidence} />
          {row.children.map((child) => <Nested key={child} id={child} />)}
        </Box>
      ) : null}
    </Box>
  );
}

/// One pane: its rows, five and then *Show {n} more*, and the line its unit says under them (a figure, or what a pane with nothing in it says: *not reported* is told apart from empty).
function Pane({ id }: { id: string }) {
  const pane = useRow(id);
  const [all, setAll] = useState(false);
  if (!pane) return null;
  const shown = rowsShown(pane.children.length, all);
  return (
    <Box as="section" className="pane" data={id} role="tabpanel">
      {pane.children.length === 0 ? <Text tone="faint">{pane.detail ? show(pane.detail) : ui("rail.empty")}</Text> : (
        <>
          <Box className="pane-rows">{pane.children.slice(0, shown).map((child) => <PaneRow key={child} id={child} />)}</Box>
          {shown < pane.children.length ? <Button size="sm" variant="ghost" onClick={() => setAll(true)}>{ui("pane.more", { n: number(pane.children.length - shown) })}</Button> : null}
          {pane.detail ? <Text tone="faint">{show(pane.detail)}</Text> : null}
        </>
      )}
    </Box>
  );
}

/// A tab at the panel's head: the pane's name, the figure the core gave it and its dot (the stylesheet hides it where the pane is at rest).
function Tab({ id, active, pick }: { id: string; active: boolean; pick: () => void }) {
  const row = useRow(id);
  if (!row) return null;
  const count = row.figures?.count ?? 0;
  return (
    <Button size="sm" variant="ghost" role="tab" aria-selected={active} data-tab={id} onClick={pick}>
      <Text>{show(row.title)}</Text>
      {count > 0 ? <Count>{number(count)}</Count> : null}
      <Box className="rail-dot" data-state={row.state} />
    </Button>
  );
}

/// The panel's left edge, which drags the width and answers the arrow keys; the width is kept where the drag ends. As in Orca's resize handle the edge keeps the distance from the pointer it was grabbed at (an off-centre
/// grab never jumps), the pointer is captured, and a release the window never saw (a buttonless move, a lost capture, a blur, a hidden page) ends the drag. The limits are `core/pane.ts`'s: no narrower than 220, the pane keeps 320.
function Edge() {
  const keep = useKeepWidth();
  const width = useWidth();
  const side = () => document.querySelector(".shell-side")?.getBoundingClientRect().width ?? 0;
  const show = (w: number) => document.documentElement.style.setProperty("--panel-width", `${w}px`);
  const drag = (event: PointerEvent) => {
    event.preventDefault();
    const edge = event.currentTarget as HTMLElement;
    const start = document.querySelector(".shell-rail")?.getBoundingClientRect().width ?? width;
    const [startX, id, reach] = [event.clientX, event.pointerId, side()];
    let last = start;
    edge.setPointerCapture(id);
    const follow = (e: globalThis.PointerEvent) => { last = draggedWidth(start, startX, e.clientX, innerWidth, reach); show(last); };
    const end = () => {
      for (const [target, name, fn] of [[window, "pointermove", move], [window, "pointerup", up], [window, "pointercancel", end], [edge, "lostpointercapture", end], [window, "blur", end]] as const) target.removeEventListener(name, fn as EventListener);
      document.removeEventListener("visibilitychange", hidden);
      if (edge.hasPointerCapture(id)) edge.releasePointerCapture(id);
      keep(last);
    };
    const move = (e: globalThis.PointerEvent) => { if (e.pointerId !== id) return; if (e.buttons === 0) end(); else follow(e); };
    const up = (e: globalThis.PointerEvent) => { if (e.pointerId === id) { follow(e); end(); } };
    const hidden = () => { if (document.visibilityState === "hidden") end(); };
    for (const [target, name, fn] of [[window, "pointermove", move], [window, "pointerup", up], [window, "pointercancel", end], [edge, "lostpointercapture", end], [window, "blur", end]] as const) target.addEventListener(name, fn as EventListener);
    document.addEventListener("visibilitychange", hidden);
  };
  const drawn = () => document.querySelector(".shell-rail")?.getBoundingClientRect().width ?? width;   // what the column shows, which the clamp may hold under the kept width
  const key = (event: KeyboardEvent) => {
    const step = event.key === "ArrowLeft" ? 16 : event.key === "ArrowRight" ? -16 : 0;
    if (step !== 0) { event.preventDefault(); const next = clampWidth(drawn() + step, innerWidth, side()); show(next); keep(next); }
  };
  return <Box className="pane-edge" role="separator" aria-orientation="vertical" aria-label={ui("pane.resize")} aria-valuenow={Math.round(drawn())} tabIndex={0} onPointerDown={drag} onKeyDown={key} />;
}

/// The panel of a place that has one: the tabs of the panes the core sent under `region/rail`, one pane at a time (the one kept for this kind of place), a fault boundary round the pane so one that stops is tried again
/// alone, the close press where the panel is a sheet, and the edge. Until the core has sent the panes it says it is reading, which is not the same as having nothing to show.
export function Rail({ kind }: { kind: Kind }) {
  const region = useRow("region/rail");
  const ids = (region?.children ?? []).filter((id) => id.startsWith("pane/"));
  const [tab, pick] = useTab(kind, ids.map((id) => id.slice("pane/".length)));
  return (
    <Box as="aside" className="rail" label={ui("rail.label")}>
      <Edge />
      <Box className="rail-head">
        <Box className="rail-tabs" role="tablist">{ids.map((id) => <Tab key={id} id={id} active={id === `pane/${tab}`} pick={() => pick(id.slice("pane/".length))} />)}</Box>
        <Box className="rail-close"><Button size="sm-square" variant="ghost" onClick={close} title={ui("rail.close")} aria-label={ui("rail.close")}><Icon name="close" /></Button></Box>
      </Box>
      {region ? <Boundary region key={tab}><Pane id={`pane/${tab}`} /></Boundary> : <Text tone="faint">{ui("rail.loading")}</Text>}
    </Box>
  );
}

function Piece({ id }: { id: string }) {
  const piece = useRow(id);
  return piece ? <Text>{show(piece.title)}</Text> : null;
}

function Chip({ id }: { id: string }) {
  const chip = useRow(id);
  const open = useSheetOpen();
  if (!chip || chip.kind !== "chip") return null;
  return (
    <Button size="sm" variant="ghost" onClick={toggleRail} aria-expanded={open} title={show(chip.title)} aria-label={show(chip.title)}>
      <StateMark state={chip.state} quiet />
      {chip.children.map((piece) => <Piece key={piece} id={piece} />)}
    </Button>
  );
}

/// Under the composer: the fullest window of the account the line runs on, as a ring with its share and reset, its sentence the core's; a press opens the pane it names (Agents), whichever the panel showed.
function Ring({ id }: { id: string }) {
  const ring = useRow(id);
  const keep = useKeepTab();
  if (!ring || ring.kind !== "ring") return null;
  const words = show(ring.title);
  const pane = (ring.children[0] ?? "").slice("pane/".length);
  return (
    <Box className="usage-ring">
      <Button size="sm" variant="ghost" onClick={() => { keep("session", pane); showRail(); }} title={words} aria-label={words}>
        <Meter ring share={ring.figures?.share ?? 0} label={words} />
        <Text tone="soft">{words}</Text>
      </Button>
      {ring.deadline ? <Text tone="faint">{ui("meter.resets")} <Time iso={ring.deadline} brief /></Text> : null}
    </Box>
  );
}

/// The rows the core stands under the composer that are a ring (none where no account the line ran on has a window read).
export function UsageRing() {
  const region = useRow("region/composer");
  return <>{(region?.children ?? []).map((id) => <Ring key={id} id={id} />)}</>;
}

/// Where the panel has no room beside the pane the bar wears one chip, worded by the core from the panel's own rows (*3 of 5 · +120 -30 · 2 at work*); a press opens the panel, over the pane.
export function RailChip() {
  const region = useRow("region/rail");
  return <Box className="rail-chip">{(region?.children ?? []).filter((id) => !id.startsWith("pane/")).map((id) => <Chip key={id} id={id} />)}</Box>;
}
