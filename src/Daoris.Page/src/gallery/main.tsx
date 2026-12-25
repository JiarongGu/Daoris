import "@daoris/ui/style.css";
import "../tokens.css";
import "../atoms/ground.css";
import "../atoms/base.css";
import "./main.css";
import { Fragment, type ReactNode } from "react";
import { Box } from "../atoms/box.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { configureBridge } from "@shenora/react";
import { createRoot } from "react-dom/client";
import { holdClock } from "../core/clock.ts";
import type { Store } from "../core/store.ts";
import { setLanguage, ui } from "../core/translate.ts";
import { Window } from "../places/window.tsx";
import { chapters, frameAddress, frames, height, kits, starts, states, returning, switches, welcoming } from "./frames.ts";
import { find, type Said } from "./guide.ts";
import { openCircle } from "./circle.ts";
import { openParlour } from "./parlour.ts";
import { adjust, frame, look as search, openAccountMenu, openSearch } from "./interactions.ts";
import { Kit } from "./kit.tsx";
import { galleryOrigin, type Answer, type Ask } from "./link.ts";
import { openMarket } from "./market.ts";
import { held } from "./row.ts";
import { openReturning } from "./returning.ts";
import { openFixture } from "./rows.ts";
import { openSwitch } from "./switching.ts";
import { Scaled, Studio } from "./studio.tsx";
import { asked, openCompany } from "./company.ts";
import { openWeekend } from "./weekend.ts";
import { openWelcoming } from "./welcoming.ts";

/// Whole pages beside the window's own preview, each opened as `?page=<name>` and linked from its bar.
const pages: Record<string, { title: Said; draw: () => ReactNode }> = {};
/// The same window over a host that goes on working. It is a document of its own, because that host answers through the page's one bridge.
const going = { href: "assistant.html", title: { zh: "现场：模拟宿主", en: "Live, over a simulated host" } };

const query = new URLSearchParams(location.search);
const id = query.get("id");
const element = document.getElementById("root")!;
const root = createRoot(element);

/// One state in each frame a capture takes, all in sight at half their size: light and dark, English and Chinese, and narrow.
function Frames({ id }: { id: string }) {
  const title = find(id)?.state.title;
  return (
    <Box as="main" region="gallery" padding="wide">
      <Heading level={1}>{title ? title.zh + " · " + title.en : id}</Heading>
      <a href={"?view=" + encodeURIComponent(id)}>回到预览 · Back to the preview</a>
      <Box region="gallery-frames">{frames.map(frame => <Box key={frame.name} layout="stack">
        <Text tone="caption">{frame.name} · {frame.width}</Text>
        <Scaled width={frame.width + 2} height={height + 2} scale={0.5}>
          <iframe title={frame.name} src={frameAddress(id, frame)} width={frame.width + 2} height={height + 2} loading="lazy" />
        </Scaled>
      </Box>)}</Box>
    </Box>
  );
}

/// The part of the page, or of the column beside it, under one of its headings.
const section = (key: Parameters<typeof ui>[0]) => [...document.querySelectorAll(":is(main, aside) h2")].find(heading => heading.textContent.startsWith(ui(key)))?.closest("section");

function look(theme: string, lang: string) {
  document.documentElement.dataset.theme = theme;
  setLanguage(lang);
}

/// A component sheet stands by itself, without a store.
type Shown = { store?: Store; next?: () => void };

/// The sample behind one state. A story also says each step it takes.
async function open(id: string, moved?: (id: string) => void): Promise<Shown> {
  if (!states.includes(id)) throw new Error(`No fixture is called ${id}.`);
  holdClock(held);
  if (kits.includes(id)) return {};
  return chapters.includes(id) ? openMarket(id, moved) : switches.includes(id) ? openSwitch(id) : returning.includes(id) ? openReturning(id) : welcoming.includes(id) ? openWelcoming(id) : id === "handed-out" ? openWeekend() : id === "asked" || id === "asked-there" ? openCompany(id === "asked" ? undefined : asked) : starts.includes(id) || ["companion", "along", "keep", "relay", "relay-waiting"].includes(id) ? openParlour(id) : id === "circle" || id === "circle-absent" || id === "learned" || id === "regulars" ? openCircle(undefined, id) : { store: await openFixture(id) };
}

const drawn = (id: string, { store }: Shown) => store ? <Window store={store} /> : <Kit id={id} />;

const laidOut = async () => {
  await document.fonts.ready;
  await frame();
};

