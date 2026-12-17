import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { Pane, Store } from "../core/store.ts";
import { controls } from "../core/press.ts";
import { label, say, ui } from "../core/translate.ts";
import type { PaneIndex, PressReply, Row } from "../gen/views.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Diff } from "../atoms/diff.tsx";
import { ApplicationLink, DocumentPreview } from "../atoms/document.tsx";
import { Field } from "../atoms/field.tsx";
import { Heading, Paragraph, Text } from "../atoms/text.tsx";
import { Output } from "../atoms/timeline.tsx";
import { Time } from "../atoms/time.tsx";
import { Tabs } from "../molecules/tabs.tsx";
import { Facts } from "../molecules/facts.tsx";
import { Feedback } from "../molecules/press.tsx";
import { Terminal } from "../molecules/terminal.tsx";
import { Requests } from "../molecules/permissions.tsx";
import "./inspector.css";

type Props = { store: Store; pane: Pane; session: Row };
const tabs: Pane["tab"][] = ["file", "changes", "terminal", "plan", "artifacts", "preview"];
const title = (name: string) => say({ key: "inspect." + name });

export function Inspector({ store, pane, session, close, overlay }: Props & { close: () => void; overlay: boolean }) {
  const { status, refusal } = store.read();
  const panel = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    // The button that opened this path was part of the previous reading.
    if (!panel.current?.closest("aside")?.contains(document.activeElement)) panel.current?.focus();
  }, [pane]);
  return <>
    <Box padding="regular" edge="bottom" layout="stack">
      <Box layout="split">
        <Heading>{title(pane.tab)}</Heading>
        <Button onClick={close} aria-label={ui("inspect.close")} title={ui("inspect.close")}>×</Button>
      </Box>
      <Tabs panel="inspector" label={ui("inspect.open")} options={tabs} display={title} value={pane.tab}
        choose={key => {
          if (key !== pane.tab) store.choosePane({ tab: key as Pane["tab"],
            ...(key === "file" || key === "preview") && pane.tab !== "artifacts" &&
              { path: pane.path, observation: pane.observation } });
        }} />
    </Box>
    <Box id="inspector" region="inspection" role="tabpanel" aria-labelledby={"inspector-" + pane.tab}
      reference={panel} tabIndex={0} padding="regular">
      {overlay && <Requests cards={status?.asks ?? []} actions={store.actions} />}
      {status?.ready && !refusal ? pane.tab === "terminal" ?
        <Terminal actions={store.actions} row={store.read().rows.get("terminal/" + session.id.slice(8))} folder={session.folder} /> :
        <Reading key={JSON.stringify([pane, status.stream])} store={store} pane={pane} session={session} />
        : <Paragraph>{ui("views.replaying")}</Paragraph>}
    </Box>
  </>;
}

function Plan({ index, session, store }: { index: PaneIndex; session: Row; store: Store }) {
  async function visit(key: string) {
    if (await store.open({ place: "home" })) store.actions.edit("board", { text: "", key });
  }
  return <>
    <Heading level={3}>{ui("views.entry.brief")}</Heading>
    <Paragraph lines>{session.evidence.request?.brief}</Paragraph>
    {index.tasks.map(task => <Box key={task.id} layout="stack" padding={task.depth ? "start" : "small"}>
      <Button full variant="ghost" onClick={() => visit(task.id)}>{"› ".repeat(task.depth)}{task.title} · {say(task.state)}</Button>
      {task.blockers.map(({ words, target }) => <Button key={target} onClick={() => visit(target!)}>
        {say(words)} {store.read().rows.get(target!)?.text}
      </Button>)}
    </Box>)}
    <Heading level={3}>{ui("inspect.steps")}</Heading>
    {!index.steps.length && <Text tone="soft">{ui("inspect.noSteps")}</Text>}
    {index.steps.map(({ status, text }, i) => <Box key={i} layout="panel" tone={status === "inProgress" ? "accent" : undefined}>
      <Text tone="meta">{i + 1} {status && (["pending", "inProgress", "completed"].includes(status) ? title(status) : status)}</Text>
      <Paragraph lines>{text}</Paragraph>
    </Box>)}
  </>;
}

function Artifacts({ index, store }: { index: PaneIndex; store: Store }) {
  return <>
    {!index.artifacts.length && <Paragraph tone="soft">{ui("inspect.none")}</Paragraph>}
    {index.artifacts.map((item, i) => <Box key={i} layout="stack">
      {item.turn !== index.artifacts[i - 1]?.turn &&
        <Heading level={3}>{ui("views.turn", { number: String(item.turn) })}</Heading>}
      <Box layout="panel">
        <Box layout="split"><Text tone="strong">{title(item.kind)}</Text><Time iso={item.at} brief /></Box>
        {item.path ? <Button full variant="ghost" onClick={() => store.choosePane({
          tab: "file", path: item.path, line: item.line, observation: item.seq })}>
          {item.path}{item.line && "#" + item.line}
        </Button> : <>
          <Text tone="preview">{item.text}</Text>
          {item.notKept ? <Text tone="attention">{ui("inspect.notKept")} {item.notKept}</Text> :
            <Button onClick={() => store.choosePane({ tab: "artifacts", path: String(item.seq) })}>
              {item.kept ?? ui("inspect.show")}
            </Button>}
        </>}
      </Box>
    </Box>)}
  </>;
}

