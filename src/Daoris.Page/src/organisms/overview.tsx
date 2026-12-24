import { ContextRail, RailRow, RailRows, RailSection, useUsageReading } from "@daoris/ui/context";
import { ParticipantMark } from "@daoris/ui/conversation";
import { IconButton, StateMark } from "@daoris/ui/foundation";
import { ShelfRows } from "@daoris/ui/outputs";
import type { Brought, Row } from "../gen/views.ts";
import { addTo, fillingOf, firstLine, lessonsOf, reachesOf } from "../core/context.ts";
import { taskOf } from "../core/desk.ts";
import { baseName } from "../core/files.ts";
import { titled, type Visit } from "../core/navigation.ts";
import { gistOf, materialsOf, overview, useHanded, useOutputs, usePlan } from "../core/outputs.ts";
import { heldBy, startedFor } from "../core/exchange.ts";
import { broughtTo, placed, related } from "../core/overview.ts";
import { handOut } from "../core/pressing.ts";
import { useQuery } from "../core/query.ts";
import { companionLabel } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { formOf } from "../core/tasks.ts";
import { team, waiting } from "../core/team.ts";
import { amount, label, say, ui } from "../core/translate.ts";
import { readingOf } from "../core/usage.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Time } from "../atoms/time.tsx";
import { detailOf } from "../molecules/filling.ts";
import { TaskForm } from "../molecules/task.tsx";
import { Attention } from "./attention.tsx";
import { toNote } from "./context.tsx";
import { glance, handedLine } from "./listed.ts";
import { Parts } from "./parts.tsx";
import { Place } from "./place.tsx";
import { Extensions, Rail, toneOf } from "./rail.tsx";
import { Regulars } from "./regulars.tsx";
import { TaskDesk } from "./task-desk.tsx";
import { People } from "./team.tsx";
import { Unfinished } from "./unfinished.tsx";
import { partner } from "../molecules/people.ts";
import "./overview.css";

type Props = { row: Row; task?: Row; store: Store; visit: Visit };

/// A group leads to the whole of what it lists with one press beside its name.
const More = ({ name, open }: { name: string; open: () => void }) => <IconButton size="xs" icon="arrowUpRight" label={name} onClick={open} />;

/// The task this conversation works on, with what was asked, so none is read without the request it serves.
function Serves({ task, visit }: Props & { task: Row }) {
  const { brief, result } = task.task!, open = () => visit(task.id);
  const repeated = task.text && brief.trimStart().startsWith(task.text.replace(/…$/, "").trim());
  return <RailSection id="rail/task" title={ui("rail.task")} summary={task.text}><RailRows>
    <RailRow icon="checklist" label={task.text ?? task.id} detail={label(task.detail)} tone={toneOf(task)} hint={[repeated ? brief : task.text, label(task.detail)].filter(Boolean).join("\n")} note={repeated ? undefined : brief} onOpen={open} />
    {result && <RailRow icon="fileText" label={ui("tasks.result")} detail={result.verdict && !result.overtaken ? say(result.verdict) : firstLine(gistOf(result))} onOpen={open} />}
  </RailRows></RailSection>;
}

const marks = { completed: "done", inProgress: "running" } as const;

/// The steps the agent said it would take. It is asked again only when the agent reports something new, and a long plan keeps what is over behind one line.
function Progress({ row, store }: Props) {
  const reply = usePlan(store, row, !!store.read().rows.get("place/" + row.id)?.outputs);
  const steps = reply?.index?.steps ?? [];
  if (!steps.length) return null;
  const over = steps.filter(step => step.status === "completed"), long = steps.length > 7;
  const line = ({ text, status }: typeof steps[number], i: number) => <RailRow key={i} mark={<StateMark size={16} iconOnly state={marks[status as keyof typeof marks] ?? "queued"} />} label={text} hint={text} />;
  return <RailSection id="rail/progress" title={ui("rail.progress")} count={`${over.length} / ${steps.length}`} summary={steps.find(step => step.status === "inProgress")?.text}
    actions={<More name={ui("inspect.plan")} open={() => store.choosePane({ tab: "plan" })} />}>
    {long && <RailRows most={0} more={ui("team.back", { number: String(over.length) })}>{over.map(line)}</RailRows>}
    <RailRows most={6}>{(long ? steps.filter(step => step.status !== "completed") : steps).map(line)}</RailRows>
  </RailSection>;
}

/// What came of the work, the same lines as among the results, each one press from being read there.
function Made({ row, store, visit }: Props) {
  const all = overview(useOutputs(store, row).index?.artifacts ?? []), items = glance({ store, subject: row, visit }, all);
  return items.length > 0 && <RailSection id="rail/outputs" title={ui("inspect.artifacts")} count={items.length} summary={all.files[0] && baseName(all.files[0].path)}
    actions={<More name={ui("inspect.open")} open={() => store.choosePane({ tab: "artifacts" })} />}><ShelfRows items={items} most={4} /></RailSection>;
}

