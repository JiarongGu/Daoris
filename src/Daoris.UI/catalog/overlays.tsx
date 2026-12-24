/*
  每一组浮层、菜单、对话框和分段选择的共同行为，在真实浏览器里逐项走一遍。
  由 src/Daoris.Page/overlays.test.ts 打开，不进组件目录，也不进发布包。
*/
import { useRef, useState, type ReactNode } from "react";
import { createRoot } from "react-dom/client";
import "../src/foundation/tokens.css";
import "../src/foundation/index.ts";
import "../src/calendar/styles/base.css";
import "../src/conversation/base.css";
import "../src/data/styles/base.css";
import "../src/developer/styles/base.css";
import "../src/forms/styles/base.css";
import "../src/workspace/styles/base.css";
import { Dialog as ArtifactDialog, Menu as ArtifactMenu } from "../src/artifacts/core/overlay.tsx";
import { Segmented as ArtifactSegments } from "../src/artifacts/core/parts.tsx";
import { ScopeDialog } from "../src/calendar/Scheduler.tsx";
import { Popover as CalendarPopover } from "../src/calendar/parts/Popover.tsx";
import { Dialog as ContextDialog } from "../src/context/parts/dialog.tsx";
import { Segments as ContextSegments } from "../src/context/parts/fields.tsx";
import { Floating as ContextFloating } from "../src/context/parts/floating.tsx";
import { MenuButton as ContextMenu } from "../src/context/parts/menu.tsx";
import { ConversationProvider } from "../src/conversation/index.ts";
import { MoreMenu, useContextMenu } from "../src/conversation/parts/menu.tsx";
import { Segments as DataSegments } from "../src/data/core/controls.tsx";
import { Float as DataFloat, MenuFloat } from "../src/data/core/float.tsx";
import { FilterBar } from "../src/data/filter/FilterBar.tsx";
import { Segments as DeveloperSegments } from "../src/developer/parts/controls.tsx";
import { Menu as DeveloperMenu, MenuButton as DeveloperMenuButton } from "../src/developer/parts/menu.tsx";
import { Panel as DeveloperPanel } from "../src/developer/parts/panel.tsx";
import { ZoomControl } from "../src/documents/pages/zoom.tsx";
import { Popup as DocumentPopup } from "../src/documents/parts/popup.tsx";
import { Segments as DocumentSegments } from "../src/documents/parts/segments.tsx";
import { FilePicker } from "../src/files/FilePicker.tsx";
import { MenuButton as FileMenu } from "../src/files/menu.tsx";
import { Segments as FileSegments } from "../src/files/parts.tsx";
import { Dialog as FormDialog } from "../src/forms/core/dialog.tsx";
import { Popup as FormPopup } from "../src/forms/core/popup.tsx";
import { Lightbox } from "../src/media/Lightbox.tsx";
import { Menu as MediaMenu, Segments as MediaSegments } from "../src/media/controls.tsx";
import { Layer as PromptLayer } from "../src/prompt/core/layer.tsx";
import { Segments as PromptSegments } from "../src/prompt/parts/controls.tsx";
import { MenuButton as WorkspaceMenu } from "../src/workspace/internal/Menu.tsx";

const names = Array.from({ length: 40 }, (_, at) => `${String.fromCharCode(97 + at % 26)}${at} entry`);
const nothing = () => undefined;
const rows = names.map((name) => <button key={name} type="button" style={{ display: "block", height: 28 }}>{name}</button>);
const actions = names.map((label) => ({ id: label, key: label, label, onSelect: nothing }));

/** 一个按钮加它打开的面板。 */
function Opened({ children }: { children: (anchor: HTMLButtonElement, close: () => void) => ReactNode }) {
  const [anchor, setAnchor] = useState<HTMLButtonElement | null>(null);
  return <><button type="button" data-trigger="" onClick={(event) => setAnchor(anchor ? null : event.currentTarget)}>open</button>
    {anchor && children(anchor, () => setAnchor(null))}</>;
}
/** 在一块地方按右键打开的菜单。 */
function Pointed({ children }: { children: (at: { x: number; y: number }, close: () => void) => ReactNode }) {
  const [at, setAt] = useState<{ x: number; y: number } | null>(null);
  return <><div data-place="" tabIndex={0} style={{ width: 200, height: 40 }} onContextMenu={(event) => { event.preventDefault(); setAt({ x: event.clientX, y: event.clientY }); }}>here</div>
    {at && children(at, () => setAt(null))}</>;
}
function ConversationPlace() {
  const { open, menu } = useContextMenu("menu", () => actions);
  return <><div data-place="" tabIndex={0} style={{ width: 200, height: 40 }} onContextMenu={open}>here</div>{menu}</>;
}

