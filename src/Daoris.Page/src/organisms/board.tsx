import type { Row } from "../gen/views.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Fold } from "../molecules/facts.tsx";

export function Board({ tasks }: { tasks: Row[] }) {
  return <Box as="section" region="board" edge="section" layout="stack">
    <Heading>{ui("views.board")} <Text tone="faint">{tasks.length}</Text></Heading>
    {tasks.map(({ id, text, state, detail, task }) => task &&
      <Fold key={id} summary={<>
        {state && <Text tone="live">{say(state)}</Text>}
        <Text tone="strong">{text}</Text>
        <Text>{task.repository} · {task.role}</Text>
        {detail && <Text>{say(detail)}</Text>}
        {task.notes.length > 0 && <Text tone="caption">{ui("notes")} {task.notes.length}</Text>}
      </>}>
        <Box layout="stack" padding="start" tone="accent">
          <Paragraph lines>{task.brief}</Paragraph>
          {task.notes.map((note, index) => <Box key={index} edge="top">
            <Text tone="muted">{say(note.author)}</Text>
            <Paragraph lines>{note.text}</Paragraph>
          </Box>)}
        </Box>
      </Fold>)}
  </Box>;
}
