import "../tokens.css";
import "../atoms/base.css";
import "./main.css";
import { Box } from "../atoms/box.tsx";
import { configureBridge } from "@shenora/react";
import { createRoot } from "react-dom/client";
import { holdClock } from "../core/clock.ts";
import { setLanguage } from "../core/translate.ts";
import { Window } from "../places/window.tsx";
import { states, homes, frameAddress, frames, height } from "./frames.ts";
import { frame, openAccountMenu } from "./interactions.ts";
import { held, fixture } from "./rows.ts";
import type { Pane } from "../core/store.ts";

const query = new URLSearchParams(location.search);
const id = query.get("id");
const root = createRoot(document.getElementById("root")!);

/// Every fixture, each opening its frames.
function Index() {
  return (
    <Box as="main" region="gallery" padding="wide">
      <h1>Gallery</h1>
      <ul>{states.map((id) => <li key={id}><Box padding="small"><a href={`?id=${id}`}>{id}</a></Box></li>)}</ul>
    </Box>
  );
}

/// One fixture in each frame: light and dark, English and Chinese, and narrow.
function Frames({ id }: { id: string }) {
  return (
    <Box as="main" region="gallery" padding="wide">
      <h1><a href="?">Gallery</a> / {id}</h1>
      {frames.map((frame) => <iframe key={frame.name} title={frame.name} src={frameAddress(id, frame)} width={frame.width} height={height} />)}
    </Box>
  );
}

async function draw(id: string, theme: string, lang: string) {
  if (!states.includes(id)) throw new Error(`No fixture is called ${id}.`);
  document.documentElement.dataset.theme = theme;
  setLanguage(lang);
  holdClock(held);
  configureBridge({ fallback: () => ({}) });
  const store = fixture(id);
  await store.open({ place: id.startsWith("settings") ? "settings" : homes.includes(id) ? "home" : "session/7" });
  if (id === "machine" || id === "usage") store.actions.edit("monitor", { kind: id });
  if (id.startsWith("inspect-")) {
    const tab = id === "inspect-changed" ? "file" : id.slice(8) as Pane["tab"];
    store.choosePane({ tab, path: ["changes", "preview", "file"].includes(tab) ? "calendar.md" : undefined });
    store.actions.edit("session/7", { text: "Keep the greenhouse dates." });
  }
  if (id.startsWith("settings")) {
    const panel = id.slice("settings-".length);
    if (["roles", "accounts"].includes(panel)) store.actions.edit("settingsSearch", { kind: panel });
    if (["permissions", "grants", "history"].includes(panel)) {
      store.actions.edit("settingsSearch", { kind: "permissions", key: panel === "history" ? "history" : "" });
      await store.editor.inspect(panel === "grants" ? "machine.grants" : "machine", undefined,
        { permissionRole: "builder", requestKind: panel === "permissions" ? "act.publish@1" : undefined });
    } else await store.editor.inspect(["settings-conflict", "settings-rejected"].includes(id) ? "workspaces/garden" : "machine");
    if (id === "settings-conflict") store.editor.edit({
      scope: "workspaces/garden", replaces: "earlier", text: '{"version":1,"defaults":{"instructions":"夏天"}}',
    });
  }
  if (id === "preview" || id === "missing" || id.startsWith("codex-")) {
    store.actions.edit("home", id.startsWith("codex-")
      ? { role: "builder", folder: "/garden", text: "Remember the word violet. Call hand_back once with the result violet." }
      : { role: "reviewer", folder: "/garden", text: "Check the planting calendar" });
    await store.actions.run("home", 1, "preview");
  }
  if (["queued", "ask", "refused", "retry", "receipt"].includes(id))
    store.actions.edit("session/7", { text: "Also check the dates in the greenhouse log." });
  if (id === "refused" || id === "retry") await store.actions.run("session/7", 1, "send");
  if (id === "task-open") {
    const destination = { repository: "garden", folder: "/work/garden", branch: "main" };
    store.actions.edit("home", { ...destination, task: true, role: "writer", title: "Repair the calendar", text: "Keep last year's dates." });
    await store.tasks.requirements("home", destination).preview();
  }
  if (id === "task-steer") store.actions.edit("task/2", { kind: "redirect", subtree: true, tree: 18, text: "Use the dates in the log." });
  if (id === "task-split") store.actions.edit("task/2", { kind: "split", ordered: true, parts: [
    { title: "Frost", role: "writer", brief: "Add the first frost." },
    { title: "Update", role: "reviewer", brief: "Check the changes.", tasks: ["4"] },
  ] });
  if (store.read().status?.ready && store.read().refusal) throw new Error("Could not open the fixture.");
  root.render(<Window store={store} />);
  await document.fonts.ready;
  await frame();
  if (id.startsWith("inspect-")) await frame();
  if (id === "machine" || id === "usage") {
    await frame();
    document.querySelector("[data-region=monitor]")!.scrollIntoView();
  }
  if (id === "board" || id === "task-steer" || id === "task-split") {
    document.querySelector<HTMLElement>("[data-region=board]")!.scrollIntoView();
  }
  if (["task-output", "task-timeline", "task-landing", "task-proposal"].includes(id)) {
    const key = id === "task-output" ? "4" : id === "task-proposal" ? "1" : "1.proposal";
    const task = document.querySelector<HTMLElement>(`[data-row="task/${key}"]`)!;
    task.querySelector("details")!.open = true;
    const detail = id === "task-output" ? task.querySelector("pre")?.closest("details")
      : id === "task-timeline" ? task.querySelector("[data-region=timeline]")?.closest("details")
      : id === "task-landing" ? [...task.querySelectorAll("details")].find(d => d.textContent.includes("f367b275") && d !== task.querySelector("details"))
      : undefined;
    if (detail) detail.open = true;
    await frame();
    (id === "task-timeline" ? detail! : task).scrollIntoView();
  }
  if (id === "settings-history") {
    const details = document.querySelector<HTMLDetailsElement>("main details")!;
    details.open = true;
    details.scrollIntoView();
  }
  if (id === "settings-grants") document.querySelector("main [data-row=rule]")!.scrollIntoView();
  if (id === "account-menu") await openAccountMenu();
  if (id === "dependencies") {
    const section = document.querySelector<HTMLElement>("[data-region=dependencies]")!;
    for (const fold of [...section.querySelectorAll("details")].slice(0, 2)) fold.open = true;
    section.scrollIntoView();
  }
  if (id === "hand-back-allowed") {
    // Show the earlier refusal under Session evidence beside the latest receipt in the dock.
    document.querySelector<HTMLDetailsElement>("[data-region=session-head] details")!.open = true;
  }
  if (id === "evidence") {
    for (const details of document.querySelectorAll<HTMLDetailsElement>("[data-region=session-head] details, [data-row=act] details"))
      details.open = true;
    await new Promise(done => requestAnimationFrame(done));
  }
}

const theme = query.get("theme"), lang = query.get("lang");
const said = (state: "ready" | "error") => { document.documentElement.dataset.fixtureState ??= state; };
if (!id) root.render(<Index />);
else if (!theme || !lang) root.render(<Frames id={id} />);
else {
  window.addEventListener("error", () => said("error"));
  draw(id, theme, lang).then(() => said("ready"), (fault: Error) => { root.render(<p>{fault.message}</p>); said("error"); });
}