const menus: Record<string, () => ReactNode> = {
  "context-menu": () => <ContextMenu label="menu" entries={actions} />,
  "data-menu": () => <Opened>{(anchor, close) => <MenuFloat anchor={anchor} onClose={close} label="menu" entries={actions} />}</Opened>,
  "developer-menu": () => <DeveloperMenuButton label="menu" items={actions} />,
  "conversation-menu": () => <MoreMenu label="menu" entries={actions} />,
  "workspace-menu": () => <WorkspaceMenu label="menu" icon="more" entries={actions} />,
  "artifacts-menu": () => <ArtifactMenu label="menu" trigger={<button type="button">open</button>} entries={actions} />,
  "files-menu": () => <FileMenu label="menu" items={actions} />,
  "media-menu": () => <MediaMenu label="menu" groups={[{ label: "group", value: "", options: names.map((name) => ({ value: name, label: name })), onChange: nothing }]} />,
};
/** 内容由部件自己定、只有几项的菜单。 */
const brief: Record<string, { draw: () => ReactNode; type: string; to: string }> = {
  "data-filter": { draw: () => <FilterBar fields={["alder", "birch", "cedar"].map((key) => ({ key, label: key, kind: "text" as const, value: () => key }))} rules={[]} onRulesChange={nothing} />, type: "c", to: "cedar" },
  "documents-zoom": { draw: () => <ZoomControl value={1} onChange={nothing} fits={false} />, type: "4", to: "400%" },
};
function Held({ children }: { children: (anchor: { current: HTMLElement | null }, close: () => void) => ReactNode }) {
  const held = useRef<HTMLElement | null>(null);
  return <Opened>{(anchor, close) => { held.current = anchor; return children(held, close); }}</Opened>;
}
const scroller = { overflow: "auto", minHeight: 0 };
const panels: Record<string, () => ReactNode> = {
  "context-panel": () => <Held>{(anchor, close) => <ContextFloating anchor={anchor} onClose={close} label="panel">{rows}</ContextFloating>}</Held>,
  "data-panel": () => <Opened>{(anchor, close) => <DataFloat anchor={anchor} onClose={close} label="panel">{rows}</DataFloat>}</Opened>,
  "developer-panel": () => <Opened>{(anchor, close) => <DeveloperPanel anchor={anchor} onClose={close} label="panel">{rows}</DeveloperPanel>}</Opened>,
  "documents-panel": () => <Opened>{(anchor, close) => <DocumentPopup anchor={anchor} onClose={close} takeFocus>{rows}</DocumentPopup>}</Opened>,
  "forms-panel": () => <Held>{(anchor, close) => <FormPopup open anchor={anchor} onClose={close} focus="first" maxHeight={900}><div style={scroller}>{rows}</div></FormPopup>}</Held>,
  "prompt-panel": () => <Held>{(anchor, close) => <PromptLayer open anchor={anchor} onClose={close} side="bottom" maxHeight={900}><div style={scroller}>{rows}</div></PromptLayer>}</Held>,
  "calendar-panel": () => <Held>{(anchor, close) => <CalendarPopover open anchor={anchor} onClose={close} label="panel">{rows}</CalendarPopover>}</Held>,
};
const points: Record<string, () => ReactNode> = {
  "data-point": () => <Pointed>{(at, close) => <MenuFloat anchor={at} onClose={close} label="menu" entries={actions.slice(0, 4)} />}</Pointed>,
  "developer-point": () => <Pointed>{(at, close) => <DeveloperMenu anchor={at} onClose={close} label="menu" items={actions.slice(0, 4)} />}</Pointed>,
  "conversation-point": () => <ConversationPlace />,
};

