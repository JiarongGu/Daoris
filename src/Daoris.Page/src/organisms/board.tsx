import type { BoardTask, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { cast, label, say, ui } from "../core/translate.ts";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Treegrid } from "../atoms/treegrid.tsx";
import { Requirements, TaskActions } from "../molecules/task.tsx";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Facts, Fold, Wait } from "../molecules/facts.tsx";

function Evidence(task: Pick<BoardTask, "commit" | "landings" | "requirements" | "notes">) {
  return <>
    {task.commit && <Text tone="muted">{ui("candidate")} · {task.commit}</Text>}
    {task.landings?.map((landing, index) => <Box key={index} edge="top">
      <Fold summary={<>
        <Text tone="strong">{ui("views.land.title")} · {say(landing.state)}</Text>
        <Text tone="muted">{landing.line}</Text>
      </>}>
        <Facts items={[
          [ui("candidate"), landing.commit],
          [ui("views.land.head"), landing.head],
          [ui("views.land.tree"), landing.tree],
        ]} />
        {landing.paths.length > 0 && <><Text tone="strong">{ui("views.land.paths")}</Text>
          <Paragraph lines>{landing.paths.join("\n")}</Paragraph></>}
        {landing.reason && <Paragraph lines>{landing.reason}</Paragraph>}
      </Fold>
    </Box>)}
    {task.requirements?.map(check => {
      const { name, scope, role, review, state, detail } = check;
      const label = <><Text tone="strong">{name}</Text>
        {role && <Text> {role} · {scope} </Text>}
        <Text tone={detail ? "warning" : "state"}>{say(state)}</Text>
        {review && <Text tone="strong"> · {say(review.verdict)}</Text>}</>;
      return <Box key={JSON.stringify([name, scope])} edge="top">
        {review ? <Fold summary={label}>
          <Facts items={[
            [ui("views.review.reader"), ui("views.entry.session", { name: review.session })],
            [ui("actual"), [review.provider, review.model].join(" · ")],
            [ui("effort"), review.effort ?? ui("views.unreported")],
            [ui("views.review.family"), review.family],
          ]} />
          {review.fallback && <Text tone="muted">{ui("views.review.fallback")}</Text>}
          {review.findings && <><Text tone="strong">{ui("views.review.findings")}</Text>
            <Paragraph lines>{review.findings}</Paragraph></>}
        </Fold> : detail ? <Fold summary={label}><Paragraph lines>{detail}</Paragraph></Fold> : label}
      </Box>;
    })}
    {task.notes.map((note, index) => <Box key={index} edge="top">
      {note.action && <Text tone="strong">{say(note.action)} </Text>}
      <Text tone="muted">{say(note.author)}</Text>
      {note.text && <Paragraph lines>{note.text}</Paragraph>}
    </Box>)}
  </>;
}

function History({ history }: Pick<BoardTask, "history">) {
  if (!history?.length) return null;
  return <Fold summary={<Text tone="strong">{ui("views.record.history")} · {history.length}</Text>}>
    {history.map(event => <Box key={event.seq} edge="top" layout="stack">
      <Text tone="muted"><Time iso={event.at} /> · #{event.seq}</Text>
      <Text tone="strong">{say(event.state)}{event.outcome && <> · {say(event.outcome)}</>}</Text>
      {event.author && <Text>{say(event.author)}</Text>}
      {event.session && <Text>{say(event.session)}</Text>}
      {event.wait && <Text tone="wait">{say(event.wait)}</Text>}
      <Evidence commit={event.commit} landings={event.landing && [event.landing]}
        requirements={event.checks} notes={event.note ? [event.note] : []} />
    </Box>)}
  </Fold>;
}

