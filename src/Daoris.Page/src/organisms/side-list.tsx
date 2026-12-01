import { show as open } from "../core/overlay.ts";
import { show, ui } from "../core/translate.ts";
import { comboOf } from "../core/keys.ts";
import { addressOf } from "../core/router.ts";
import { useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Kbd } from "../atoms/kbd.tsx";
import { Text } from "../atoms/text.tsx";
import { LabelCount } from "../molecules/label-count.tsx";
import { SideItem } from "../molecules/side-item.tsx";
import "./side-list.css";

function Conversation({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  if (!row) return null;
  return <SideItem href={row.opens ? addressOf(row.opens) : undefined} state={row.state} title={show(row.title)} sub={[row.detail ? show(row.detail) : "", row.waitsOn ? show(row.waitsOn) : ""].filter(Boolean).join(" · ")} iso={row.since ?? row.evidence.asOf} current={row.opens === place} />;
}

function Group({ id, place }: { id: string; place: string }) {
  const row = useRow(id);
  if (!row || row.children.length === 0) return null;
  return (
    <Box as="section" className="side-group" data={id}>
      <LabelCount label={show(row.title)} count={row.children.length} state={row.state} />
      {row.children.map((child) => <Conversation key={child} id={child} place={place} />)}
    </Box>
  );
}

/// The side panel's conversations: the wordmark with the press that starts a new ask, then the sections the core sends (waiting on you, moving now, finished since
/// you left, earlier), each item a mark, a title, one line of where and what, and a time.
export function SideList({ region, place }: { region: string; place: string }) {
  const side = useRow(region);
  const empty = (side?.children ?? []).length === 0;
  return (
    <Box as="aside" className="side-list" label={ui("side.label")}>
      <Box className="side-head">
        <Box className="wordmark"><Text tone="strong">Daoris</Text><Text tone="faint">道衍</Text></Box>
        <Link href={addressOf("home")} className="side-new" label={ui("side.new")}><Icon name="plus" /></Link>
      </Box>
      <Box className="side-search"><Button variant="search" onClick={() => open({ kind: "palette", side: true })}><Icon name="search" /><Text>{ui("side.search")}</Text><Kbd>{comboOf("palette") ?? ""}</Kbd></Button></Box>
      <Box className="side-groups">
        {(side?.children ?? []).map((id) => <Group key={id} id={id} place={place} />)}
        {empty ? <Text tone="faint">{ui("side.empty")}</Text> : null}
      </Box>
    </Box>
  );
}
