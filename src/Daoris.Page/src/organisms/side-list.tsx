import { show as open } from "../core/overlay.ts";
import { counted, show, ui } from "../core/translate.ts";
import { comboOf } from "../core/keys.ts";
import { useBindings } from "../core/use-keys.ts";
import { addressOf, go } from "../core/router.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { RowActs } from "../molecules/row-acts.tsx";
import { SideItem } from "../molecules/side-item.tsx";
import "./side-list.css";

function Conversation({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  if (!row) return null;
  return <SideItem href={row.opens ? addressOf(row.opens) : undefined} state={row.state} title={show(row.title)} sub={[row.detail ? show(row.detail) : "", row.waitsOn ? show(row.waitsOn) : ""].filter(Boolean).join(" · ")} iso={row.since ?? row.evidence.asOf} current={row.opens === place} />;
}

/// One section of the side as the core sent it: a link to a place (the Studio's side) with its count, or a titled list of conversations, or the sentence the core
/// gave an empty side.
function Group({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  const press = usePress();
  if (!row) return null;
  const head = <LabelCount label={show(row.title)} count={counted(row.title)} state={row.state} />;
  if (row.opens) return <Link href={addressOf(row.opens)} className="side-link" current={row.opens === place}>{head}</Link>;
  return (
    <Box as="section" className="side-group" data={id}>
      {row.detail ? <Text tone="faint">{show(row.detail)}</Text> : head}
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

/// The side panel: the press that starts a new ask, then what the place's side holds as the core sends it (Home's conversations by where each
/// stands, the Studio's sections as links); the page decides nothing about what is empty.
export function SideList({ region, place }: { region: string; place: string }) {
  const side = useRow(region);
  const table = useBindings();
  return (
    <Box as="aside" className="side-list" label={ui("side.label")}>
      <Box className="side-head">
        <Link href={addressOf("home")} className="side-new" label={ui("side.new")} onClick={startAsk}><Icon name="plus" /></Link>
      </Box>
      <Box className="side-search"><Button variant="search" onClick={() => open({ kind: "palette", side: true })}><Icon name="search" /><Text>{ui("side.search")}</Text><Kbd>{comboOf(table, "palette") ?? ""}</Kbd></Button></Box>
      <Box className="side-groups">
        {(side?.children ?? []).map((id) => <Group key={id} id={id} place={place} />)}
      </Box>
    </Box>
  );
}