interface Shown { close: () => void; busy: boolean }
/** 里面放一格自己要用 Escape 的输入，对话框得让它先用。 */
const eater = <input data-eats="" data-autofocus="" data-first="" onKeyDown={(event) => { if (event.key === "Escape" && event.currentTarget.value) { event.preventDefault(); event.currentTarget.value = ""; } }} />;
const event = { id: "e", title: "event", start: "2026-12-24T09:00", end: "2026-12-24T10:00" } as never;
const dialogs: Record<string, (shown: Shown) => ReactNode> = {
  "context-dialog": ({ close, busy }) => <ContextDialog title="dialog" onClose={close} busy={busy}>{eater}</ContextDialog>,
  "forms-dialog": ({ close }) => <FormDialog open title="dialog" onClose={close}>{eater}</FormDialog>,
  "artifacts-dialog": ({ close, busy }) => <ArtifactDialog open title="dialog" onClose={close} busy={busy}>{eater}</ArtifactDialog>,
  "calendar-dialog": ({ close }) => <ScopeDialog change={{ kind: "remove", event, before: event } as never} onChoose={close} onCancel={close} />,
  "files-dialog": ({ close, busy }) => <FilePicker open entries={[]} path={[]} onNavigate={nothing} onConfirm={nothing} onCancel={close} busy={busy} />,
  "media-dialog": ({ close }) => <Lightbox open items={[{ id: "a", src: "data:image/gif;base64,R0lGODlhAQABAAAAACw=", alt: "picture" }] as never} onClose={close} />,
};
function Asked({ draw, busy }: { draw: (shown: Shown) => ReactNode; busy: boolean }) {
  const [open, setOpen] = useState(false);
  return <><button type="button" data-trigger="" onClick={() => setOpen(true)}>open</button>{open && draw({ close: () => setOpen(false), busy })}</>;
}

type Pick = { value: string; onChange: (value: string) => void };
const three = [{ value: "a", label: "A" }, { value: "b", label: "B" }, { value: "c", label: "C" }];
const segments: Record<string, (pick: Pick) => ReactNode> = {
  "context-segments": (pick) => <ContextSegments label="pick" options={three} {...pick} />,
  "data-segments": (pick) => <DataSegments label="pick" options={three} {...pick} />,
  "developer-segments": (pick) => <DeveloperSegments label="pick" options={three} {...pick} />,
  "documents-segments": (pick) => <DocumentSegments label="pick" options={three} {...pick} />,
  "files-segments": (pick) => <FileSegments label="pick" options={three} {...pick} />,
  "media-segments": (pick) => <MediaSegments label="pick" options={three} {...pick} />,
  "prompt-segments": (pick) => <PromptSegments label="pick" options={three.map(({ value, label }) => ({ id: value, label }))} {...pick} />,
  "artifacts-segments": (pick) => <ArtifactSegments label="pick" options={three} {...pick} />,
};
function Picking({ draw }: { draw: (pick: Pick) => ReactNode }) {
  const [value, setValue] = useState("gone");
  return <div data-value={value}>{draw({ value, onChange: setValue })}</div>;
}

/* ---------- 走一遍 ---------- */

const settled = () => new Promise<void>((done) => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(done))));
const one = <T extends HTMLElement = HTMLElement>(selector: string) => document.querySelector<T>(selector)!;
const float = () => [...document.querySelectorAll<HTMLElement>("[popover]:not([role=tooltip])")].find((node) => node.matches(":popover-open"));
const trigger = () => (document.querySelector<HTMLElement>("[data-trigger], #room [aria-haspopup]") ?? one("#room button"));
const press = async (key: string, on: Element = document.activeElement ?? document.body) => {
  const event = new KeyboardEvent("keydown", { key, bubbles: true, cancelable: true });
  on.dispatchEvent(event);
  await settled();
  return event.defaultPrevented;
};
const point = async (on: Element) => { on.dispatchEvent(new PointerEvent("pointerdown", { bubbles: true, composed: true })); await settled(); };
const show = async () => { trigger().focus(); trigger().click(); await settled(); };

/** 一项没过不停下，走完再一起说。 */
function account() {
  const wrong: string[] = [];
  return { that: (held: unknown, said: string) => { if (!held) wrong.push(said); }, close: () => { if (wrong.length) throw new Error(wrong.join("; ")); } };
}

