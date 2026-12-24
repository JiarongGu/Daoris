import { useId, useLayoutEffect, useRef, useState } from "react";
import type { Row } from "../gen/views.ts";
import type { Store } from "../core/store.ts";
import { few, projectName, recalled, seek, type Result, type Visit } from "../core/navigation.ts";
import { roomName } from "../core/handing.ts";
import { enter, registered } from "../core/opening.ts";
import { siteOf } from "../core/where.ts";
import { useRecall, type Recall } from "../core/recall.ts";
import { composing } from "../core/keys.ts";
import { say, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Match } from "../atoms/match.tsx";
import { Palette } from "../atoms/palette.tsx";
import { Signal } from "../atoms/signal.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Entry } from "../molecules/entry.tsx";
import "./search.css";

type Props = { store: Store; visit: Visit };

/// The one search over everything: where the person was, projects, commands, and every line ever said or done in a task or a conversation.
/// It opens over any place with Ctrl+K and leads to the line itself.
export const Search = part(function Search({ store, visit }: Props) {
  return store.read().seeking && <Panel store={store} visit={visit} />;
});

// Where an entry belongs, in the words of the list: a room after its project.
const placed = ({ groups: { repository, workspace, room } = {} }: Row) => {
  const project = repository ? projectName(repository) : workspace;
  return room ? roomName({ workspace: project, name: room }) : project;
};

// What one result says. An entry stands as it does in the list, with its project.
function Said({ result: { row, hit, project, title, number } }: { result: Result }) {
  if (hit) return <Box as="span" region="search-line">
    <Match before={hit.before} after={hit.after}>{hit.match}</Match>
    <Box as="span" region="search-from">
      <Text tone="caption">{say(hit.words)}</Text>
      {hit.inside && <Text tone="caption">{ui("recall.inside")}</Text>}
      <Time brief iso={hit.at} />
    </Box>
  </Box>;
  if (row) return <Entry row={row} title={title}
    where={[placed(row), row.navigation?.archived && ui("archived")].filter(Boolean).join(" · ")} />;
  return <Box as="span" region="search-name">
    <Icon name={project ? "folder" : "chevron"} /><Text tone="preview">{title}</Text>
    {project && project !== title && <Text tone="meta">{project}</Text>}
    {!!number && <Text tone="faint">{number}</Text>}
  </Box>;
}

// How far the search through the record has come. It never says there is nothing while there is more to read.
function Progress({ found, none, more }: { found: Recall; none: boolean; more: () => void }) {
  const number = String(found.left);
  return <Box region="search-progress" role="status">
    {found.refusal ? <>
      <Text tone="notice">{ui("recall.failed")} {say(found.refusal.words)} {found.refusal.text}</Text>
      <Button onClick={more}>{ui("retry")}</Button>
    </> : found.reading ? <Text tone="caption">{found.left ? ui("recall.reading", { number }) : ui("recall.starting")}</Text>
      : found.next !== undefined ? <Button variant="ghost" onClick={more}>{ui("recall.more", { number })}</Button>
      : none ? <Paragraph tone="soft">{ui("recall.none")}</Paragraph>
      : <Text tone="caption">{ui("recall.done")}</Text>}
  </Box>;
}

