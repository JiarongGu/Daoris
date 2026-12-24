import { useLayoutEffect, useRef } from "react";
import { IconButton } from "@daoris/ui/foundation";
import { TabStrip } from "@daoris/ui/navigation";
import type { Visit } from "../core/navigation.ts";
import { useOutputs } from "../core/outputs.ts";
import type { Pane, Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Loading } from "../molecules/notice.tsx";
import { Requests } from "./attention.tsx";
import { Terminal } from "../molecules/terminal.tsx";
import { Context } from "./context.tsx";
import { listOf, type Desk } from "./desk.ts";
import { Changes, Files } from "./files.tsx";
import { Outputs, TaskOutputs } from "./outputs.tsx";
import { Plan } from "./plan.tsx";
import "./inspector.css";

// What came of the work and where it was done are read all the time. How it went is a press away, on the same line.
const main = ["artifacts", "file", "changes"] as const, aside = [["plan", "checklist"], ["context", "layers"], ["terminal", "terminal"]] as const;
const title = (name: string) => say({ key: "inspect." + name });

/// The desk beside a conversation or a task: everything it was given and everything it made, to read, compare, take away and follow back. The column it
/// stands in opens it, gives it the whole window and puts it away.
export const Inspector = part(function Inspector({ store, pane, visit, overlay }: { store: Store; pane: Pane; visit: Visit; overlay: boolean }) {
  const { rows, place, status, refusal } = store.read(), subject = rows.get(place);
  const panel = useRef<HTMLElement>(null);
  useLayoutEffect(() => {
    const area = panel.current;
    if (!area) return;
    area.scrollTop = 0;
    // Opening a file can unmount its list button. Keep the keyboard with the new reading.
    if (pane.path && document.activeElement === document.body) area.focus({ preventScroll: true });
  }, [pane.tab, pane.path, pane.version, pane.against]);
  if (!subject) return null;
  const list = listOf(pane, subject), turn = (tab: Pane["tab"]) => { if (tab !== pane.tab || pane.path) store.choosePane({ tab }); };
  // A list and what is read from it scroll each for itself, so they take the whole panel.
  const split = list === "artifacts" || list === "changes";
  return <>
    {!subject.task && <Box region="desk-head" edge="bottom" padding="small">
      <TabStrip size="sm" variant="soft" label={ui("inspect.open")} value={list} onValueChange={id => turn(id as Pane["tab"])} items={main.map(id => ({ id, label: title(id) }))}
        tabId={id => "inspector-" + id} panelId={() => "inspector"} trailing={aside.map(([id, icon]) => <IconButton key={id} id={"inspector-" + id} size="xs" icon={icon} label={title(id)}
          pressed={list === id} aria-controls="inspector" onClick={() => turn(id)} />)} />
    </Box>}
    <Box id="inspector" region="inspection" role={subject.task ? "region" : "tabpanel"} label={subject.task ? ui("inspect.open") : undefined}
      aria-labelledby={subject.task ? undefined : "inspector-" + list} tabIndex={0} padding={split ? undefined : "regular"} reference={panel}>
      {overlay && <Requests store={store} />}
      {!status?.ready || refusal ? <Loading>{ui("views.replaying")}</Loading>
        : subject.task ? <TaskOutputs store={store} pane={pane} subject={subject} visit={visit} />
        : <Conversation key={status.stream} store={store} pane={pane} subject={subject} visit={visit} />}
    </Box>
  </>;
});

function Conversation({ store, pane, subject, visit }: Desk) {
  const { index, earlier } = useOutputs(store, subject);
  // The agent's own writing is what makes a file on screen old. Nothing else it does needs the folder read again.
  const wrote = (path?: string) => index?.artifacts.find(item => path === undefined ? item.kind === "output" || item.kind === "patch"
    : item.kind === "output" && item.path === path)?.seq;
  switch (listOf(pane, subject)) {
    case "artifacts": return <Outputs store={store} pane={pane} subject={subject} visit={visit} index={index} earlier={earlier} written={wrote} />;
    case "changes": return <Changes store={store} pane={pane} subject={subject} visit={visit} index={index} written={wrote} />;
    case "file": return <Files key={pane.path + "#" + pane.line} store={store} pane={pane} subject={subject} visit={visit} written={wrote(pane.path)} />;
    case "context": return <Context session={subject} store={store} open={visit} />;
    case "plan": return <Plan store={store} pane={pane} subject={subject} visit={visit} />;
    case "terminal": return <Terminal actions={store.actions} row={store.read().rows.get("terminal/" + subject.id.slice(8))} folder={subject.folder} />;
  }
}
