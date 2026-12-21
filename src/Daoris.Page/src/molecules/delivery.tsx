import { useEffect, useRef } from "react";
import type { BoardCheck, BoardLanding, BoardNote, BoardResult, FixAttempt, Row, TaskPin } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import type { HistoryMove } from "../core/tasks.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, Download } from "../atoms/button.tsx";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Materials } from "./materials.tsx";
import { Time } from "../atoms/time.tsx";
import { Output, Timeline } from "../atoms/timeline.tsx";
import { Facts, Fold } from "./facts.tsx";
import { OperationFeedback } from "./press.tsx";

type Link = (target: string) => void;

function Session({ id, link }: { id: string; link: Link }) {
  return <Button variant="ghost" onClick={() => link("session/" + id)}>{ui("views.entry.session", { name: id })}</Button>;
}

function Candidate({ pin }: { pin: TaskPin }) {
  return <Facts items={[
    [ui(pin.merged ? "tasks.merged" : "candidate"), pin.commit],
    [ui("views.land.tree"), pin.tree],
    [ui("views.land.head"), pin.head],
    [ui("tasks.landCommand"), pin.command],
  ]} />;
}

function Check({ check, link }: { check: BoardCheck; link: Link }) {
  const { name, scope, role, review, state, reason, output } = check;
  return <Box edge="top">
    <Fold summary={<>
      <Text tone="strong">{name}</Text>
      {role && <Text>{role} · {scope}</Text>}
      <Text tone={reason ? "warning" : "state"}>{say(state)}</Text>
      {review && <Text tone="strong">{say(review.verdict)}</Text>}
      {check.carried && <Text tone="muted">{say(check.carried)}</Text>}
    </>}>
      <Box layout="stack">
        <Facts items={[
          [ui("candidate"), check.commit],
          [ui("views.land.tree"), check.tree],
          [ui("tasks.run"), check.run],
          [ui("tasks.round"), check.round > 1 && check.round],
        ]} />
        {reason && <Paragraph lines>{reason}</Paragraph>}
        {output !== undefined && (output ? <Output label={ui("output")} text={output} /> :
          <Text tone="muted">{ui("tasks.emptyOutput")}</Text>)}
        {review && <>
          <Facts items={[
            [ui("views.review.reader"), <Session id={review.session} link={link} />],
            [ui("actual"), [review.provider, review.model].join(" · ")],
            [ui("effort"), review.effort ?? ui("views.unreported")],
            [ui("views.review.family"), review.family],
            [ui("tasks.revision"), review.revision],
            [ui("tasks.patch"), review.patch],
          ]} />
          {review.fallback && <Text tone="muted">{ui("views.review.fallback")}</Text>}
          {review.findings && <><Text tone="strong">{ui("views.review.findings")}</Text>
            <Paragraph lines>{review.findings}</Paragraph></>}
        </>}
      </Box>
    </Fold>
  </Box>;
}

function Landing({ landing }: { landing: BoardLanding }) {
  return <Box edge="top">
    <Fold summary={<>
      <Text tone="strong">{ui("views.land.title")} · {say(landing.state)}</Text>
      <Text tone="muted">{landing.line}</Text>
    </>}>
      <Facts items={[
        [ui("candidate"), landing.commit],
        [ui("views.land.head"), landing.head],
        [ui("views.land.tree"), landing.tree],
        [ui("tasks.proof"), landing.proof && say(landing.proof)],
      ]} />
      {landing.paths.length > 0 && <><Text tone="strong">{ui("views.land.paths")}</Text>
        <Paragraph lines>{landing.paths.join("\n")}</Paragraph></>}
      {landing.reason && <Paragraph lines>{landing.reason}</Paragraph>}
    </Fold>
  </Box>;
}

