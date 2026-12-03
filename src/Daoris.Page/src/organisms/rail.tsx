import { useEffect, useRef, useState } from "react";
import { counted, show, ui } from "../core/translate.ts";
import { close, overlay } from "../core/overlay.ts";
import { openRailCard, setRailTab, tabShown, toggleRail, useRailTab, useSheetOpen } from "../core/rail.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Meter } from "../atoms/meter.tsx";
import { Time } from "../atoms/time.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { Card } from "../molecules/card.tsx";
import { EvidenceLine } from "../molecules/evidence-line.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { StateMark } from "../molecules/state-mark.tsx";
import { Assistant } from "./assistant.tsx";
import { RowView } from "./row-view.tsx";
import "./rail.css";

/// A row of a card with the press that opens its detail over the cards. A fact has no more to say than its line, so it has no press, unless it names rows under it (a context's parts, a usage's models).
function Item({ id, open }: { id: string; open: (id: string) => void }) {
  const row = useRow(id);
  return (
    <Box className="rail-item">
      <RowView id={id} />
      {row && (row.shape !== "Fact" || row.children.length > 0) ? <Button size="square" variant="ghost" data-opener={id} onClick={() => open(id)} title={ui("rail.detail")} aria-label={ui("rail.detail")}><Icon name="chevron" /></Button> : null}
    </Box>
  );
}

/// One card of the rail: its title with how many stand in it, the figure its unit gave beside it, and its rows. A card with no rows says what its unit says (*not reported*,
/// or the figure of a card that is only empty), else that nothing stands in it yet.
function RailCard({ id, open }: { id: string; open: (id: string) => void }) {
  const card = useRow(id);
  if (!card || card.shape !== "Region") return null;
  const empty = card.children.length === 0;
  return (
    <Card as="section" className="rail-card" data={id}>
      <Box className="rail-card-head">
        <LabelCount label={show(card.title)} count={counted(card.title)} state={card.state} />
        {card.detail && !empty ? <Text tone="faint">{show(card.detail)}</Text> : null}
      </Box>
      {empty ? <Text tone="faint">{card.detail ? show(card.detail) : ui("rail.empty")}</Text> : <Box className="rail-items">{card.children.map((child) => <Item key={child} id={child} open={open} />)}</Box>}
    </Card>
  );
}

/// A row's detail over the cards: what it is and how it is known in full, and the rows under it (an agent's or a check's output, in a well that follows its end). The focus
/// is on Back when it opens, and Esc goes back (before it closes the sheet: one thing at a time) unless the palette or the shortcuts sheet is over it.
function Detail({ id, back }: { id: string; back: () => void }) {
  const row = useRow(id);
  const box = useRef<HTMLElement>(null);
  useEffect(() => { box.current?.querySelector("button")?.focus(); }, []);
  useEffect(() => {
    const onKey = (event: KeyboardEvent) => {
      const over = overlay()?.kind;
      if (event.key !== "Escape" || over === "palette" || over === "keys") return;
      event.preventDefault();
      event.stopPropagation();
      back();
    };
    addEventListener("keydown", onKey, true);
    return () => removeEventListener("keydown", onKey, true);
  }, [back]);
  return (
    <Box className="rail-detail" reference={box}>
      <Button size="sm" variant="ghost" onClick={back}><Icon name="chevron" />{ui("rail.back")}</Button>
      {row ? (
        <>
          <Box className="rail-detail-head"><StateMark state={row.state} /><Heading level={3}>{show(row.title)}</Heading></Box>
          {row.detail ? <Text tone="soft">{show(row.detail)}</Text> : null}
          {row.waitsOn ? <Text tone="faint">{show(row.waitsOn)}</Text> : null}
          <EvidenceLine evidence={row.evidence} />
          {row.children.map((child) => <RowView key={child} id={child} />)}
        </>
      ) : null}
    </Box>
  );
}

/// The cards the core sends under `region/rail` for a session or an ask, and one row's detail opened over them. Until the core has sent them it says it is
/// reading, which is not the same as having nothing to show.
function Cards() {
  const region = useRow("region/rail");
  const [opened, setOpened] = useState<string | null>(null);
  const [from, setFrom] = useState<string | null>(null);   // the card row whose press opened the detail: the focus goes back to it
  const back = () => { setFrom(opened); setOpened(null); };
  useEffect(() => {
    if (opened !== null || from === null) return;
    document.querySelector<HTMLElement>(`.rail [data-opener="${CSS.escape(from)}"]`)?.focus();
    setFrom(null);
  }, [opened, from]);
  if (!region) return <Text tone="faint">{ui("rail.loading")}</Text>;
  return opened ? <Detail id={opened} back={back} /> : <>{region.children.map((id) => <RailCard key={id} id={id} open={setOpened} />)}</>;
}

/// The right region of every place: where the place has cards (a session, an ask) two tabs, its cards and the Daoris assistant, the owner's last choice kept for the
/// window; any other place has the assistant alone. Where the rail is a sheet it has its close press.
export function Rail({ cards }: { cards: boolean }) {
  const tab = tabShown(cards, useRailTab());
  const region = useRow("region/rail");   // its title is what the place's cards are (a session's, an ask's)
  const tabButton = (name: "cards" | "assistant") => (
    <Button size="sm" variant="ghost" aria-pressed={tab === name} onClick={() => setRailTab(name)}>{name === "assistant" ? <><Icon name="desk" />{ui("rail.tab.assistant")}</> : region ? show(region.title) : null}</Button>
  );
  return (
    <Box as="aside" className="rail" label={ui("rail.label")}>
      <Box className="rail-tabs">
        {cards ? <>{tabButton("cards")}{tabButton("assistant")}</> : null}
        <Box className="rail-close"><Button size="sm" variant="ghost" onClick={close}><Icon name="close" />{ui("rail.close")}</Button></Box>
      </Box>
      {tab === "cards" ? <Cards /> : <Assistant />}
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
    <Button size="sm" variant="ghost" onClick={() => { setRailTab("cards"); toggleRail(); }} aria-expanded={open} title={show(chip.title)} aria-label={show(chip.title)}>
      <StateMark state={chip.state} quiet />
      {chip.children.map((piece) => <Piece key={piece} id={piece} />)}
    </Button>
  );
}

/// Under the composer: the fullest window of the account the line runs on, as a ring with its share and reset, its sentence the core's; a press opens the card it names (Usage).
function Ring({ id }: { id: string }) {
  const ring = useRow(id);
  if (!ring || ring.kind !== "ring") return null;
  const words = show(ring.title);
  return (
    <Box className="usage-ring">
      <Button size="sm" variant="ghost" onClick={() => openRailCard(ring.children[0] ?? "")} title={words} aria-label={words}>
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

/// Where the rail has no room beside the pane the bar wears one chip, worded by the core from the rail's own rows (*3 of 5 · +120 -30 · 2 at work*); a press opens the rail, at its cards, over the pane.
export function RailChip() {
  const region = useRow("region/rail");
  return <Box className="rail-chip">{(region?.children ?? []).map((id) => <Chip key={id} id={id} />)}</Box>;
}
