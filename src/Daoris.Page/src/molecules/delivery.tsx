import { useEffect, useRef, type ReactNode } from "react";
import { RailSection } from "@daoris/ui/context";
import { TerminalView } from "@daoris/ui/developer";
import type { BoardCheck, BoardLanding, BoardNote, BoardResult, FixAttempt, Row, TaskPin } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { overtakenOf } from "../core/outputs.ts";
import { replaced, type HistoryMove } from "../core/tasks.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button, Download } from "../atoms/button.tsx";
import { size } from "../atoms/size.ts";
import { Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Timeline } from "../atoms/timeline.tsx";
import { Excerpt } from "./excerpt.tsx";
import { Facts, Fold } from "./facts.tsx";
import { OperationFeedback } from "./press.tsx";

type Link = (target: string) => void;
type Props = { row: Row; link: Link; store: Store };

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
        {output !== undefined && (output ? <TerminalView fit={16} title={ui("output")} text={output} defaultFollow={false} /> :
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

/// The record itself, page by page, for whoever needs more than the story told from it.
export function History({ row, link, store }: Props) {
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
            {event.pin && replaced(event.pin, row.task!.pin) && <Text tone="warning">{ui("tasks.replaced")}</Text>}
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
          {event.result && <><Text tone="strong">{titleOf(row)}</Text><Given result={event.result} row={row} store={store} link={link} /></>}
          {event.note && <Note note={event.note} />}
        </Box>,
      }))} /> : <Text tone="muted">{ui("tasks.emptyPage")}</Text>)}
    </Box>
  </Fold>;
}

const titleOf = ({ task }: Row) => ui(task?.repository ? "tasks.submission" : task?.answers ? "tasks.reply" : "tasks.result");

/// What the work gave back, beside the page that tells how it came about. Its first lines come first, because they are what the person asked for, and the
/// whole is one press away. Who wrote it, who read it and what actually ran stay behind it.
/// A part's reply names the task it goes back to; only that task's whole result is read.
export function Result({ row, store, link, files }: Props & { /** The lines of the files that came with it. */ files: ReactNode }) {
  const result = row.task!.result;
  return result ? <RailSection id="rail/result" title={titleOf(row)} summary={overtakenOf(row)} needed={row.signal === "you"}><Box data-page-slot="" padding="compact">
    <Given result={result} row={row} store={store} link={link} files={files} />
  </Box></RailSection> : null;
}

function Given({ result, row, store, link, files }: Props & { result: BoardResult; files?: ReactNode }) {
  const reply = row.task?.answers && !row.task.repository, title = titleOf(row);
  const rows = store.read().rows, writer = rows.get("session/" + result.writer)?.evidence.ran;
  const reader = result.reader;
  const assessment = [rows.get("session/" + reader?.session)?.who, result.verdict && say(result.verdict)].filter(Boolean).join(" · ");
  const newest = row.task?.result, draft = ui("desk.draft", { number: String(result.number) }), earlier = !!result.overtaken || result.number < (newest?.number ?? 0);
  return <Box layout="stack" region="task-result">
    {result.overtaken && <Text tone="wait">{draft} · {say(result.overtaken)}</Text>}
    <Excerpt tone="read" article text={result.text} />
    {/* The text as read: a result still being read is not yet the one to keep. */}
    {!result.reading && result.text && <Box layout="toolbar">
      <Download name={(row.text || title).replace(/[\\/:*?"<>|]/g, "_") + (earlier ? " " + draft : "") + ".txt"} text={result.text}>{ui(earlier ? "tasks.downloadEarlier" : "tasks.download")}</Download>
      {row.id === store.read().place && result === newest && <Button onClick={() => store.choosePane({ tab: "artifacts" })}>{ui("desk.beside")}</Button>}
    </Box>}
    {!!result.files?.length && <Box layout="stack">
      <Text tone="strong">{ui("desk.resultFiles")}</Text>
      {/* Only the newest version's files open here. An earlier one still names what came with it. */}
      {files ?? <Box layout="toolbar">{result.files.map(({ name, bytes }) => <Text key={name} tone="muted">{name} · {size(bytes)}</Text>)}</Box>}
    </Box>}
    {result.reading && <Text tone="soft">{ui("tasks.reading")}</Text>}
    {reply && <Text tone="muted">{ui("tasks.readWithRequest")}</Text>}
    {result.verdict?.key === "views.review.pass" && result.findings
      ? <Fold summary={assessment}><Paragraph lines>{result.findings}</Paragraph></Fold>
      : (result.verdict || result.findings) && <Box layout="stack" tone="accent" padding="start">
        <Text tone="strong">{assessment}</Text>
        {result.findings && <Paragraph lines>{result.findings}</Paragraph>}
      </Box>}
    {/* Whether the reader stood apart from everyone who wrote it belongs beside its verdict, not among the details. */}
    {reader?.fallback && <Text tone="muted">{ui("views.review.fallback")}</Text>}
    <Fold summary={ui("show.details")}><Facts items={[
      [ui("tasks.changes"), result.changes > 0 && result.changes],
      [ui("tasks.writer"), <Session id={result.writer} link={link} />],
      [ui("actual"), writer ? [writer.provider, writer.model ?? ui("views.unreported")].join(" · ") : ui("views.unreported")],
      [ui("effort"), writer?.effort ?? ui("views.unreported")],
      [ui("views.review.reader"), reader && <Session id={reader.session} link={link} />],
      [ui("actual"), reader && [reader.provider, reader.model].filter(Boolean).join(" · ")],
      [ui("effort"), reader && (reader.effort ?? ui("views.unreported"))],
      [ui("views.review.family"), reader?.family],
    ]} /></Fold>
  </Box>;
}

/// What a repository asked of the change and what became of it, for work that has one.
export function Checks({ row: { task, signal }, link }: { row: Row; link: Link }) {
  const { repository, previous, fix, pin, outcome, hold, requirements = [], landings = [] } = task!;
  if (!repository || !previous && !fix && !pin && !outcome && !hold && !requirements.length && !landings.length) return null;
  return <RailSection id="rail/checks" title={ui("request.checks")} summary={outcome && say(outcome)} needed={!!hold || signal === "you" || signal === "fail"}><Box data-page-slot="" padding="compact" layout="stack">
    {outcome && <Text tone="strong">{say(outcome)}</Text>}
    {hold && <Text tone="wait">{say(hold)}</Text>}
    {requirements.map((check, index) => <Check key={index} check={check} link={link} />)}
    {landings.map((landing, index) => <Landing key={index} landing={landing} />)}
    {fix && <Fix fix={fix} link={link} />}
    {pin && <Fold summary={<Text tone="strong">{ui(pin.merged ? "tasks.merged" : "candidate")}</Text>}><Candidate pin={pin} /></Fold>}
    {previous && replaced(previous, pin) && <Fold summary={<><Text tone="warning">{ui("tasks.replaced")}</Text><Text>{previous.commit}</Text></>}>
      <Candidate pin={previous} />
    </Fold>}
  </Box></RailSection>;
}
