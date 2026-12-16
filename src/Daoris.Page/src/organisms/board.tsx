import type { Row } from "../gen/views.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Fold, Wait } from "../molecules/facts.tsx";

export function Board({ board, rows }: { board: Row; rows: ReadonlyMap<string, Row> }) {
  function item(id: string): React.ReactNode {
    const row = rows.get(id);
    if (!row?.task) return null;
    const { text, state, detail, task, children } = row;
    return <Box key={id} layout="stack" data={id}>
      <Fold summary={<>
        {state && <Text tone="live">{say(state)}</Text>}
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
          {task.commit && <Text tone="muted">{ui("candidate")} · {task.commit}</Text>}
          {task.requirements?.map(check => {
            const label = <><Text tone="strong">{check.name}</Text> <Text tone={check.detail ? "warning" : "state"}>{say(check.state)}</Text></>;
            return <Box key={check.name} edge="top">
              {check.detail ? <Fold summary={label}><Paragraph lines>{check.detail}</Paragraph></Fold> : label}
            </Box>;
          })}
          {task.notes.map((note, index) => <Box key={index} edge="top">
            {note.action && <Text tone="strong">{say(note.action)} </Text>}
            <Text tone="muted">{say(note.author)}</Text>
            {note.text && <Paragraph lines>{note.text}</Paragraph>}
          </Box>)}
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