/// The files the person handed over. Those that came with the first words are known at once, and later ones once the host has listed them.
function Given({ row, task, store, visit }: Props) {
  const later = materialsOf(useHanded(store, row)?.materials ?? []), first: readonly { name: string }[] = task?.task?.materials ?? row.evidence.request?.files ?? [];
  const files = [...first.filter(({ name }) => !later.some(file => file.name === name)).map(({ name }) => ({ key: "file/" + name, name, versions: [] })), ...later];
  return files.length > 0 && <RailSection id="rail/given" title={ui("desk.handed")} count={files.length} actions={<More name={ui("materials")} open={() => store.choosePane({ tab: "materials" })} />}>
    <ShelfRows items={files.map(file => handedLine({ store, subject: row, visit }, file))} most={3} />
  </RailSection>;
}

const from = ({ name, from, path }: Brought) => [name, say({ key: "context.setup." + from }), path].filter(Boolean).join(" · ");

/// What the agent works from, with how much room it takes. Each line opens the whole of it, where it can also be put right.
function Known({ row, task, store }: Props) {
  const { rows, status } = store.read(), { request } = row.evidence, reading = readingOf(rows, row.id);
  // The same count the panel beside the model draws, so the two never disagree on how full it is.
  const used = useUsageReading(detailOf(fillingOf(reading, undefined, row.compaction)));
  if (!request && !reading?.live) return null;
  const { carried, unplaced } = lessonsOf(row, task), learned = [...carried, ...unplaced], [reach] = reachesOf(row, task, status?.asks);
  const books = broughtTo(rows, row)?.here.find(({ part }) => part === "instructions")?.items ?? [], open = () => store.choosePane({ tab: "context" });
  return <RailSection id="rail/context" title={ui("inspect.context")} summary={used?.figure} actions={<>
    {reach && <IconButton size="xs" icon="plus" label={ui("context.add")} onClick={() => { addTo(store, row, reach); toNote(); }} />}
    <More name={ui("context")} open={open} />
  </>}><RailRows>
    {used && <RailRow icon="layers" label={ui("rail.used")} figure={used.figure} tone={used.tone} hint={[used.detail, used.warning].filter(Boolean).join(" · ")} onOpen={open}
      meter={{ share: used.share, label: ui("rail.used"), text: used.figure, tone: used.tone }} />}
    {request?.companion && <RailRow mark={<ParticipantMark who={partner(row, store.read().settings)} size={20} />} label={ui("companion")} detail={companionLabel(store.read().settings, request.companion)} onOpen={open} />}
    {request?.role && <RailRow icon="person" label={ui("context.setting")} detail={request.role} onOpen={open} />}
    {books.map((book, i) => {
      const same = books.some(other => other !== book && other.from === book.from && other.name === book.name);
      const folder = same && book.path ? placed(book.path)?.within || (book.from === "project" ? row.folder ?? request?.folder : undefined) : undefined;
      return <RailRow key={i} icon="book" label={book.name} detail={placed(folder)?.name ?? say({ key: "context.setup." + book.from })} hint={from(book)} onOpen={open} />;
    })}
    {learned.length > 0 && <RailRow icon="bookmark" label={ui("context.lessons")} figure={learned.length} hint={learned.map(({ text }) => text).join("\n")} onOpen={open} />}
  </RailRows></RailSection>;
}

/// What the agent can reach for: what its own program found here when it was opened, and what the role is given today. A thing it had to go without stands
/// first and says why.
function Tools({ row, store, visit }: Props) {
  const { rows, status, settings } = store.read(), { request } = row.evidence, { repository, room, workspace } = request?.place ?? {};
  const reply = useQuery(() => request?.role && status?.ready ? store.actions.query("home", 0, "preview", { role: request.role, workspace, repository, room: repository ? undefined : room }) : undefined,
    [store, row.id, status?.stream], { revalidate: status?.ready + "/" + settings?.hash });
  const setup = broughtTo(rows, row), given = reply?.preview?.plugins ?? [], open = () => store.choosePane({ tab: "context" });
  const of = (name: string) => setup?.here.find(({ part }) => part === name)?.items ?? [], reached = [...of("mcp"), ...of("plugins")], skills = of("skills");
  const wrong = setup?.wrong.filter(({ part }) => part !== "instructions") ?? [], names = [...wrong, ...given, ...reached].map(({ name }) => name);
  if (!names.length && !skills.length) return null;
  return <RailSection id="rail/tools" title={ui("rail.tools")} count={names.length || undefined} summary={names.join(", ") || say({ key: "settings.part.skills" })} startsFolded={!wrong.length}>
    <RailRows most={5}>
      {wrong.map((item, i) => <RailRow key={"wrong/" + i} icon="alert" label={item.name} detail={say({ key: "context.setup." + item.state })} tone="danger" hint={[from(item), item.detail].filter(Boolean).join("\n")} onOpen={open} />)}
      {given.map(({ name, tools }) => <RailRow key={"given/" + name} icon="tool" label={name} figure={tools.length > 0 ? ui("rail.tools.count", { number: String(tools.length) }) : undefined}
        hint={tools.map(tool => tool.name).join("\n") || undefined} onOpen={() => visit("settings", "plugin/" + name)} />)}
      {reached.map((item, i) => <RailRow key={"reached/" + i} icon="plug" label={item.name} detail={say({ key: "settings.part." + item.part })} hint={from(item)} onOpen={open} />)}
      {skills.length > 0 && <RailRow icon="book" label={say({ key: "settings.part.skills" })} figure={skills.length} hint={skills.map(({ name }) => name).join("\n")} onOpen={open} />}
    </RailRows>
  </RailSection>;
}

