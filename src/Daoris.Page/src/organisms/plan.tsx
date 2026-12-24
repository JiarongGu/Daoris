import { usePlan } from "../core/outputs.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Timeline } from "../atoms/timeline.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Fold } from "../molecules/facts.tsx";
import { Refused } from "../molecules/reader.tsx";
import { Section, WorkLine } from "../molecules/work.tsx";
import type { Desk } from "./desk.ts";

const marks = { pending: "rest", inProgress: "live", completed: "ok" } as const;
const known = (status?: string): status is keyof typeof marks => !!status && status in marks;

/// The steps the agent said it would take and the tasks around them. Read again when the agent reports a new plan or one of those tasks moves.
export function Plan({ store, subject, visit }: Desk) {
  const { rows } = store.read();
  const reply = usePlan(store, subject, true, [...rows.values()].filter(({ kind }) => kind === "task").map(({ id, version }) => id + ":" + version).join("/"));
  if (!reply) return <Paragraph tone="soft">{ui("loading")}</Paragraph>;
  if (!reply.index) return reply.refusal && <Refused refusal={reply.refusal} />;
  const { steps, tasks } = reply.index, brief = subject.evidence.request?.brief;
  return <Box layout="stack">
    {steps.length ? <Section title={ui("inspect.steps")}><Timeline label={ui("inspect.steps")} items={steps.map(({ status, text }, i) => ({
      key: i, mark: <Signal kind={known(status) ? marks[status] : "rest"} />, body: <>
        <Paragraph lines>{text}</Paragraph>
        {status && <Text tone={status === "inProgress" ? "live" : "caption"}>{known(status) ? say({ key: "inspect." + status }) : status}</Text>}
      </>,
    }))} /></Section> : <Paragraph tone="soft">{ui("inspect.noSteps")}</Paragraph>}
    {tasks.length > 0 && <Section title={ui("desk.tasks")} count={tasks.length}>{tasks.map(task => <Box key={task.id} padding={task.depth ? "start" : undefined}>
      <WorkLine icon="answer" name={"› ".repeat(task.depth) + task.title} detail={<Text tone="caption">{say(task.state)}</Text>} open={() => visit(task.id)} />
      {task.blockers.map(({ words, target }) => target && <Button key={target} variant="ghost" onClick={() => visit(target)}>
        {say(words)} {rows.get(target)?.text}
      </Button>)}
    </Box>)}</Section>}
    {brief && <Fold summary={ui("views.entry.brief")}><Paragraph lines>{brief}</Paragraph></Fold>}
  </Box>;
}
