import type { Row, Location, Unresolved, Covered, Dependency } from "../gen/views.ts";
import type { Actions } from "../core/press.ts";
import type { Rows } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Choice, Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";
import { Facts, Fold } from "../molecules/facts.tsx";
import { Feedback } from "../molecules/press.tsx";

function Where({ at }: { at: Location }) {
  return <Box layout="stack">
    <Text>{at.repo} · {at.path}:{at.line} · {at.source} · {say(at.freshness)}</Text>
    <Text tone="muted">{ui("map.commit")} {at.commit} · {ui("map.blob")} {at.blob}</Text>
  </Box>;
}

function Coverage({ data }: { data: Covered }) {
  return <>
    {data.failure && <Text tone="warning">{data.failure}</Text>}
    {data.commit && <Fold summary={<>
      <Text tone="strong">{ui("map.coverage")}</Text>
      <Text tone="muted">{data.commit} {data.at && <Time iso={data.at} />}</Text>
    </>}>
      <Facts items={[
        [ui("map.readers"), Object.entries(data.readers).map(([reader, count]) => reader + " " + count).join(" · ")],
        [ui("map.skipped"), data.excluded],
        ...Object.entries(data.unread).map(([ext, count]): [string, number] => [ui("map.unread") + " " + (ext || ui("map.noExtension")), count]),
      ]} />
      {data.unreadable.map(issue => <Paragraph key={issue.path}>{ui("map.unreadable")} · {issue.path} · {issue.why}</Paragraph>)}
      {data.notes.map((note, i) => <Paragraph key={i}>{ui("map.note")} · {note.path} · {note.why}</Paragraph>)}
    </Fold>}
  </>;
}

function Gaps({ title, items }: { title: string; items: Unresolved[] }) {
  if (!items.length) return null;
  return <Fold summary={<Text tone="strong">{title} · {items.length}</Text>}>
    {items.map(({ surface, location, candidates }, i) => <Box key={i} edge="top" layout="stack">
      <Text>{surface.kind} · {surface.key}</Text>
      {candidates.length > 0 && <Text tone="warning">{ui("map.candidates")} · {candidates.join(" · ")}</Text>}
      <Where at={location} />
    </Box>)}
  </Fold>;
}

type Props = { actions: Actions; row: Row };
type Paging = { turn: (id: string, page: number) => void };

function Pages({ id, page, pages, turn }: Paging & { id: string; page: number; pages: number }) {
  if (pages <= 1) return null;
  return <Box layout="toolbar">
    <Button disabled={page === 0} onClick={() => turn(id, page - 1)}>{ui("map.previous")}</Button>
    <Text tone="muted">{page + 1} / {pages}</Text>
    <Button disabled={page + 1 === pages} onClick={() => turn(id, page + 1)}>{ui("map.next")}</Button>
  </Box>;
}

function Controls({ actions, row }: Props) {
  const { id, version, dependency, dependencies: list } = row;
  const edge = dependency?.edge;
  const draft = actions.draft(id);
  const repository = edge?.consumer ?? row.text;
  const provider = edge?.provider ?? draft.provider ?? list?.providers[0];
  const kind = edge?.surface.kind ?? draft.kind ?? list?.kinds[0];
  const key = edge?.surface.key ?? draft.key;
  const submit = (name: string) => void actions.run(id, version, name,
    { repository, provider, kind, key, reason: draft.text });
  const reason = <Field label={ui("map.reason")} value={draft.text} edit={text => actions.edit(id, { text })} />;
  return <>
    {edge && reason}
    <Box layout="toolbar">
      {row.acts.map(name => {
        const label = say({ key: "press." + name });
        const button = <Button key={name} disabled={actions.busy(id, name)} onClick={() => submit(name)}>{label}</Button>;
        return list && name === "add" ? <Fold key={name} summary={<Text tone="strong">{ui("map.new")}</Text>}>
          <Box layout="stack">
            <Choice label={ui("map.provider")} value={provider} options={list.providers} edit={provider => actions.edit(id, { provider })} />
            <Choice label={ui("map.kind")} value={kind} options={list.kinds} edit={kind => actions.edit(id, { kind })} />
            <Field label={ui("map.key")} value={key} edit={key => actions.edit(id, { key })} />
            {reason}{button}
          </Box>
        </Fold> : button;
      })}
    </Box>
    <Feedback actions={actions} row={id} names={row.acts} />
  </>;
}