function Fix({ fix, link }: { fix: FixAttempt; link: Link }) {
  return <Box layout="stack" edge="top">
    <Box layout="toolbar">
      <Text tone="strong">{ui("tasks.fix")}</Text>
      {fix.session && <Session id={fix.session} link={link} />}
    </Box>
    <Facts items={[
      [ui("tasks.answers"), fix.checks.length ? fix.checks.map(check =>
        [check.name, check.role, check.scope].filter(Boolean).join(" · ")).join("\n") : ui("views.land.title")],
      [ui("tasks.before"), fix.before.commit + " · " + fix.before.tree],
      [ui("tasks.submitted"), fix.submitted && fix.submitted.commit + " · " + fix.submitted.tree],
    ]} />
  </Box>;
}

function Note({ note }: { note: BoardNote }) {
  return <Box edge="top">
    {note.action && <Text tone="strong">{say(note.action)} </Text>}
    <Text tone="muted">{say(note.author)}</Text>
    {note.text && <Paragraph lines>{note.text}</Paragraph>}
  </Box>;
}

type Props = { row: Row; link: Link; store: Store };

function History({ row, link, store }: Props) {
  const { actions } = store;
  const page = store.tasks.history(row.id);
  const { bookmark, revision } = row.task!;
  // The watch can deliver the visit before or after the reply.
  const visit = page && page.start === bookmark?.start ? bookmark : undefined;
  const operation = actions.operation(row.id, "record");
  const busy = actions.busy(row.id, "record");
  const controls = useRef<HTMLElement>(null);
  const expanded = useRef(false);
  // Discard removes the uncertain operation. Keep a successful reply in place
  // while its visit is still on the way from the watch.
  useEffect(() => {
    if (expanded.current && !operation && bookmark && !visit) void store.tasks.readRecord(row);
  }, [store, row, operation, bookmark, visit]);
  const read = (move: HistoryMove) => {
    controls.current?.focus();
    void store.tasks.readRecord(row, move);
  };
  return <Fold summary={<Text tone="strong">{ui("views.record.history")}</Text>} onToggle={open => {
    expanded.current = open;
    if (open && !busy) void store.tasks.readRecord(row);
  }}>
    <Box layout="stack" region="timeline">
      <Box layout="toolbar" reference={controls} tabIndex={-1} label={ui("views.record.history")} role="group">
        <Button disabled={busy} onClick={() => read("refresh")}>{ui("press.refresh")}</Button>
        {visit?.previous && <Button disabled={busy} onClick={() => read("previous")}>{ui("map.previous")}</Button>}
        {page?.cursor && <Button disabled={busy || !visit} onClick={() => read("continue")}>{ui("tasks.continue")}</Button>}
        {visit && visit.revision !== revision && <Text tone="warning">{ui("tasks.newer")}</Text>}
      </Box>
      <OperationFeedback actions={actions} operation={operation} />
      {page && (page.entries.length ? <Timeline label={ui("views.record.history")} items={page.entries.map(event => ({
        key: event.seq, body: <Box layout="stack">
          <Box layout="toolbar">
            <Text tone="muted"><Time iso={event.at} /> · #{event.seq}</Text>
            {event.claim && <Text tone="caption">{ui("tasks.claim")} #{event.claim}</Text>}
            {event.pin && event.pin.seq !== row.task!.pin?.seq && <Text tone="warning">{ui("tasks.replaced")}</Text>}
          </Box>
          <Box layout="toolbar">
            <Text tone="strong">{say(event.state)}{event.outcome && <> · {say(event.outcome)}</>}</Text>
            {event.author && <Text>{say(event.author)}</Text>}
            {event.session && <Session id={event.session} link={link} />}
            {event.waitingFor?.map(({ target, words }) => target && <Button key={target} command={target} onClick={() => link(target)}>
              {say(words)} {store.read().rows.get(target)?.text ?? target}
            </Button>)}
          </Box>
          {event.fix && <Fix fix={event.fix} link={link} />}
          {event.pin && event.checks && <Candidate pin={event.pin} />}
          {event.checks?.map((check, index) => <Check key={index} check={check} link={link} />)}
          {event.landing && <Landing landing={event.landing} />}
          {event.result && <Result result={event.result} row={row} store={store} link={link} />}
          {event.note && <Note note={event.note} />}
        </Box>,
      }))} /> : <Text tone="muted">{ui("tasks.emptyPage")}</Text>)}
    </Box>
  </Fold>;
}

// Plain work's result as it came back: the text itself first, then who wrote and who read it, and what actually ran.
// A part's reply names the request it goes back to; only that request's whole result is read.
function Result({ result, row, store, link }: Props & { result: BoardResult }) {
  const reply = row.task?.answers && !row.task.repository;
  const title = row.task?.repository ? "tasks.submission" : reply ? "tasks.reply" : "tasks.result";
  const writer = store.read().rows.get("session/" + result.writer)?.evidence.ran;
  const reader = result.reader;
  return <Box edge="top" layout="stack" region="task-result">
    <Text tone="strong">{ui(title)}{result.verdict && <> · {say(result.verdict)}</>}</Text>
    <Paragraph lines>{result.text}</Paragraph>
    {/* The text as read: a result still being read is not yet the one to keep. */}
    {!result.reading && result.text && <Box layout="toolbar">
      <Download name={(row.text || ui(title)).replace(/[\\/:*?"<>|]/g, "_") + ".txt"} text={result.text}>{ui("tasks.download")}</Download>
    </Box>}
    <Facts items={[
      [ui("tasks.changes"), result.changes > 0 && result.changes],
      [ui("tasks.writer"), <Session id={result.writer} link={link} />],
      [ui("actual"), writer ? [writer.provider, writer.model ?? ui("views.unreported")].join(" · ") : ui("views.unreported")],
      [ui("effort"), writer?.effort ?? ui("views.unreported")],
      [ui("views.review.reader"), reader && <Session id={reader.session} link={link} />],
      [ui("actual"), reader && [reader.provider, reader.model].filter(Boolean).join(" · ")],
      [ui("effort"), reader && (reader.effort ?? ui("views.unreported"))],
      [ui("views.review.family"), reader?.family],
    ]} />
    {result.reading && <Text tone="wait">{ui("tasks.reading")}</Text>}
    {reply && <Text tone="muted">{ui("tasks.readWithRequest")}</Text>}
    {reader?.fallback && <Text tone="muted">{ui("views.review.fallback")}</Text>}
    {result.findings && <><Text tone="strong">{ui("views.review.findings")}</Text>
      <Paragraph lines>{result.findings}</Paragraph></>}
  </Box>;
}

export function Delivery({ row, link, store }: Props) {
  const task = row.task!;
  return <>
    <Materials materials={task.materials} />
    {task.answers && <Button variant="ghost" onClick={() => link(task.answers!)}>
      {ui("tasks.repliesTo")} · {store.read().rows.get(task.answers)?.text ?? task.answers}
    </Button>}
    {task.previous && <Fold summary={<>
      <Text tone="warning">{ui("tasks.replaced")}</Text><Text>{task.previous.tree}</Text>
    </>}><Candidate pin={task.previous} /></Fold>}
    {task.fix && <Fix fix={task.fix} link={link} />}
    {task.pin && <Candidate pin={task.pin} />}
    {task.outcome && <Text tone="strong">{say(task.outcome)}</Text>}
    {task.result && <Result result={task.result} row={row} store={store} link={link} />}
    {task.hold && <Text tone="wait">{say(task.hold)}</Text>}
    {task.requirements?.map((check, index) => <Check key={index} check={check} link={link} />)}
    {task.landings?.map((landing, index) => <Landing key={index} landing={landing} />)}
    {task.notes.map((note, index) => <Note key={index} note={note} />)}
    <History store={store} row={row} link={link} />
  </>;
}
