import { RailRow, RailRows, RailSection } from "@daoris/ui/context";
import { ShelfRows } from "@daoris/ui/outputs";
import type { Row } from "../gen/views.ts";
import { heldBy, startedFor } from "../core/exchange.ts";
import type { Visit } from "../core/navigation.ts";
import { handOut } from "../core/pressing.ts";
import type { Store } from "../core/store.ts";
import { taskControls } from "../core/tasks.ts";
import { team, waiting } from "../core/team.ts";
import { label, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Checks, History, Result } from "../molecules/delivery.tsx";
import { Fold } from "../molecules/facts.tsx";
import { Lessons } from "../molecules/lesson.tsx";
import { Materials } from "../molecules/materials.tsx";
import { Requirements, TaskButtons, TaskForm } from "../molecules/task.tsx";
import { Attention } from "./attention.tsx";
import { Impact } from "./dependencies.tsx";
import { resultLine } from "./listed.ts";
import { Parts } from "./parts.tsx";
import { TaskPlace } from "./place.tsx";
import { Extensions, Rail } from "./rail.tsx";
import { Regulars } from "./regulars.tsx";
import { Holds, People, Relay } from "./team.tsx";
import "./task-desk.css";

type Props = { row: Row; store: Store; visit: Visit };

// Where this task came from and what grew out of it. What it waits for stands with what holds it up.
function Around({ row: { task }, store, visit }: Props) {
  const { rows } = store.read();
  const links = [
    ...task!.source ? [{ target: task!.source, words: ui("tasks.source") }] : [],
    ...task!.proposal ? [{ target: task!.proposal, words: ui("tasks.proposal") }] : [],
    ...task!.retrospectives.map(target => ({ target, words: ui("views.record.retrospective") })),
  ];
  return links.length > 0 && <RailSection id="rail/related" title={ui("rail.related")} count={links.length}><RailRows>
    {links.map(({ target, words }, i) => <RailRow key={i} icon="checklist" command={target} label={words} detail={rows.get(target)?.text} hint={rows.get(target)?.text} onOpen={() => visit(target)} />)}
  </RailRows></RailSection>;
}

/// The task on screen as something to act on, beside the page that tells it: where it stands and every act it offers first, with the form each needs, then
/// one flat group after another: what holds it up, what came back, its parts, who is on it, how it was checked and the record behind it.
export function TaskDesk({ row, store, visit }: Props) {
  const { id, task } = row, inside = heldBy(store.read().rows, id), { next, brakes, more } = taskControls(row), { materials } = task!;
  return <Box region="task-desk" padding="compact" tabIndex={0} label={ui("beside.work")}>
    <Box layout="stack" padding="compact">
      <Box layout="toolbar">
        <Signal kind={row.signal ?? "rest"} />
        <Text tone={row.signal === "you" ? "attention" : "caption"}>{label(row.detail)}</Text>
        {row.until && <Text tone="caption">{ui("team.until")} <Time brief iso={row.until} /></Text>}
        <Age iso={row.quiet ?? row.at} />
      </Box>
      {next.length + brakes.length > 0 && <Box region="task-acts">
        <TaskButtons row={row} store={store} slot="next" />
        <TaskButtons row={row} store={store} slot="brakes" />
      </Box>}
      <TaskForm row={row} store={store} slots={["next", "brakes", "more"]} />
      {more.length > 0 && <Fold summary={<Text tone="strong">{ui("request.more")}</Text>}><TaskButtons row={row} store={store} slot="more" /></Fold>}
      {waiting(store.read(), inside, id).waits.length > 0 && <Attention store={store} visit={visit} within={inside} own={id} />}
    </Box>
    <Rail store={store} kind="task" groups={{
      "rail/holds": <Holds row={row} store={store} visit={visit} />,
      "rail/place": <TaskPlace row={row} store={store} visit={visit} />,
      "rail/result": <Result row={row} store={store} link={visit}
        files={<Box region="result-files"><ShelfRows items={task!.result?.files?.map(file => resultLine({ store, subject: row, visit }, file)) ?? []} /></Box>} />,
      "rail/parts": <Parts row={row} store={store} visit={visit} />,
      "rail/team": <People members={team(store.read().rows, id).filter(member => !member.task && !startedFor(store.read().rows, member.row))} store={store} visit={visit} />,
      "rail/regulars": handOut(store, row) && <Regulars row={row} store={store} visit={visit} />,
      "rail/relay": <Relay row={row} store={store} visit={visit} />,
      "rail/checks": <Checks row={row} link={visit} />,
      "rail/related": <Around row={row} store={store} visit={visit} />,
      "rail/request": <RailSection id="rail/request" title={ui("request.given")} count={materials.length || undefined} startsFolded summary={task!.brief.split("\n")[0]}><Box data-page-slot="" padding="compact" layout="stack">
        <Paragraph lines>{task!.brief}</Paragraph>
        <Materials materials={materials} open={name => store.choosePane({ tab: "materials", path: "file/" + name })} />
      </Box></RailSection>,
      "rail/panels": <Extensions store={store} />,
      "rail/record": <RailSection id="rail/record"><Box data-page-slot="" padding="compact" layout="stack">
        {task!.repository && !task!.pin && <Requirements store={store} row={"requirements/" + id} destination={task!} />}
        {task!.repository && <Impact row={row} turn={store.dependencyPage} />}
        <Lessons row={row} link={visit} store={store} />
        <History row={row} link={visit} store={store} />
      </Box></RailSection>,
    }} />
  </Box>;
}