function Edge({ data, turn, controls }: Paging & { data: Dependency; controls?: Props }) {
  const { surface } = data.edge;
  const row = controls?.row;
  return <Box edge="top" data={row?.id}>
    <Fold summary={<>
      <Text tone="strong">{row?.text ?? data.edge.consumer + " → " + data.edge.provider}</Text>
      <Text>{surface.kind} · {surface.key}</Text>
      <Text tone="muted">{say(data.rung)} · {say(data.freshness)}</Text>
      {row?.state && <Text tone="state">{say(row.state)}</Text>}
    </>}>
      <Box layout="stack" padding="start" tone="accent">
        <Pages id={data.id} page={data.locationPage} pages={data.locationPages} turn={turn} />
        {data.consumed.length > 0 && <Text tone="strong">{ui("map.consumed")}</Text>}
        {data.consumed.map((at, i) => <Where key={i} at={at} />)}
        {data.provided.length > 0 && <Text tone="strong">{ui("map.provided")}</Text>}
        {data.provided.map((at, i) => <Where key={i} at={at} />)}
        {data.history.length > 0 && <Text tone="strong">{ui("map.history")}</Text>}
        {data.history.map((item, i) => <Box key={i} edge="top">
          <Text tone="muted">{say(item.action)} · {say(item.author)}</Text>
          <Paragraph lines>{item.reason}</Paragraph>
        </Box>)}
        {controls && <Controls row={controls.row} actions={controls.actions} />}
      </Box>
    </Fold>
  </Box>;
}

export function Impact({ row, turn }: Paging & { row: Row }) {
  const task = row.task!, data = task.impact;
  const id = "impact/" + row.id.slice(5);
  return <Fold summary={<>
    <Text tone="strong">{ui("tasks.affected")}</Text>
    <Text>{(data?.affected ?? task.affected).join(" · ")}</Text>
  </>}>
    <Box layout="stack">
      <Text>{ui("tasks.recorded")} · {task.affected.join(" · ")} · {say(task.coverage)}</Text>
      {task.coverageFailure && <Text tone="warning">{task.coverageFailure}</Text>}
      {data ? <>
        <Text tone="strong">{ui("tasks.liveMap")} · {say(data.status)}</Text>
        <Pages id={id} page={data.page} pages={data.pages} turn={turn} />
        {data.edges.map(edge => <Edge key={edge.id} data={edge} turn={turn} />)}
        <Coverage data={data.coverage} />
      </> : <Text tone="muted">{ui("tasks.noMap")}</Text>}
    </Box>
  </Fold>;
}

export function Dependencies({ rows, actions, turn }: Paging & { rows: Rows; actions: Actions }) {
  const map = rows.get("map");
  if (!map) return null;
  return <Box as="section" region="dependencies" edge="section" layout="stack">
    <Heading>{ui("map.title")} <Text tone="faint">{map.children.length}</Text></Heading>
    {map.children.map(id => {
      const row = rows.get(id)!;
      const list = row.dependencies!;
      const group = (title: string, ids: string[]) => <>
        <Text tone="strong">{title}{list.coverage.commit && list.pages === 1 && <> · {ids.length}</>}</Text>
        {ids.map(child => <Edge key={child} data={rows.get(child)!.dependency!}
          controls={{ row: rows.get(child)!, actions }} turn={turn} />)}
      </>;
      return <Fold key={id} summary={<>
        <Text tone="strong">{row.text}</Text>
        {row.state && <Text tone="muted">{say(row.state)}</Text>}
      </>}>
        <Box layout="stack" padding="start">
          {list.coverage.failure && <Text tone="warning">{ui("map.failure")}</Text>}
          <Pages id={id} page={list.page} pages={list.pages} turn={turn} />
          {group(ui("map.uses"), list.uses)}
          {group(ui("map.usedBy"), list.usedBy)}
          <Gaps title={ui("map.unmatched")} items={list.unmatched} />
          <Gaps title={ui("map.ambiguous")} items={list.ambiguous} />
          <Coverage data={list.coverage} />
          <Controls actions={actions} row={row} />
        </Box>
      </Fold>;
    })}
  </Box>;
}