function Reading({ store, pane, session }: Props) {
  const { tab, path = "", line, committed } = pane;
  const diff = tab === "changes";
  const file = tab === "file" || tab === "preview";
  const mode = tab === "artifacts" && !path ? "index" :
    tab === "artifacts" ? "artifact" : diff && committed ? "committed" : tab;
  const [address, edit] = useState(path);
  const [query, change] = useState<{ trail: number[]; stamp?: string }>({ trail: [0] });
  const [result, show] = useState<{ reply: PressReply; position: number }>();
  const position = session.navigation?.position ?? session.evidence.seq;
  const offset = query.trail.at(-1)!;
  const refresh = () => { show(undefined); change({ trail: [0] }); };
  const paging = useRef<HTMLElement>(null);
  useEffect(() => {
    let active = true;
    void store.actions.query(session.id, session.version, "inspect", { mode, path, offset, stamp: query.stamp, line, observation: pane.observation?.toString() }).then(reply => {
      if (active) show({ reply, position });
    });
    return () => { active = false; };
  }, [query]);
  const { page, index, refusal, readAt, warning } = result?.reply ?? {};
  const stamp = page?.stamp ?? index?.stamp ?? query.stamp;
  const stalePlan = index?.tasks.some(task => store.read().rows.get(task.id)?.version !== task.version);
  useEffect(() => {
    if (!stamp || !result || refusal) return;
    const validate = () => change({ trail: query.trail, stamp });
    window.addEventListener("focus", validate);
    return () => window.removeEventListener("focus", validate);
  }, [stamp, query, result, refusal]);
  const next = page?.next ?? index?.next;
  const turnPage = (trail: number[]) => {
    paging.current?.focus();
    show(undefined);
    change({ trail, stamp });
  };
  const open = (path: string) => store.choosePane({ tab, path, committed });
  const send = controls(session, store.read().status?.asks).composer.includes("send") &&
    !store.actions.busy(session.id, "send") ? (lines: string) => void store.actions.sendLines(session, path, lines) : undefined;
  const text = page?.text;
  const links = [...new Set(text?.match(/https?:\/\/[^\s<>"')]+/gi))].slice(0, 10);
  return <Box layout="stack">
    {file && <Box layout="toolbar">
      <Field label={ui("inspect.path")} value={address} edit={edit} submit={() => open(address)} />
      <Button onClick={() => open(address)}>{ui("inspect.show")}</Button>
    </Box>}
    {tab === "preview" && <ApplicationLink address={address} />}
    {diff && <Box layout="toolbar">
      {[false, true].map(only => <Button key={String(only)} aria-current={!!committed === only ? "page" : undefined}
        onClick={() => store.choosePane({ tab, committed: only })}>{ui(only ? "inspect.committed" : "inspect.working")}</Button>)}
    </Box>}
    <Box layout="toolbar" reference={paging} tabIndex={-1}>
      {path && <Button onClick={() => open(file ? path.split("/").slice(0, -1).join("/") : "")}>
        ↑ {file ? ui("folder") : title(tab)}
      </Button>}
      <Button onClick={refresh}>{ui("press.refresh")}</Button>
      {query.trail.length > 1 && <Button onClick={() => turnPage(query.trail.slice(0, -1))}>{ui("map.previous")}</Button>}
      {next != null && <Button onClick={() => turnPage([...query.trail, next])}>{ui("map.next")}</Button>}
    </Box>
    {path && tab !== "artifacts" && <Text tone="strong">{path}{line && "#" + line}</Text>}
    {!result ? <Box role="status">{ui("loading")}</Box> : refusal ?
      <Box role="alert" fill="warning" padding="regular">{say(refusal.words)} {refusal.text}</Box> : <>
      {readAt && <Text tone="caption">{ui("inspect.snapshot")} · <Time iso={readAt} /></Text>}
      {(warning || result.position !== position || stalePlan) && <Box fill="warning" padding="compact" role="status">
        {stalePlan ? ui("inspect.stalePlan") : label(warning) ?? ui("inspect.activity")}
      </Box>}
      {index && (tab === "plan" ? <Plan index={index} store={store} session={session} /> : <Artifacts store={store} index={index} />)}
      {page && <>
        <Facts items={[[ui("inspect.base"), page.base], [ui("candidate"), page.candidate],
          [ui("tasks.branch"), page.destination && page.destination + " · " + page.head],
          [ui("inspect.modified"), page.modified && <Time iso={page.modified} />], [ui("inspect.bytes"), page.bytes]]} />
        {page.items?.map(item => <Button full variant="ghost" key={item.path} onClick={() => open(item.path)}>
          {item.folder ? "▸ " : ""}{item.path}{item.untracked && " · " + ui("inspect.untracked")}
        </Button>)}
        {page.items?.length === 0 && <Paragraph tone="soft">{ui(diff ? "inspect.clean" : "inspect.empty")}</Paragraph>}
        {file && !page.items && <Button onClick={() => store.choosePane({
          tab: tab === "preview" ? "file" : "preview", path, observation: pane.observation })}>
          {title(tab === "preview" ? "file" : "preview")}
        </Button>}
        {diff && text !== undefined ? <>
          <Button onClick={() => store.choosePane({ tab: "file", path })}>{ui("inspect.file")}</Button>
          <Feedback actions={store.actions} row={session.id} names={["send"]} />
          <Diff text={text} send={send} />
        </> : tab === "preview" && !page.items ?
          <DocumentPreview path={path} image={page.image} text={text} complete={!next && !offset} /> :
          text !== undefined && <Output label={path || title(tab)} text={text} />}
        {text === "" && <Text tone="soft">{ui("inspect.emptyFile")}</Text>}
        {links.map(link => <ApplicationLink key={link} address={link} />)}
      </>}
    </>}
  </Box>;
}