// Bring the part a state is about into sight, unfolding what it waits behind.
async function reveal(id: string, store?: Store) {
  if (id.startsWith("inspect-")) await frame();
  if (id === "search") await openSearch("calendar");
  if (id === "machine" || id === "usage") {
    await frame();
    document.querySelector("[data-region=monitor]")!.scrollIntoView();
  }
  // A task's acts, checks and record stand in the column beside it. A small frame shows the column alone.
  if (["task-checks", "task-split", "task-steer", "task-timeline", "task-landing"].includes(id)) {
    store?.choosePane({ tab: "work" });
    await frame();
  }
  if (id === "start-list" || id === "start-roles" || id === "start-options") {
    const opener = document.querySelector<HTMLElement>(id === "start-list" ? ".du-prompt-to-one" : id === "start-roles" ? ".du-prompt-to-part" : "main [data-command=opening]")!;
    opener.focus();
    opener.click();
    await frame();
  }
  if (id === "kit-models" || id === "settings-models" || id.startsWith("direction")) {
    const opener = [...document.querySelectorAll<HTMLElement>(id === "settings-models" ? "[data-row=draft] .du-forms-select [aria-haspopup=dialog]" : "main .du-prompt-chip[aria-haspopup=dialog]")].at(id.startsWith("direction") ? -1 : 0)!;
    opener.focus();
    opener.click();
    await frame();
    if (id.startsWith("direction-")) {
      await search(id === "direction-accounts" ? "meadow autumn 5.1" : "brook river 5.1");
      if (adjust().getClientRects().length) adjust().click();
      await frame();
    }
  }
  // The list an effort is picked from opens over the line it belongs to. Its accounts are read once it is.
  if (id === "switch" || id === "switch-unread") {
    const chip = document.querySelector<HTMLElement>(".du-prompt-run-switch [data-part=effort]")!;
    chip.focus();
    chip.click();
    await frame();
  }
  if (id === "welcome-ways") {
    document.querySelector<HTMLElement>("[data-rail-section='rail/unfinished'] li [aria-haspopup=menu]")!.click();
    await frame();
  }
  if (id === "along" || id === "keep") {
    document.querySelector<HTMLElement>("main header [aria-haspopup=menu][aria-expanded=false]:last-of-type")!.click();
    await frame();
    if (id === "keep") [...document.querySelectorAll<HTMLElement>("[role=menuitem]")].find(({ textContent }) => textContent?.includes(ui("along.keep")))!.click();
    await frame();
  }
  if (id === "learned") {
    store?.choosePane({ tab: "context" });
    await frame();
    await frame();
  }
  // What these show lies below the first screenful of its place, or behind a fold.
  const deeper: Record<string, () => Element | null | undefined> = {
    "results": () => section("active"), "task-checks": () => section("request.checks"), "task-open": () => document.querySelector("main details"),
    "learned": () => document.querySelector("[data-row='lesson/84'] details > *"), "settings-role": () => document.querySelector("[data-row=draft] [role=group]"), "settings-posts": () => document.querySelector("[data-command=posts]"),
    "task-split": () => document.querySelector("[data-row='act/task/10']"), "task-timeline": () => document.querySelector("[data-region=timeline]"),
  };
  const part = deeper[id]?.();
  if (part) {
    const fold = part.closest("details") ?? part.querySelector("pre")?.closest("details");
    if (fold) fold.open = true;
    await frame();
    part.scrollIntoView();
  }
  if (id === "settings-history") {
    const details = document.querySelector<HTMLDetailsElement>("main details")!;
    details.open = true;
    details.scrollIntoView();
  }
  if (id === "account-menu") await openAccountMenu();
  if (id === "find") {
    document.querySelector<HTMLElement>("[data-command=find]")!.click();
    await frame();
  }
  if (id === "dependencies") {
    const section = document.querySelector<HTMLElement>("[data-region=dependencies]")!;
    for (const fold of [...section.querySelectorAll("details")].slice(0, 2)) fold.open = true;
    section.scrollIntoView();
  }
  if (id === "evidence" || id === "hand-back-allowed") {
    // The session's whole record closes the Context pane. What was asked and answered stands in the conversation.
    store?.choosePane({ tab: "context" });
    await frame();
    for (const details of document.querySelectorAll<HTMLDetailsElement>("#inspector [data-edge=section] > details"))
      details.open = true;
    await frame();
  }
}

async function draw(id: string, theme: string, lang: string) {
  look(theme, lang);
  const shown = await open(id);
  root.render(drawn(id, shown));
  await laidOut();
  await reveal(id, shown.store);
}

/// The window inside the preview. It draws each state it is asked for in place, keeps what was typed when only its language or theme changes, and tells the
/// page around it what became of every request.
function live() {
  const tell = (answer: Answer) => window.parent.postMessage(answer, galleryOrigin());
  let turn = 0, shown: Shown | undefined;
  const failed = (fault: unknown) => tell({ gallery: "failed", turn, why: fault instanceof Error ? fault.message : String(fault) });
  async function show({ turn: mine, id, theme, lang }: Extract<Ask, { gallery: "draw" }>) {
    turn = mine;
    look(theme, lang);
    const opened = await open(id, step => tell({ gallery: "moved", turn: mine, id: step }));
    if (turn !== mine) return;
    shown = opened;
    root.render(<Fragment key={mine}>{drawn(id, opened)}</Fragment>);
    await laidOut();
    if (turn !== mine || !element.childElementCount) return;
    // The window is up whether or not the part this state is about is still on its page.
    const missed = await reveal(id, opened.store).then(() => undefined, (fault: Error) => fault.message);
    if (turn === mine) tell({ gallery: "drawn", turn, missed });
  }
  window.addEventListener("message", ({ source, data }: MessageEvent<Ask>) => {
    if (source !== window.parent) return;
    if (data.gallery === "draw") show(data).catch(fault => { if (turn === data.turn) failed(fault); });
    if (data.gallery === "next") shown?.next?.();
    if (data.gallery === "look") {
      look(data.theme, data.lang);
      shown?.store?.actions.paint();
    }
  });
  // React takes the whole page down when one of its parts throws, and reports what it threw here.
  window.addEventListener("error", event => { if (!element.childElementCount) failed(event.error ?? event.message); });
  document.documentElement.dataset.gallery = "live";
  tell({ gallery: "here" });
}

const theme = query.get("theme"), lang = query.get("lang"), page = pages[query.get("page") ?? ""];
const said = (state: "ready" | "error") => { document.documentElement.dataset.fixtureState ??= state; };
configureBridge({ fallback: () => ({}) });
if (query.has("live")) live();
else if (page) root.render(page.draw());
else if (!id) root.render(<Studio doors={[...Object.entries(pages).map(([name, { title }]) => ({ href: "?page=" + name, title })), going]} />);
else if (!theme || !lang) root.render(<Frames id={id} />);
else {
  window.addEventListener("error", () => said("error"));
  draw(id, theme, lang).then(() => said("ready"), (fault: Error) => { root.render(<p>{fault.message}</p>); said("error"); });
}
