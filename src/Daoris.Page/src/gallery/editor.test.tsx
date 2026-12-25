// The one editor the message boxes write in, alone on a page of a real browser. `editor.test.ts` builds this file, opens each check and says what went wrong.
import { useRef, useState } from "react";
import { createRoot } from "react-dom/client";
import "@daoris/ui/style.css";
import { draftOf, draftText, PromptEditor, type DraftMeta, type PromptDraft, type PromptEditorHandle, type PromptToken } from "@daoris/ui/prompt";

type Scene = { editor: PromptEditorHandle; give: (draft: PromptDraft) => void; hold: (how: { readOnly?: boolean; disabled?: boolean }) => void };
let scene: Scene;
const told: { text: string; reason: DraftMeta["reason"] }[] = [];

function Page() {
  const editor = useRef<PromptEditorHandle>(null), [draft, give] = useState<PromptDraft>([]), [held, hold] = useState<{ readOnly?: boolean; disabled?: boolean }>({});
  return <PromptEditor readOnly={held.readOnly ?? false} disabled={held.disabled ?? false} ref={made => { editor.current = made; if (made) scene = { editor: made, give, hold }; }} value={draft} placeholder="Ask a question"
    onValueChange={(next, { reason }) => { told.push({ text: draftText(next), reason }); give(next); }} />;
}

const settled = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => setTimeout(done))));
const field = () => document.querySelector<HTMLElement>("[role=textbox]")!;
const shown = () => field().innerText.replace(/\n$/, "");
const same = (what: string, is: unknown, want: unknown) => { if (JSON.stringify(is) !== JSON.stringify(want)) throw Error(`${what}: ${JSON.stringify(is)}, not ${JSON.stringify(want)}`); };
const act = async (does: () => unknown) => { await does(); await settled(); };
/// What Edge does when a program sets the value through the system's accessibility: the words are replaced and no input event says so.
const fill = (text: string) => act(() => { field().innerText = text; });
const type = (text: string) => act(() => document.execCommand("insertText", false, text));
/// What the browser itself does, with real keys and a real composition.
const browser = (method: string, params: object) => act(() => new Promise<void>((done, fail) => {
  addEventListener("browser-did", event => { const { detail } = event as CustomEvent<string>; if (detail) fail(Error(detail)); else done(); }, { once: true });
  (globalThis as never as { askBrowser: (said: string) => void }).askBrowser(JSON.stringify([method, params]));
}));
const press = async (key: string) => { for (const type of ["keyDown", "keyUp"]) await browser("Input.dispatchKeyEvent", { type, key, ...type === "keyDown" && { text: key } }); };
const compose = (text: string) => browser("Input.imeSetComposition", { text, selectionStart: text.length, selectionEnd: text.length });
const choose = (text: string) => browser("Input.insertText", { text });
const texts = () => told.map(({ text }) => text);
const token = (label: string): PromptToken => ({ id: "map", kind: "file", label, text: "@map" });

const checks: Record<string, () => Promise<void>> = {
  async "filled-empty"() {
    await fill("Plan a spring planting day.\nBring seeds.");
    same("told", told, [{ text: "Plan a spring planting day.\nBring seeds.", reason: "type" }]);
    same("the hint over the words", field().dataset.placeholder, undefined);
    same("the focus was taken", document.activeElement === field(), false);
    await act(() => scene.editor.undo());
    same("after undo", [shown(), field().dataset.placeholder], ["", "Ask a question"]);
    await act(() => scene.editor.redo());
    same("after redo", texts().at(-1), "Plan a spring planting day.\nBring seeds.");
    await fill("");
    same("emptied", [texts().at(-1), field().dataset.placeholder], ["", "Ask a question"]);
  },
  async "filled-between-typing"() {
    await act(() => scene.editor.focus("end"));
    await type("Plan");
    await fill("Plan a day");
    await type("!");
    same("told", texts(), ["Plan", "Plan a day", "Plan a day!"]);
    for (const want of ["Plan a day", "Plan", ""]) { await act(() => scene.editor.undo()); same("one step back", [shown(), texts().at(-1)], [want, want]); }
  },
  async "filled-over-a-reference"() {
    await act(() => scene.give(["See ", token("map.png"), " first"]));
    await fill("See the map");
    same("told", texts(), ["See the map"]);
    same("the reference stayed", field().querySelector("[data-token]"), null);
    await act(() => scene.editor.undo());
    same("the reference after undo", field().querySelector("[data-token]")?.textContent, "map.png");
  },
  async "drawn-by-itself"() {
    await act(() => scene.give(["See ", token("map.png")]));
    await act(() => scene.give(["See ", token("garden.png")]));
    same("the reference", field().querySelector("[data-token]")?.textContent, "garden.png");
    await act(() => scene.give(draftOf("Put back\nfrom before")));
    same("shown", shown(), "Put back\nfrom before");
    await act(() => scene.give([]));
    same("told", told, []);
  },
  async "typed"() {
    const long = "A bed of beans. ".repeat(20_000), data = Object.getOwnPropertyDescriptor(CharacterData.prototype, "data")!;
    let reads = 0;
    Object.assign(Date, { now: () => 1 });   // the editor's clock stands still: keys join into one step while little time passes, however slow the machine
    await act(() => scene.give([long]));
    await act(() => scene.editor.focus("end"));
    Object.defineProperty(CharacterData.prototype, "data", { ...data, get() { const text = data.get!.call(this) as string; if (text.length >= long.length) reads += 1; return text; } });
    for (const key of "abc") {
      reads = 0;
      await press(key);
      if (reads > 2) throw Error(`${key} went over the words ${reads} times: once for their form and once for themselves is enough`);
    }
    same("told", told.map(({ text, reason }) => [text.slice(long.length), reason]), [["a", "type"], ["ab", "type"], ["abc", "type"]]);
    await act(() => scene.editor.undo());
    same("one step back", texts().at(-1)!.length, long.length);
  },
  async "composed"() {
    await act(() => scene.editor.focus("end"));
    for (const text of ["z", "zh", "zhong"]) await compose(text);
    same("told while composing", [told, shown(), field().dataset.placeholder], [[], "zhong", undefined]);
    await choose("种");
    same("told", told, [{ text: "种", reason: "type" }]);
    await press("!");
    same("typed after it", texts(), ["种", "种!"]);
    await act(() => scene.editor.undo());
    await act(() => scene.editor.undo());
    same("two steps back", [shown(), texts().at(-1)], ["", ""]);
  },
  async "filled-while-composing"() {
    await act(() => scene.editor.focus("end"));
    await compose("zhong");
    await fill("Plan a day ");
    same("told", texts(), ["Plan a day "]);
    await compose("zhong");
    await choose("种");
    same("told of the next words", texts(), ["Plan a day ", "Plan a day 种"]);
  },
  async "not-to-be-changed"() {
    await act(() => scene.give(["See ", token("map.png")]));
    for (const how of [{ readOnly: true }, { disabled: true }]) {
      await act(() => scene.hold(how));
      await fill("Something else");
      same(`${Object.keys(how)[0]} words`, [field().textContent, field().querySelector("[data-token]")?.textContent, told], ["See map.png", "map.png", []]);
      same("the focus was taken", document.activeElement === field(), false);
    }
  },
};

const id = new URLSearchParams(location.search).get("id")!;
Object.assign(globalThis, { galleryChecks: checks });
createRoot(document.getElementById("root")!).render(<Page />);
void settled().then(() => { document.documentElement.dataset.fixtureState = id in checks ? "ready" : `no such check: ${id}`; });
