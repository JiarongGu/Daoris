import { show as open } from "../core/overlay.ts";
import { counted, show, ui } from "../core/translate.ts";
import { comboOf } from "../core/keys.ts";
import { useBindings } from "../core/use-keys.ts";
import { addressOf, go } from "../core/router.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Count } from "../atoms/chip.tsx";
import { Icon, type Glyph } from "../atoms/icon.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { SideItem } from "../molecules/side-item.tsx";
import "./side-list.css";

/// One session of the side, and under her thread the sessions she opened as linked rows (each the row her stream's handout lists too), one level deep.
function Conversation({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  if (!row) return null;
  const item = <SideItem href={row.opens ? addressOf(row.opens) : undefined} state={row.state} title={show(row.title)} sub={[row.detail ? show(row.detail) : "", row.waitsOn ? show(row.waitsOn) : ""].filter(Boolean).join(" · ")} iso={row.since ?? row.evidence.asOf} current={row.opens === place} data={id} />;
  return row.kind === "thread" && row.children.length > 0
    ? <Box className="side-thread">{item}<Box className="side-linked">{row.children.map((child) => <Conversation key={child} id={child} place={place} />)}</Box></Box>
    : item;
}

/// One section of the side as the core sent it: a link to a place (Settings, with no count), or a titled list of conversations, or the sentence the core
/// gave an empty side.
function Group({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  const head = <LabelCount label={show(row.title)} count={counted(row.title)} state={row.state} />;
  if (row.opens) return <Link href={addressOf(row.opens)} className="side-link" current={row.opens === place}>{head}</Link>;
  return (
    <Box as="section" className="side-group" data={id}>
      {row.class?.split(" ").includes("thread") ? null : row.detail ? <Text tone="faint">{show(row.detail)}</Text> : head}   {/* her thread stands first with no heading */}
      <RowActs row={row} press={press} primary={false} />
      {row.children.map((child) => <Conversation key={child} id={child} place={place} />)}
    </Box>
  );
}

/// A new ask is words at the box that takes them: the press goes Home (where that box is) and puts the cursor in it, whichever place it was pressed in.
function startAsk(event: { preventDefault(): void }): void {
  event.preventDefault();
  go("home");
  const focusBox = (tries: number) => {
    const box = document.querySelector<HTMLElement>(".reading-dock .composer textarea, .reading-dock .composer input");
    if (box) box.focus();
    else if (tries > 0) requestAnimationFrame(() => focusBox(tries - 1));
  };
  requestAnimationFrame(() => focusBox(30));
}

/// Which glyph draws each door the core names (a drawing, not a judgement).
const glyphs: Record<string, Glyph> = { "nav/new": "plus", "nav/home": "home", "nav/you": "you" };

/// One door of the sidebar as the core says it: its glyph and words, and on Home the one count of what waits on the owner. New session goes Home and puts the cursor in the composer; the
/// door of the place the window is in (by the place's own row) is marked current.
function Door({ id, place, at }: { id: string; place: string; at: string }) {
  const row = useRow(id);
  const here = useRow(`place/${place}`);
  if (row?.class !== at || !row.opens) return null;
  const count = row.detail ? show(row.detail) : undefined;
  return (
    <Link href={addressOf(row.opens)} className="side-door" current={id !== "nav/new" && here?.subject === row.opens} onClick={id === "nav/new" ? startAsk : undefined}>
      <Icon name={glyphs[id] ?? "home"} /><Text>{show(row.title)}</Text>{count ? <Count tone="you">{count}</Count> : null}
    </Link>
  );
}

/// The doors the core lists in its shell that stand at the head or at the foot (each row's class says which).
function Doors({ at, place }: { at: string; place: string }) {
  const nav = useRow("shell/nav");
  return <>{(nav?.children ?? []).map((id) => <Door key={id} id={id} place={place} at={at} />)}</>;
}

/// The side panel: the head (the doors the core lists, then the search), what the place's side holds as the core sends it (Home's conversations by where each
/// stands, Settings, Back to sessions and its sections as links; the page decides nothing about what is empty), and the foot, the you row that opens Settings.
export function SideList({ region, place }: { region: string; place: string }) {
  const side = useRow(region);
  const table = useBindings();
  return (
    <Box as="aside" className="side-list" label={ui("side.label")}>
      <Box as="nav" className="side-head" label={ui("nav.label")}><Doors at="head" place={place} /></Box>
      <Box className="side-search"><Button variant="search" onClick={() => open({ kind: "palette", side: true })}><Icon name="search" /><Text>{ui("side.search")}</Text><Kbd>{comboOf(table, "palette") ?? ""}</Kbd></Button></Box>
      <Box className="side-groups">
        {(side?.children ?? []).map((id) => <Group key={id} id={id} place={place} />)}
      </Box>
      <Box className="side-foot"><Doors at="foot" place={place} /></Box>
    </Box>
  );
}
