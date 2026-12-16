import type { BoardTask, Row } from "../gen/views.ts";
import { say, ui } from "../core/translate.ts";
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

export function Board({ board, rows }: { board: Row; rows: ReadonlyMap<string, Row> }) {
  function item(id: string): React.ReactNode {
    const row = rows.get(id);
    if (!row?.task) return null;
    const { text, state, detail, task, children } = row;
    return <Box key={id} layout="stack" data={id}>
      <Fold summary={<>
        {state && <Text tone="live">{say(state)}</Text>}
        {task.retrospective && <Text tone="strong">{say(task.retrospective)}</Text>}
        <Text tone="strong">{text}</Text>
        <Text>{task.repository} · {task.role}</Text>
        {detail && <Text>{say(detail)}</Text>}
        {task.after && <Text tone="muted">{say(task.after)}</Text>}
        <Wait row={row} />
        {task.notes[0]?.action && <Text tone="strong">{say(task.notes[0].action)}</Text>}
        {task.notes.length > 0 && <Text tone="caption">{ui("notes")} {task.notes.length}</Text>}
      </>}>
        <Box layout="stack" padding="start" tone="accent">
          <Paragraph lines>{task.brief}</Paragraph>
          <Evidence commit={task.commit} landings={task.landings} requirements={task.requirements} notes={task.notes} />
          <History history={task.history} />
        </Box>
      </Fold>
      {children.length > 0 && <Box layout="stack" padding="start" tone="accent">{children.map(item)}</Box>}
    </Box>;
  }
  return <Box as="section" region="board" edge="section" layout="stack">
    <Heading>{ui("views.board")} <Text tone="faint">{board.words.args?.number}</Text></Heading>
    {board.children.map(item)}
  </Box>;
}