const ways = { asked: "asked.by", called: "parent", took: "context.agents.previous", gone: "context.agents.next", from: "branch.opened", branch: "branch.opened" } as const;

/// The conversations this one came out of, those that left it and those that asked it something.
function Related({ row, store, visit }: Props) {
  const { rows } = store.read(), all = related(rows, row);
  return all.length > 0 && <RailSection id="rail/related" title={ui("rail.related")} count={all.length}>
    <RailRows most={4}>{all.map(({ row: other, how, line }) => <RailRow key={other.id} icon={how === "from" || how === "branch" ? "branch" : "chat"} label={titled(other, rows)}
      detail={ui(ways[how])} hint={titled(other, rows)} tone={toneOf(other)} figure={<Time brief iso={other.quiet ?? other.at} />} onOpen={() => visit(other.id, undefined, line ? { row: line } : undefined)} />)}</RailRows>
  </RailSection>;
}

/// What a conversation hands on, over its groups: the form it goes out by, and what waits for the person in a part of it. The conversation's own question and
/// permissions are at its box.
function Handing({ row, store, visit }: Props) {
  const { actions } = store, { id } = row, inside = heldBy(store.read().rows, id);
  const form = handOut(store, row) && actions.draft(formOf(id)).kind === "split" || store.tasks.feedback(id).length > 0, asked = waiting(store.read(), inside, id).waits.length > 0;
  return (form || asked) && <Box layout="stack" padding="compact">
    {form && <TaskForm row={row} store={store} slots={["more"]} />}
    {asked && <Attention store={store} visit={visit} within={inside} own={id} />}
  </Box>;
}

/// What stands beside a page before anyone asks: for a conversation where it works, what it serves and made, who is with it and what it works from; for a
/// task everything that can be done with it. A group with nothing to say is not drawn. Every line leads to the whole of what it names.
export const Overview = part(function Overview({ store, visit }: { store: Store; visit: Visit }) {
  const screen = store.read(), { rows, place } = screen, row = rows.get(place), task = taskOf(screen);
  if (!row) return null;
  if (store.pane()?.tab === "team") return <Box region="overview" padding="compact" tabIndex={0} label={ui("team.title")}>
    <ContextRail label={ui("team.title")}>
      <People members={team(rows, (task ?? row).id)} current={place} store={store} visit={visit} expanded />
    </ContextRail>
  </Box>;
  if (row.task) return <TaskDesk row={row} store={store} visit={visit} />;
  // Whoever works on a part, or was brought in for an answer, stands on that line.
  const members = team(rows, (task ?? row).id).filter(member => !member.task && (member.row.id === place || !startedFor(rows, member.row)));
  return <Box region="overview" padding="compact" tabIndex={0} label={ui("beside.work")}>
    <Handing row={row} store={store} visit={visit} />
    <Rail store={store} kind="session" groups={{
    "rail/place": <Place row={row} store={store} visit={visit} task={task} />,
    "rail/task": task && <Serves row={row} store={store} visit={visit} task={task} />,
    "rail/progress": <Progress key={place} row={row} store={store} visit={visit} />,
    "rail/outputs": <Made key={place} row={row} store={store} visit={visit} />,
    "rail/parts": <Parts key={place} row={task ?? row} store={store} visit={visit} />,
    "rail/unfinished": <Unfinished key={place} row={row} store={store} visit={visit} />,
    "rail/team": (task || members.length > 1) && <People members={members} current={place} store={store} visit={visit} />,
    "rail/regulars": <Regulars row={row} store={store} visit={visit} />,
    "rail/given": <Given key={place} row={row} store={store} visit={visit} task={task} />,
    "rail/context": <Known row={row} store={store} visit={visit} task={task} />,
    "rail/tools": <Tools key={place} row={row} store={store} visit={visit} />,
    "rail/related": <Related row={row} store={store} visit={visit} />,
    "rail/panels": <Extensions store={store} />,
  }} /></Box>;
});