export function Board({ board, store }: { board: Row; store: Store }) {
  const { rows } = store.read(), { actions } = store;
  const filter = actions.draft("board");
  const terms = filter.text.trim().toLowerCase().split(/\s+/);
  const items = new Map<string, { id: string; name: string; children: string[]; cells: React.ReactNode[] }>();
  function link(target: string) {
    if (target.startsWith("task/")) actions.edit("board", { text: "", key: target });
    else if (target.startsWith("session/")) void store.open({ place: target });
    else document.querySelector<HTMLElement>(`[data-row="${CSS.escape(target)}"]`)?.focus();
  }
  function item(id: string): boolean {
    const row = rows.get(id);
    if (!row?.task) return false;
    const { text, state, detail, task } = row;
    const children = row.children.filter(item);
    const holder = task.holder && rows.get(task.holder);
    const assigned = holder && cast(holder.evidence.resolved);
    const words = [text, task.repository, task.role, task.branch, label(state), label(detail), assigned, holder && holder.text].join(" ").toLowerCase();
    if (!children.length && !terms.every(term => words.includes(term))) return false;
    const description = <Fold summary={<>
        {state && <Text tone="live">{say(state)}</Text>}
        {task.retrospective && <Text tone="strong">{say(task.retrospective)}</Text>}
        <Text tone="strong">{text}</Text>
        <Text>{task.repository} · {task.role}</Text>
        <Text tone="muted">{task.branch}</Text>
        {!task.holder && detail && <Text>{say(detail)}</Text>}
        {task.requirements && <Text tone="muted">{ui("tasks.total", { passed: String(task.passed), total: String(task.requirements.length) })}</Text>}
        {!task.predecessor && task.after && <Text tone="muted">{say(task.after)}</Text>}
        {!task.blockers?.length && <Wait row={row} />}
        {task.notes[0]?.action && <Text tone="strong">{say(task.notes[0].action)}</Text>}
        {task.notes.length > 0 && <Text tone="caption">{ui("notes")} {task.notes.length}</Text>}
      </>}>
        <Box layout="stack" padding="start" tone="accent">
          <Paragraph lines>{task.brief}</Paragraph>
          {!task.commit && <Requirements store={store} row={"requirements/" + id} destination={task} />}
          <Evidence commit={task.commit} landings={task.landings} requirements={task.requirements} notes={task.notes} />
          <History history={task.history} />
        </Box>
      </Fold>;
    const links = <Box layout="toolbar">
      {task.holder && <Button onClick={() => link(task.holder!)} title={ui("tasks.visit")}>
        {label(detail)}{assigned && " · " + assigned}
      </Button>}
      {task.predecessor && <Button onClick={() => link(task.predecessor!)}>{label(task.after)}</Button>}
      {task.blockers?.map(({ words, target, text, next }, i) => {
        const reason = <Text tone="wait">{say(words)} {text}
          {target?.startsWith("task/") && rows.get(target)?.text}
          {target?.startsWith("ask/") && "#" + target.slice(4)}
          {next && <> · <Time iso={next} /></>}</Text>;
        return target ? <Button key={i} command={target} onClick={() => link(target)}>{reason}</Button> : <Box key={i}>{reason}</Box>;
      })}
    </Box>;
    items.set(id, { id, children, name: text!, cells: [description, links, <TaskActions row={row} store={store} />] });
    return true;
  }
  const roots = board.children.filter(item);
  return <Box as="section" region="board" edge="section" layout="stack" padding="wide">
    <Box layout="split">
      <Heading>{ui("views.board")} <Text tone="faint">{board.words.args?.number}</Text></Heading>
      <Field label={ui("tasks.filter")} value={filter.text} edit={text => actions.edit("board", { text })} />
    </Box>
    {!roots.length && <Text tone="muted">{ui("noResults")}</Text>}
    <Treegrid label={ui("views.board")} roots={roots} items={items} target={filter.key}
      arrived={() => actions.edit("board", { key: undefined })}
      toggle={(name, open, change) => <Button variant="ghost" aria-expanded={open} onClick={change}
        aria-label={ui(open ? "tasks.collapse" : "tasks.expand", { name })}><Icon name={open ? "down" : "chevron"} /></Button>} />
  </Box>;
}