const Panel = part(function Panel({ store, visit }: Props) {
  const screen = store.read();
  const { project } = screen.seeking!;
  const [words, type] = useState(screen.seeking!.words ?? "");
  const [whole, open] = useState<string[]>([]);
  const [chosen, choose] = useState<string>();
  const { found, more } = useRecall(store, words, project);
  const field = useRef<HTMLInputElement>(null);
  const list = useId();
  // The panel is modal by now, so its field can take the focus.
  useLayoutEffect(() => field.current?.focus(), []);

  const shelves = seek(screen, words, project).map(shelf => {
    const all = whole.includes(shelf.key) || !!project && shelf.key === "recent";
    return { ...shelf, shown: all ? shelf.results : shelf.results.slice(0, few[shelf.key]) };
  });
  const lines = recalled(found?.places ?? [], screen.rows);
  const results = [...shelves.flatMap(shelf => shelf.shown), ...lines.flatMap(place => place.results)];
  // Until the person moves, Enter opens what stood first when they typed. What the record brings in later does not take its place.
  const current = results.find(result => result.key === chosen) ?? results[0];
  const at = current ? results.indexOf(current) : -1;
  useLayoutEffect(() => {
    if (at >= 0) document.getElementById(list + at)?.scrollIntoView({ block: "nearest" });
  }, [current?.key]);

  function edit(text: string, within = project) {
    type(text);
    open([]);
    choose(seek(screen, text, within)[0]?.results[0]?.key);
  }
  function look(within?: string) {
    store.seek({ project: within });
    edit("", within);
    field.current?.focus();
  }
  function go({ place, target, hit, project: within, number }: Result) {
    if (within && number) return look(within);
    // There is nothing yet to look for inside, so it leads to where work there begins.
    if (within) {
      store.seek();
      enter(store, siteOf(registered(store), { repository: within }));
      return visit("home", "compose");
    }
    store.seek();
    visit(place, target, hit && { row: hit.row, inside: hit.inside });
  }
  const option = (result: Result) => <Button key={result.key} id={list + results.indexOf(result)} role="option"
    variant="ghost" full tabIndex={-1} aria-selected={result === current} title={result.hit ? undefined : result.title}
    onClick={() => go(result)}><Said result={result} /></Button>;

  return <Palette label={ui("searchAll")} close={() => store.seek()}>
    <Box region="search-head" edge="bottom" padding="compact" onKeyDown={event => {
      if (composing(event) || event.target !== field.current) return;
      if (event.key === "Backspace" && project && !words) {
        event.preventDefault();
        look();
        return;
      }
      const step = { ArrowDown: 1, ArrowUp: -1, PageDown: 8, PageUp: -8 }[event.key];
      if (!step || !results.length) return;
      event.preventDefault();
      const last = results.length - 1, next = at + step;
      // One step goes round. A longer one stops at the end it reaches.
      choose(results[Math.abs(step) === 1 ? (next + results.length) % results.length : Math.min(last, Math.max(0, next))]!.key);
    }}>
      <Icon name="search" />
      {project && <Button title={ui("recall.leave")} aria-label={ui("recall.leave")} onClick={() => look()}>
        <Icon name="folder" />{projectName(project)}<Icon name="close" />
      </Button>}
      <Field search={field} label={ui("searchAll")} value={words} edit={edit} submit={() => { if (current) go(current); }}
        hint={project ? ui("recall.in", { project: projectName(project) }) : undefined}
        results={{ id: list, active: at < 0 ? undefined : list + at }} />
    </Box>
    <Box region="search-results" padding="compact" role="listbox" id={list} label={ui("searchAll")}>
      {shelves.map(({ key, title, results: all, shown }) => <Box region="search-shelf" key={key} role="group" label={title}>
        <Box region="search-title">
          <Heading level={3}>{title}</Heading>
          {all.length > shown.length && <Button variant="ghost" onClick={() => {
            open([...whole, key]);
            field.current?.focus();
          }}>{ui("home.all", { number: String(all.length) })}</Button>}
        </Box>
        {shown.map(option)}
      </Box>)}
      {lines.length > 0 && <Box region="search-title"><Heading level={3}>{ui("recall.lines")}</Heading></Box>}
      {lines.map(({ row, title, total, results: found }) => <Box region="search-place" key={row.id} role="group" label={title}>
        <Box region="search-where">
          <Signal kind={row.signal ?? "rest"} /><Text tone="title">{title}</Text>
          {total > found.length && <Text tone="caption">{ui("recall.total", { number: String(total) })}</Text>}
        </Box>
        {found.map(option)}
      </Box>)}
      {!results.length && !found && <Paragraph tone="soft">{ui(screen.rows.has("sessions") ? words ? "noResults" : "list.empty" : "views.replaying")}</Paragraph>}
    </Box>
    {found && <Progress found={found} none={!results.length} more={() => { more(); field.current?.focus(); }} />}
    <Box region="search-keys" edge="top" padding="inline"><Text tone="caption">{ui("recall.keys")}</Text></Box>
  </Palette>;
});
