import "../tokens.css";
import "../atoms/base.css";
import "./main.css";
import { Box } from "../atoms/box.tsx";
import { configureBridge } from "@shenora/react";
import { createRoot } from "react-dom/client";
import { holdClock } from "../core/clock.ts";
import { setLanguage } from "../core/translate.ts";
import { Window } from "../places/window.tsx";
import { states, frameAddress, frames, height } from "./frames.ts";
import { frame, openAccountMenu } from "./interactions.ts";
import { held, openFixture } from "./rows.ts";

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
  const store = await openFixture(id);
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
