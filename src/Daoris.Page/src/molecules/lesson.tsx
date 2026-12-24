import { TextButton } from "@daoris/ui/foundation";
import type { BoardLesson, Quote, Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { chatOf, goTo, inForce, onItsOwn, whoSaid } from "../core/context.ts";
import type { Visit } from "../core/navigation.ts";
import { formOf } from "../core/tasks.ts";
import { listed, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Excerpt } from "./excerpt.tsx";
import { Facts, Fold } from "./facts.tsx";
import { TaskForm } from "./task.tsx";

/// The row a lesson is put right on: the task, or the conversation where there is none.
type Props = { row: Row; store: Store; link: Visit };

/// What was said that a lesson came from, under whoever said it. Each one leads back to where it stands in its conversation.
function CameFrom({ quotes, store, link }: Omit<Props, "row"> & { quotes: Quote[] }) {
  const { rows, settings } = store.read();
  return <Box layout="stack" region="came-from">{quotes.map((quote, i) => <Box key={i} as="article" layout="stack" tone="accent" padding="start">
    <Text tone="caption">{whoSaid(quote, settings)} · <Time iso={quote.at} /></Text>
    <Excerpt text={quote.text} />
    <Text tone="caption"><TextButton tone="neutral" aria-description={quote.text} onClick={() => goTo(rows, quote, link)}>{ui("lesson.toLine")}</TextButton></Text>
  </Box>)}</Box>;
}

/// One thing learned, its words first. Whose they are and whom they reach stand under them, and the rest of its story waits in a fold.
/// It is put right where it is read: a correction takes its place for every later assignment, and changes nothing already given.
export function LessonEntry({ lesson, row, store, link }: Props & { lesson: BoardLesson }) {
  const { rows, settings } = store.read(), live = inForce(lesson), form = formOf(row.id), draft = store.actions.draft(form), { quotes = [] } = lesson;
  const source = chatOf(rows, lesson.source), others = [...new Set(quotes.filter(({ companion, author }) => author === "person" || !companion || companion !== lesson.companion).map(quote => whoSaid(quote, settings)))];
  const open = draft.kind === "learn" && draft.replaces === lesson.id;
  const name = (id: string) => rows.get(id)?.who ?? ui("views.entry.session", { name: id.slice(8) });
  const start = (withdraw: boolean) => store.tasks.show(row.id, { kind: "learn", text: withdraw ? "" : lesson.text, initial: withdraw ? undefined : lesson.text, replaces: lesson.id, withdraw,
    audience: lesson.companion ? "companion" : lesson.role ? "role" : "project" });
  return <Box as="article" layout="stack" edge="top" padding="small" data={"lesson/" + lesson.id}>
    {lesson.text ? <Excerpt text={lesson.text} tone={live ? undefined : "soft"} /> : <Text tone="soft">{say(lesson.state)}</Text>}
    <Text tone="caption">{!live && lesson.text && <>{say(lesson.state)} · </>}{say(lesson.author)} · {say(lesson.audience)}{others.length > 0 && <> · {ui("lesson.after", { who: listed(others) })}</>}</Text>
    <Box layout="split">
      <Fold summary={ui("tasks.lesson.story")}>{quotes.length > 0 && <CameFrom quotes={quotes} store={store} link={link} />}<Facts items={[
        [ui("record"), "#" + lesson.id], [ui("tasks.lesson.why"), lesson.why || undefined],
        [ui("tasks.lesson.source"), <Button variant="ghost" onClick={() => link(source)}>{rows.get(source)?.text ?? source}</Button>],
        [ui("tasks.lesson.when"), <Time iso={lesson.at} />],
        [ui("tasks.lesson.replaces"), lesson.replaces && "#" + lesson.replaces],
        [ui("tasks.lesson.replacedBy"), lesson.replacedBy && "#" + lesson.replacedBy],
        [ui("tasks.lesson.past"), lesson.sessions.length > 0 && <Box layout="toolbar">{lesson.sessions.map(id =>
          <Button key={id} variant="ghost" onClick={() => link(id)}>{name(id)}</Button>)}</Box>],
      ]} /></Fold>
      {live && !open && (row.task || onItsOwn(row)) && <Box layout="toolbar">
        <Button variant="ghost" aria-description={lesson.text} onClick={() => start(false)}>{ui("tasks.lesson.replace")}</Button>
        <Button variant="ghost" aria-description={lesson.text} onClick={() => start(true)}>{ui("tasks.lesson.withdraw")}</Button>
      </Box>}
    </Box>
    {open && <TaskForm row={row} store={store} slots={["more"]} lesson={lesson.id} />}
  </Box>;
}

/// Everything learned where this task works, newest first. What no longer counts stays readable behind what does.
export function Lessons({ row, link, store }: Props) {
  const { lessons } = row.task!, live = lessons.filter(inForce), past = lessons.filter(lesson => !inForce(lesson));
  const list = (some: BoardLesson[]) => some.map(lesson => <LessonEntry key={lesson.id} lesson={lesson} row={row} store={store} link={link} />);
  return <Fold summary={<><Text tone="strong">{ui("tasks.lessons")}</Text> <Text tone="caption">{live.length}</Text></>}>
    <Box layout="stack" region="lessons">
      <Text tone="soft">{ui(live.length ? "tasks.lesson.future" : "tasks.lesson.empty")}</Text>
      {list(live)}
      {past.length > 0 && <Fold summary={ui("tasks.lesson.ended", { number: String(past.length) })}><Box layout="stack">{list(past)}</Box></Fold>}
    </Box>
  </Fold>;
}