async function follows(that: (held: unknown, said: string) => void) {
  const panel = float()!, room = one("#room");
  const inner = [panel, ...panel.querySelectorAll<HTMLElement>("*")].find((node) => node.scrollHeight > node.clientHeight + 40 && getComputedStyle(node).overflowY === "auto");
  that(inner, "a long list does not scroll inside itself");
  if (!inner) return;
  that(panel.getBoundingClientRect().bottom <= innerHeight, "it reaches out of the window");
  inner.scrollTop = 60;
  await settled();
  const before = panel.getBoundingClientRect().top, gap = before - trigger().getBoundingClientRect().bottom;
  room.scrollTop += 24;
  await settled();
  that(float(), "scrolling the page closed what stands beside a control");
  if (!float()) return;
  const now = panel.getBoundingClientRect().top;
  that(Math.abs(now - trigger().getBoundingClientRect().bottom - gap) < 2, "it did not follow its control");
  // 地方变大，能滚的距离会变短。
  that(Math.abs(inner.scrollTop - Math.min(60, inner.scrollHeight - inner.clientHeight)) < 2, `the reader's place in the list was lost: ${inner.scrollTop}`);
}

async function beside(kind: "menu" | "panel") {
  const { that, close } = account();
  const back = () => document.activeElement === trigger();
  await show();
  if (!float()) throw new Error("it did not open");
  that(float()!.contains(document.activeElement), "the focus stayed outside");
  await follows(that);
  if (!float()) await show();
  window.dispatchEvent(new Event("blur"));
  await settled();
  that(kind === "menu" ? !float() : float(), kind === "menu" ? "a menu stayed when the window lost the focus" : "a panel closed when the window lost the focus");
  if (!float()) { that(back(), "the focus did not come back after the window lost it"); await show(); }
  that(await press("Escape"), "Escape was left for others");
  that(!float() && back(), "Escape did not close it and give the focus back");
  if (!float()) await show();
  (document.activeElement as HTMLElement).blur();
  await press("Escape", document.body);
  that(!float() && back(), "Escape did nothing once the focus was on the page");
  if (!float()) await show();
  await point(one("#outside"));
  that(!float(), "a press outside left it open");
  if (kind === "menu") {
    if (!float()) await show();
    const items = [...float()!.querySelectorAll<HTMLElement>("[role^=menuitem]")], at = () => items.indexOf(document.activeElement as HTMLElement);
    that(at() === 0, "the first entry does not have the focus");
    await press("ArrowUp"); that(at() === 39, `ArrowUp from the first went to ${at()}`);
    await press("ArrowDown"); that(at() === 0, `ArrowDown from the last went to ${at()}`);
    await press("End"); that(at() === 39, "End did not reach the last");
    await press("Home"); that(at() === 0, "Home did not reach the first");
    await press("c"); that(at() === 2, `typing c went to ${at()}`);
    that(await press("Tab") && !float() && back(), "Tab did not close the menu and give the focus back");
  }
  close();
}

async function shortly(type: string, to: string) {
  const { that, close } = account(), back = () => !float() && document.activeElement === trigger();
  await show();
  if (!float()) throw new Error("it did not open");
  await press(type);
  that(document.activeElement?.textContent === to, `typing ${type} went to ${document.activeElement?.textContent}`);
  that(await press("Tab") && back(), "Tab did not close the menu and give the focus back");
  if (!float()) await show();
  window.dispatchEvent(new Event("blur"));
  await settled();
  that(back(), "it stayed when the window lost the focus");
  close();
}

async function pointed() {
  const { that, close } = account(), place = one("[data-place]");
  const open = async () => {
    place.focus();
    const box = place.getBoundingClientRect();
    place.dispatchEvent(new MouseEvent("contextmenu", { bubbles: true, cancelable: true, button: 2, clientX: box.left + 20, clientY: box.top + 10 }));
    await settled();
  };
  await open();
  if (!float()) throw new Error("it did not open");
  one("#aside").scrollTop += 24;
  await settled();
  that(float(), "scrolling something else closed it");
  if (!float()) await open();
  one("#room").scrollTop += 24;
  await settled();
  that(!float(), "it stayed on a point its row had left");
  if (!float()) await open();
  await press("Escape");
  that(!float() && document.activeElement === place, "Escape did not close it and give the focus back");
  close();
}

