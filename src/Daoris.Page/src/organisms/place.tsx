import type { ReactNode } from "react";
import { RailFacts, RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { CopyButton, IconButton } from "@daoris/ui/foundation";
import type { Row } from "../gen/views.ts";
import { inCopy } from "../core/branches.ts";
import { scopeOf } from "../core/context.ts";
import type { Visit } from "../core/navigation.ts";
import { enter, registered } from "../core/opening.ts";
import { inUse } from "../core/choosing.ts";
import { locationOf, modelOf, seatOf, terminalOf } from "../core/overview.ts";
import { coming, effortOf, tuned } from "../core/running.ts";
import type { Pane, Store } from "../core/store.ts";
import { nameOf, team } from "../core/team.ts";
import { label, say, ui } from "../core/translate.ts";
import { homeOf, placeName } from "../core/where.ts";
import { pickName } from "../molecules/models.ts";
import { strayNote } from "../molecules/switching.ts";

type Props = { row: Row; store: Store; visit: Visit };
type Where = ReturnType<typeof locationOf>;

const id = "rail/place", details = id + "/details", several = (...words: (string | false | undefined)[]) => [...new Set(words)].filter(Boolean).join(" · ") || undefined;

/// What becomes of the files there, in one sentence.
function wayOf(store: Store, { request, at, copy, repository, room, branch }: Where, task?: boolean) {
  if (request?.readOnly) return ui("rail.readOnly.note");
  const folder = repository && registered(store).find(({ name }) => name === repository)?.folder;
  if (folder && branch && (copy || task)) return ui("where.copy", { folder, branch });
  return request?.own ? ui("rail.own") : room && (copy || !at) ? ui("where.room", { name: room }) : copy ? ui("rail.scratch") : at && ui("where.inPlace", { folder: at.path });
}

/// The group itself. Its details are for whoever wants the whole path and what becomes of the files. They stay open from one page to the next, like the
/// folds of the column.
function Environment({ where, way, whose, system, store, children }: { where: Where; way?: string; whose?: string; system?: string; store: Store; children: ReactNode }) {
  const { folded } = store.look(), open = folded[details] === false && !folded[id], { at, name, branch } = where;
  return <RailSection id={id} title={ui("rail.place")} count={whose} summary={several(name, branch, system)}
    actions={(at || way) && <IconButton size="xs" icon="info" label={ui("rail.details")} aria-expanded={open} onClick={() => store.arrange({ folded: { ...folded, [id]: false, [details]: open } })} />}>
    <RailRows>{children}</RailRows>
    {open && <RailFacts facts={[
      ...at ? [{ id: "path", label: ui("rail.path"), value: at.path, action: <CopyButton size="xs" value={at.path} label={ui("rail.copyFolder")} /> }] : [],
      ...way ? [{ id: "way", label: ui("rail.way"), value: way }] : [],
    ]} />}
  </RailSection>;
}

/// The room, the project or the folder, each told once: a folder that is its project's, or a copy of it, goes by the project's name. The first of them also
/// leads to new work there.
function grounds({ row, store, visit }: Props, { request, at, repository, workspace, room }: Where, browse?: () => void, settings?: () => void) {
  const site = homeOf(registered(store), store.read().rows, row), begin = site.kind !== "gone" && placeName(site) && <IconButton size="xs" icon="compose"
    label={ui("where.begin", { name: site.kind === "folder" ? at?.name ?? site.folder : placeName(site) })} onClick={() => { enter(store, site); visit("home", "compose"); }} />;
  const first = room ? <RailRow key="room" icon="hash" label={room} detail={workspace || ui("room")} hint={settings ? ui("settings.roles") : undefined} onOpen={settings} actions={begin} />
    : !(repository && at) && (repository || workspace) && <RailRow key="project" icon="layers" label={repository || workspace} detail={ui(repository ? "repository" : "workspace")} actions={begin} />;
  return [first, at && <RailRow key="folder" icon="folder" label={at.name} detail={at.within} figure={request?.readOnly && ui("rail.readOnly")} hint={at.path} onOpen={browse} actions={<>
    {!first && begin}<CopyButton size="xs" value={at.path} label={ui("rail.copyFolder")} />
  </>} />];
}

/// Where one conversation works: its project or folder, the branch it goes to, the system and the model its agent runs on, and the program lines that run
/// there. What nobody knows has no line. With others on the same work the group says whose place it is.
export function Place({ row, task, store, visit }: Props & { task?: Row }) {
  const { rows } = store.read(), where = locationOf(row, task), { request, at, repository, workspace, room, branch } = where;
  const seat = seatOf(rows, row), model = modelOf(rows, row), terminal = terminalOf(rows, row), now = inUse(rows, row), next = coming(store, row), open = (tab: Pane["tab"]) => () => store.choosePane({ tab });
  if (!at && !where.project && !room && !model.name) return null;
  const settings = room && request?.place.room === room && request.place.workspace === workspace ? () => {
    void store.editor.visit("roles", { key: request.role ?? "", ...scopeOf(row) });
    visit("settings");
  } : undefined;
  const provider = row.evidence.resolved?.provider, set = seat?.account && !seat.ran ? ui("rail.system.set", { account: seat.account }) : undefined;
  return <Environment where={where} way={wayOf(store, where)} whose={team(rows, (task ?? row).id).length > 1 ? row.groups?.role : undefined} system={seat?.site ? seat.system : undefined} store={store}>
    {grounds({ row: task ?? row, store, visit }, where, open("file"), settings)}
    {branch ? <RailRow icon="branch" label={branch} detail={ui("tasks.branch")} hint={ui("inspect.changes")} onOpen={open("changes")} />
      : repository && <RailRow icon="diff" label={ui("inspect.changes")} onOpen={open("changes")} />}
    {seat && <RailRow icon="monitor" label={seat.system} detail={set ?? seat.account} hint={several(ui("accounts.site"), seat.system, set ?? seat.account)} tone={seat.problem ? "danger" : undefined}
      note={seat.problem ? say(seat.problem) : seat.next && ui("rail.system.next", { account: row.evidence.resolved?.account ?? "", system: seat.next })}
      onOpen={() => visit("settings", seat.account && provider ? "account/" + provider + "/" + seat.account : "accounts")} />}
    {model.name && <RailRow icon="sparkle" label={model.name} detail={several(model.provider, model.effort)} hint={several(ui("rail.model"), model.name, model.provider, model.effort)}
      note={next ? ui("rail.model.next", { to: tuned(now, next.cast) ? effortOf(next.cast) : pickName(rows, next.cast, now) }) : strayNote(store, row)} onOpen={open("context")} />}
    {terminal && <RailRow icon="terminal" label={ui("inspect.terminal")} detail={terminal.terminal && label(terminal.state)}
      hint={terminal.terminal?.command} onOpen={open("terminal")} />}
  </Environment>;
}

/// Where a task goes on: its project, the branch it is for, and each system its agents are on with who is there. A system leads to the conversation there.
export function TaskPlace({ row, store, visit }: Props) {
  const { rows } = store.read(), where = locationOf(row), { at, project, room, branch } = where, holder = rows.get(row.task!.holder ?? "");
  const systems = new Map<string, Row[]>();
  for (const { row: member } of team(rows, row.id)) {
    const seat = member.within === row.id ? seatOf(rows, member) : undefined;
    if (seat) systems.set(seat.system, [...systems.get(seat.system) ?? [], member]);
  }
  if (!at && !project && !room && !systems.size) return null;
  const changes = holder && inCopy(holder) ? () => { store.choosePane({ tab: "changes" }, holder.id); visit(holder.id); } : undefined;
  return <Environment where={where} way={wayOf(store, where, true)} system={several(...systems.keys())} store={store}>
    {grounds({ row, store, visit }, where)}
    {branch && <RailRow icon="branch" label={branch} detail={ui("tasks.branch")} hint={changes && ui("inspect.changes")} onOpen={changes} />}
    {[...systems].map(([system, there]) => <RailRow key={system} icon="monitor" label={system} detail={several(...there.map(member => member.groups?.role || nameOf(member)))}
      hint={several(ui("accounts.site"), system)} onOpen={() => visit(there[0]!.id)} />)}
  </Environment>;
}
