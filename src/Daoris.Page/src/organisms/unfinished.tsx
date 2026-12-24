import { useState, type ReactElement } from "react";
import { RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { Button, IconButton, Row as Line, StatusDot, Text, TextButton, Truncate } from "@daoris/ui/foundation";
import { Menu } from "@daoris/ui/navigation";
import type { Row } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { groundOf, type Ground } from "../core/handing.ts";
import type { Visit } from "../core/navigation.ts";
import { useRolesAt } from "../core/roles.ts";
import { companionName } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { label, ui } from "../core/translate.ts";
import { at, beside, chooseFor, folderBeside, givable, leftAt, takeOn, waysOf, type Hands } from "../core/unfinished.ts";
import { Time } from "../atoms/time.tsx";
import { Feedback } from "../molecules/press.tsx";
import { toneOf } from "./rail.tsx";

type Props = { store: Store; visit: Visit };
type Given = { /** Who would go on with it, as the person calls them. */ name: string; hands: Hands };

/// The button that gives a task to somebody. It opens on the roles they can do it in, each with what it runs on there, so nobody is put on another model unseen.
function GoOn({ store, visit, task, name, hands, trigger }: Props & Given & { task: Row; trigger: (label: string) => ReactElement }) {
  useRolesAt(store, groundOf(task));
  const ways = waysOf(store, task, hands), said = ui("unfinished.give", { name, task: task.text ?? task.id });
  return <Menu label={said} align="end" trigger={trigger(said)} entries={[
    ...ways.map(({ role, cast, kept, unready }) => ({ id: role, label: ui("unfinished.as", { role }), disabled: unready, onSelect: () => void takeOn(store, task, { companion: hands.companion, role }),
      description: [cast && agentName(cast), unready ? ui("directory.unready") : kept && ways.length > 1 && ui("unfinished.kept")].filter(Boolean).join(" · ") || undefined })),
    { type: "separator" },
    { id: "", label: ui("unfinished.other"), onSelect: () => { chooseFor(store, task, hands); visit(task.id, "reassign"); } },
  ]} />;
}

/// Beside a talk with somebody in a project: the work there that nobody goes on with. Each line leads to the task, and its button gives it to whoever the person
/// is talking with. The talk goes on as it is.
export function Unfinished({ row, store, visit }: Props & { row: Row }) {
  const { request } = row.evidence, { settings } = store.read();
  if (!request || row.task || row.within || request.parent) return null;
  const { companion, role } = request, name = companionName(settings, companion) ?? role, hands = { companion, role }, left = leftAt(store, beside(row), companion);
  return left.length > 0 && <RailSection id="rail/unfinished" title={ui("unfinished.title")} count={left.length} summary={left[0]!.text}>
    <RailRows most={3}>{left.map(one => <RailRow key={one.id} command={one.id} icon="checklist" label={one.text ?? one.id} detail={label(one.detail)} tone={toneOf(one)} hint={[one.text, label(one.detail), ui("unfinished.stays")].filter(Boolean).join("\n")}
      note={folderBeside(row, one)} figure={<Time brief iso={one.at} />} onOpen={() => visit(one.id)} acting actions={givable(store, one, hands) && <GoOn store={store} visit={visit} task={one} name={name} hands={hands} trigger={label => <IconButton size="xs" icon="play" label={label} disabled={store.actions.busy(one.id, "reassign")} />} />}><Feedback actions={store.actions} row={one.id} names={["reassign"]} /></RailRow>)}</RailRows>
  </RailSection>;
}

const some = 3;
/// The same on the card of a companion, under a place they were given.
export function UnfinishedHere({ store, visit, places, name, hands }: Props & Given & { places: readonly Ground[] }) {
  const [all, show] = useState(false), left = leftAt(store, at(places), hands.companion);
  return left.length > 0 && <>
    <Text size="sm" tone="subtle">{ui("unfinished.title")}</Text>
    {(all ? left : left.slice(0, some)).map(one => <Line key={one.id} gap={2} wrap>
      <StatusDot tone={toneOf(one) ?? "neutral"} />
      <Line grow><TextButton tone="neutral" data-command={"left/" + one.id} onClick={() => visit(one.id)}><Truncate>{one.text ?? one.id}</Truncate></TextButton></Line>
      <Text size="xs" tone="subtle">{label(one.detail)}</Text>
      {givable(store, one, hands) && <GoOn store={store} visit={visit} task={one} name={name} hands={hands} trigger={label => <Button size="xs" variant="ghost" trailing="chevronDown" title={ui("unfinished.stays")} aria-label={label}
        busy={store.actions.busy(one.id, "reassign")}>{ui("unfinished.goOn", { name })}</Button>} />}
      <Feedback actions={store.actions} row={one.id} names={["reassign"]} />
    </Line>)}
    {left.length > some && <Line><Button size="xs" variant="ghost" aria-expanded={all} onClick={() => show(!all)}>{all ? ui("show.less") : ui("rail.more", { number: String(left.length - some) })}</Button></Line>}
  </>;
}