async function asked(busy: boolean) {
  const { that, close } = account(), open = () => !!document.querySelector("dialog[open]");
  await show();
  if (!open()) throw new Error("it did not open");
  that(one("dialog[open]").contains(document.activeElement), "the focus stayed outside");
  if (busy) {
    that(await press("Escape") && open(), "Escape was left to the browser while busy, which closes it the second time");
    (document.activeElement as HTMLElement).blur();
    that(await press("Escape", document.body) && open(), "with the focus on the page, Escape was left to the browser while busy");
    return close();
  }
  const eats = document.querySelector<HTMLInputElement>("[data-eats]");
  if (eats) {
    that(document.activeElement === eats, "the marked field did not get the focus");
    eats.value = "words";
    await press("Escape");
    that(open() && !eats.value, "Escape did not reach the field first");
  }
  if (!open()) await show();
  that(await press("Escape"), "Escape was left to the browser");
  that(!open() && document.activeElement === trigger(), "Escape did not close it and give the focus back");
  if (!open()) await show();
  (document.activeElement as HTMLElement).blur();
  await press("Escape", document.body);
  that(!open() && document.activeElement === trigger(), "Escape did nothing once the focus was on the page");
  if (!open()) await show();
  one<HTMLDialogElement & { requestClose: () => void }>("dialog[open]").requestClose();
  await settled();
  that(!document.querySelector("dialog") || !open(), "the browser's own request to close went unheard");
  close();
}

async function picking() {
  const { that, close } = account(), all = [...document.querySelectorAll<HTMLElement>("[role=radio]")], value = () => one("[data-value]").dataset.value;
  that(all.map((node) => node.tabIndex).join() === "0,-1,-1", "with no current value, Tab cannot reach the group");
  all[0]!.focus();
  await press("ArrowRight"); that(value() === "b" && document.activeElement === all[1], `ArrowRight chose ${value()}`);
  await press("ArrowDown"); that(value() === "c", `ArrowDown chose ${value()}`);
  await press("ArrowRight"); that(value() === "a", `ArrowRight from the last chose ${value()}`);
  await press("End"); that(value() === "c", `End chose ${value()}`);
  that(all.filter((node) => node.tabIndex === 0).length === 1 && all[2]!.tabIndex === 0, "Tab does not stop at the chosen one");
  close();
}

const drawn: Record<string, ReactNode> = {}, checks: Record<string, () => Promise<void>> = {};
const add = (id: string, node: ReactNode, check: () => Promise<void>) => { drawn[id] = node; checks[id] = check; };
for (const [id, Draw] of Object.entries(menus)) add(id, <Draw />, () => beside("menu"));
for (const [id, { draw: Draw, type, to }] of Object.entries(brief)) add(id, <Draw />, () => shortly(type, to));
for (const [id, Draw] of Object.entries(panels)) add(id, <Draw />, () => beside("panel"));
for (const [id, Draw] of Object.entries(points)) add(id, <Draw />, pointed);
for (const [id, draw] of Object.entries(dialogs)) add(id, <Asked draw={draw} busy={false} />, () => asked(false));
for (const id of ["context-dialog", "artifacts-dialog", "files-dialog"]) add(`${id}-busy`, <Asked draw={dialogs[id]!} busy />, () => asked(true));
for (const [id, draw] of Object.entries(segments)) add(id, <Picking draw={draw} />, picking);

const id = new URLSearchParams(location.search).get("id") ?? "", root = document.documentElement;
Object.assign(globalThis, { galleryChecks: checks });
const tall = { height: 900 }, box = { height: 640, overflow: "auto" };
createRoot(document.getElementById("root")!).render(<ConversationProvider>
  <div id="room" style={box}><div style={{ height: 40 }} />{drawn[id]}<div style={tall} /></div>
  <button id="outside" type="button">outside</button>
  <div id="aside" style={{ height: 30, overflow: "auto" }}><div style={tall} /></div>
</ConversationProvider>);
void settled().then(() => { root.dataset.fixtureState = id in drawn ? "ready" : `no such check: ${id}`; });
