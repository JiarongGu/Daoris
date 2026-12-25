import { IpcErrorCodes, ShenoraError } from "@shenora/react";
import { actionName } from "../core/settings.ts";
import { lang, pressLabel, setLanguage, ui } from "../core/translate.ts";
import { impact, watch } from "./rows.ts";
import { line, sample as morning } from "./returning.ts";
import { sample } from "./switching.ts";
import { given as handed } from "./welcoming.ts";

// Allow React to commit a scheduled change and the browser to lay it out.
export const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));

// Run in the browser after saving the still. Capture and its test share this list.
export const checks = {
  "kit-controls": busy, "kit-floating": floats,
  "inspect-changes": inspect,
  "inspect-terminal": terminal, machine, usage, session: edges, "task-result": edges, "handed-out": given, asked, learned, context: kept,
  start: whom, "start-roles": comesAs, "start-options": options, empty: begin, "sign-in": signIn, home, task: parts, "task-split": split, "task-steer": steer, "task-open": openTask,
  "task-timeline": timeline, "task-landing": landing, "task-checks": output,
  stream, navigation, settings, "settings-back": wayHome, "settings-empty": firstUse, "settings-accounts": accounts, "settings-companion": portrait, "settings-posts": posted, "settings-roles": roles, "settings-role": cast, "settings-handing": assigned, "settings-models": castAnew, "kit-models": catalogue, direction, "direction-accounts": apart, "direction-unreported": untold,
  "settings-permissions": permissions, "settings-extensions": extensions, "settings-grants": grants, "settings-conflict": conflict, "settings-rejected": rejected, "account-menu": menu,
  switch: change, "switch-tuned": retuned, "switch-tuning": queued, circle: each, "circle-absent": asksAgain, "switch-waiting": awaited, "switch-refused": stays, "switch-program": unnamed, "switch-unread": unread,
  refused: () => draft(false), ask: () => draft(true),
  history: () => history(false), restart: () => history(true), "return-line": resumed, "return-taken": wentOn, "return-unsent": unsent, welcome: welcomed, "welcome-give": relieved, "welcome-card": placed,
};

type Fiber = { type: unknown; flags: number; stateNode: unknown; child?: Fiber; sibling?: Fiber; alternate?: Fiber };

// Nothing inside the parts that did not change is drawn again while an action runs. The dev server's refresh hook sees each commit.
async function still(parts: string, act: () => unknown) {
  const kept = [...document.querySelectorAll(parts)], drawn: string[] = [];
  const hook = (window as never as { __REACT_DEVTOOLS_GLOBAL_HOOK__: { onCommitFiberRoot: (...commit: unknown[]) => void } }).__REACT_DEVTOOLS_GLOBAL_HOOK__;
  const seen = hook.onCommitFiberRoot;
  const element = (fiber?: Fiber): Element | undefined => fiber &&
    (typeof fiber.type === "string" ? fiber.stateNode as Element : element(fiber.child) ?? element(fiber.sibling));
  function visit(fiber: Fiber) {
    // React marks what it called again, and leaves the children of the rest as they were.
    if (typeof fiber.type === "function" && fiber.flags & 1) {
      const own = element(fiber.child);
      if (own && kept.some(part => part !== own && part.contains(own))) drawn.push(fiber.type.name);
    }
    if (fiber.child !== fiber.alternate?.child) for (let child = fiber.child; child; child = child.sibling) visit(child);
  }
  hook.onCommitFiberRoot = (...commit) => {
    visit((commit[1] as { current: Fiber }).current);
    seen.apply(hook, commit);
  };
  try { await act(); await frame(); } finally { hook.onCommitFiberRoot = seen; }
  if (!kept.length) throw Error("Nothing on the page matches " + parts);
  if (drawn.length) throw Error(`${drawn.length} components drew again inside ${parts}: ${[...new Set(drawn)].slice(0, 8).join(", ")}`);
}

// The conversation is drawn by the independent components, so it is found by what they mark: an entry by its line, the list by its rows, and the box as the
// last field for words on the page. What stands above that one is for words that are being changed.
const entry = (id: string) => document.querySelector<HTMLElement>(`[data-entry="${CSS.escape(id)}"]`);
const listed = (id: string) => document.querySelector<HTMLElement>(`[data-pane=start] [data-row="${CSS.escape(id)}"]`);
const box = () => [...document.querySelectorAll<HTMLElement>("main [role=textbox][contenteditable]")].at(-1)!;
const words = () => box()?.textContent.trim() ?? "";
const dock = () => document.querySelector<HTMLElement>(".du-conversation-dock")!;
const card = () => dock().querySelector<HTMLElement>("[data-request]");
const heading = () => document.querySelector("main .du-conversation-header h2")?.textContent;
const column = () => document.querySelector<HTMLElement>("[data-pane=end]")!;
async function write(text: string, field = box()) {
  field.textContent = text;
  field.dispatchEvent(new InputEvent("input", { bubbles: true }));
  await frame();
  return field;
}
// Everything that can be done with a task stands beside its page. A narrow window puts it away when the page changes.
async function desk() {
  if (!document.querySelector("[data-region=task-desk]")) await click(document.querySelector<HTMLElement>("main [data-command=inspect]")!);
  await until("The task did not open beside its page", () => document.querySelector("[data-region=task-desk]"));
  return column();
}

async function stream() {
  const issues: string[] = [];
  const check = (work: Promise<unknown>) => work.catch((fault: Error) => { issues.push(fault.message); });
  const side = document.querySelector("nav") ? ", nav li" : "";
  await check(still("[data-entry]" + side, () => write("Check April")));
  await check(still("[data-entry]:not([data-entry=stream])" + side, async () => {
    watch.change("stream", { text: "The first frost date is in March." });
    await until("Lost the fragment", () => entry("stream")?.textContent.includes("in March"));
  }));
  if (side) await check(still("[data-entry]", async () => {
    watch.change("session/4", { text: "The greenhouse is in." });
    await until("Lost another session's name", () => listed("session/4")?.textContent.includes("The greenhouse is in."));
  }));
  const field = box();
  field.focus();
  watch.ask();
  await frame();
  if (!field.isConnected || document.activeElement !== field) issues.push("A new ask took away the field being typed in.");
  else {
    await write("Check April and May");
    field.blur();
    await frame();
    if (!card() || field.offsetParent) issues.push("The ask did not take the composer's place once nobody typed in it.");
    else {
      await click(card()!.querySelector<HTMLElement>("[data-choice]")!);
      await until("The answered ask stayed", () => !card());
    }
    if (words() !== "Check April and May") issues.push("The ask lost the draft.");
  }
  if (issues.length) throw Error(issues.join(" "));
}

// A press on its way takes no second one, and the keyboard stays where it was.
async function busy() {
  const send = document.querySelector<HTMLButtonElement>("[data-command=busy]")!, taken = () => send.closest("[data-kit]")!.textContent;
  send.focus();
  await click(send);
  if (!taken().includes("· 1") || send.ariaBusy !== "true") throw Error("The press did not show it was on its way");
  await click(send);
  if (!taken().includes("· 1") || document.activeElement !== send) throw Error("A press on its way was taken twice or lost the focus");
}

// One way in and out for whatever floats: it stays in the window, the arrows go round it, and the focus comes back to its control.
async function floats() {
  const opener = (name: string) => document.querySelector<HTMLButtonElement>(`[data-command=${name}]`)!;
  const panel = () => document.querySelector<HTMLElement>("[data-du-nav-layer][data-state=open]");
  await click(opener("kit-menu"));
  const items = [...panel()!.querySelectorAll<HTMLButtonElement>("[role^=menuitem]:not([aria-disabled=true])")];
  if (document.activeElement !== items[0]) throw Error("The menu did not open on its first act");
  await key("ArrowUp");
  if (document.activeElement !== items.at(-1)) throw Error("The arrows do not go round the menu");
  if (!await key("Escape", true) || !panel()) throw Error("Composition closed the menu");
  await key("m");
  if (document.activeElement?.textContent?.startsWith("meadow") !== true) throw Error("A letter did not find its act");
  await key("Escape");
  if (panel() || document.activeElement !== opener("kit-menu")) throw Error("Escape did not lead back to the control");
  await click(opener("kit-end"));
  const { left, right, bottom } = panel()!.getBoundingClientRect();
  if (left < 0 || right > innerWidth || bottom > innerHeight) throw Error("The menu left the window");
  document.body.dispatchEvent(new PointerEvent("pointerdown", { bubbles: true }));
  await frame();
  if (panel()) throw Error("A press outside left the menu open");
  await click(opener("kit-dialog"));
  if (!document.activeElement?.matches("[role=dialog] input")) throw Error("The fields did not take the focus");
}

async function terminal() {
  const pane = () => document.querySelector<HTMLElement>("[data-region=terminal]")!;
  const output = pane().querySelector("pre")!;
  if (output.tabIndex !== 0) throw Error("Cannot focus program output");
  if (!output.textContent.includes("100%24 entries.") || output.textContent.includes("52%"))
    throw Error("The output kept what the program wrote over");
  const input = pane().querySelector("textarea")!;
  inputText(input, "April");
  input.focus();
  await key("Enter", true);
  await click(button(ui("inspect.plan")));
  await click(button(ui("inspect.terminal")));
  if (pane().querySelector("textarea")?.value !== "April") throw Error("Terminal lost input across tabs");
  await click(button(ui("press.stop"), pane()));
  const command = pane().querySelector("textarea")!;
  inputText(command, "node");
  await frame();
  command.focus();
  await key("Enter");
  await frame();
  if (pane().querySelector("pre")?.textContent !== "ready" || pane().querySelector("textarea")?.value !== "")
    throw Error("New command inherited earlier output or pending input");
}

const monitor = () => document.querySelector<HTMLElement>("[data-region=monitor]")!;
async function machine() {
  await click(button(ui("press.refresh"), monitor()));
  if (!monitor().textContent.includes("1248") || !monitor().textContent.includes("/work/saved"))
    throw Error("Machine lost programs or saved work");
  // A narrow window keeps the foot of the list in its drawer.
  if (!document.querySelector("[data-command=show-usage]")) await click(button(ui("sidebar")));
  await click(document.querySelector<HTMLElement>("[data-command=show-usage]")!);
  if (document.activeElement !== button(ui("usage.title"), monitor()) || !monitor().querySelector("[role=meter]"))
    throw Error("Status bar did not focus costs and limits");
}

async function usage() {
  const cards = [...monitor().querySelectorAll<HTMLElement>("[data-region=monitor-accounts] > article")];
  if (!cards.length || cards.some(card => Math.abs(card.offsetWidth - cards[0]!.offsetWidth) > 1 || card.offsetHeight !== cards[0]!.offsetHeight))
    throw Error("Quota cards changed size with the number of readings");
  const resets = [...monitor().querySelectorAll(".du-data-upcoming li")].filter(item => item.textContent.includes(ui("usage.shared")));
  if (resets.length !== 1 || !monitor().querySelector("[role=meter]")) throw Error("Missing usage or repeated shared reset");
  const shared = resets[0]!.textContent;
  if (!shared.includes(lang === "en" ? "5 hours" : "5 小时") || !shared.includes(lang === "en" ? "7 days" : "7 天") || !monitor().querySelector("[data-row=turn-limit]"))
    throw Error("Missing reset windows or separate turn limit");
  const chart = monitor().querySelector<HTMLElement>(".du-data-plot")!, said = () => chart.closest("figure")!.querySelector(".du-foundation-hidden[role=status]")?.textContent ?? "";
  chart.focus();
  await key("End");
  // Today has no work yet. The last day somebody worked stands before it.
  for (let back = 0; back < 14 && !said().includes("213"); back++) await key("ArrowLeft");
  if (!said().includes("213") || !said().includes(ui("usage.atLeast", { count: "1" }))) throw Error("The day's reading hid its missing turn");
  const turns = monitor().querySelector<HTMLElement>("[data-row=turns]")!;
  await click(turns.querySelector("summary")!);
  await frame();
  const text = turns.querySelector("details")!.innerText;
  if (!text.includes("0.0081") || !text.includes(ui("views.unreported"))) throw Error("Lost reported or missing cost");
}

async function inspect() {
  const split = document.querySelector<HTMLElement>('[role="separator"]');
  if (split) {
    split.focus();
    const width = split.ariaValueNow;
    await key("ArrowRight");
    if (width === split.ariaValueNow) throw Error("The splitter did not move");
  } else if (!document.querySelector('main[inert]') || !document.querySelector('[role="dialog"]'))
    throw Error("Missing inspection sheet");
  const line = document.querySelector<HTMLElement>("[data-kind=add] .du-developer-number:not(:empty)")!;
  line.dispatchEvent(new PointerEvent("pointerdown", { bubbles: true, isPrimary: true, clientY: line.getBoundingClientRect().top + 2 }));
  window.dispatchEvent(new PointerEvent("pointerup"));
  await frame();
  await click(button(ui("inspect.send")));
  if (!words().includes("greenhouse")) throw Error("Sending the selection cleared the draft");
  await click(button(ui("inspect.plan")));
  if (!document.querySelector("#inspector")?.textContent.includes("Update the calendar")) throw Error("Missing plan");
  await key("Escape", true);
  if (!document.querySelector("#inspector")) throw Error("Composition closed the pane");
  await key("Escape");
  await until("Escape left the pane open", () => !document.querySelector("#inspector"));
  if (document.activeElement !== document.querySelector("main [data-command=inspect]")) throw Error("Close did not restore focus");
  const field = box();
  field.focus();
  field.dispatchEvent(new KeyboardEvent("keydown", { key: "e", ctrlKey: true, shiftKey: true, bubbles: true }));
  await until("Did not open the file list", () => document.querySelector("#inspector")?.textContent.includes("calendar.md"));
  await key("Escape");
  if (document.activeElement !== field) throw Error("Lost the composer");
}

async function begin() {
  // A program that fills the box in for the person sends no event with its words. They are the draft all the same, and still there after a look at Settings.
  box().innerText = "Plan the spring beds";
  await frame();
  if (box().dataset.placeholder) throw Error("The hint stands over the words");
  await click(button(ui("views.settings")));
  await until("Settings did not open", () => document.querySelector("[data-region=settings]"));
  await click(button(ui("goBack")));
  await until("A look at Settings lost the words", () => words() === "Plan the spring beds");
  box().focus();
  await key("Enter");
  await until("Starting work did not lead to its task", () => heading() === "Plan the spring beds");
  if (document.activeElement !== document.querySelector("main")) throw Error("The new task did not take focus");
  if (!document.querySelector("[role=feed]")?.textContent.includes("Plan the spring beds")) throw Error("The task lost the person's own words");
}

// Whom the start is with changes by a seat, by its plus and in the list, and the question, the box and the list say the same after each.
const directory = () => document.querySelector<HTMLElement>("[data-directory]");
const seat = (name: string) => [...directory()!.querySelectorAll<HTMLElement>(".du-prompt-seat")].find(one => one.querySelector("b")?.textContent === name)!;
const doneChoosing = () => click(document.querySelector<HTMLElement>("[data-command=directory-done]")!);

async function whom() {
  const main = document.querySelector("main")!, asked = () => main.querySelector("h1")!.textContent;
  const who = () => main.querySelector<HTMLElement>(".du-prompt-to-one")!;
  const told = (...names: string[]) => { for (const text of [asked(), who().ariaLabel!]) if (names.some(name => !text.includes(name))) throw Error("Missing a chosen companion in " + text); };
  await click(who());
  await click(seat("Wren").querySelector<HTMLElement>("[aria-pressed]")!);
  await doneChoosing();
  told("Wren");
  await until("Choosing somebody did not lead back to the words", () => document.activeElement === box());
  if (!main.querySelector("[data-command=check]") || !main.querySelector(".du-prompt-to-part")) throw Error("One companion has no role or check beside them");
  who().focus();
  await click(who());
  const input = directory()!.querySelector("input")!;
  if (document.activeElement !== input) throw Error("The directory did not open on its search");
  await click(seat("Reed").querySelector<HTMLElement>("button.du-prompt-seat-also")!);
  told("Wren", "Reed");
  if (main.querySelector("[data-command=check]")) throw Error("A talk with several cannot be a checked task");
  input.focus();
  inputText(input, "Fern");
  await frame();
  await key("ArrowDown");
  if (document.activeElement !== seat("Fern").querySelector("button")) throw Error("The first match did not take focus");
  await click(seat("Fern").querySelector<HTMLElement>("button.du-prompt-seat-also")!);
  told("Wren", "Reed", "Fern");
  await key("Escape");
  await until("Escape did not lead back to the button", () => !directory() && document.activeElement === who());
  // By the keys alone: the first Enter takes the match, and the next one leaves with it.
  await click(who());
  inputText(directory()!.querySelector("input")!, "Moss");
  await frame();
  await key("Enter");
  told("Moss");
  if (!directory() || asked().includes("Wren")) throw Error("Enter did not take the one match alone");
  await key("Enter");
  await until("A second Enter did not lead back to the words", () => !directory() && document.activeElement === box());
  told("Moss");
  await click(who());
  await click(document.querySelector<HTMLElement>("[data-command=everyone]")!);
  if (directory() || asked() !== ui("home.ask")) throw Error("The team did not take the start back");
}

// The title waits in the task's options, and is read on the button that opened them.
async function options() {
  const opener = () => document.querySelector<HTMLElement>("main [data-command=opening]");
  const fields = () => [...document.querySelectorAll<HTMLInputElement>("[data-region=opening-fields] input")];
  if (fields().length !== 2 || document.activeElement !== fields()[0]) throw Error("The options did not open on the title");
  inputText(fields()[0]!, "Open day");
  await frame();
  await key("Enter", true);
  if (!fields().length) throw Error("Composition closed the options");
  await key("Enter");
  await until("Enter did not lead back to the button", () => !fields().length && document.activeElement === opener());
  if (!opener()!.textContent.includes("Open day")) throw Error("The title is not on the button");
}

async function comesAs() {
  const part = () => document.querySelector<HTMLElement>(".du-prompt-to-part")!;
  if (!directory()) await click(part());
  await click([...directory()!.querySelectorAll<HTMLElement>("[data-region=directory-choice] button")].find(one => one.textContent === "Fern")!);
  if (document.activeElement !== directory()!.querySelector("input")) throw Error("The roles of one did not take the focus");
  await click(seat("reviewer").querySelector<HTMLElement>("button")!);
  if (!part().ariaLabel!.includes("Fern reviewer")) throw Error("The role did not go to the one it was chosen for");
  await doneChoosing();
}

async function signIn() {
  await click(button(ui("accounts.manage")));
  await frame();
  if (!document.querySelector("main h1")?.textContent.includes(ui("views.settings"))) throw Error("Signing in is not one press away");
}

async function home() {
  const waiting = () => document.querySelector<HTMLElement>("[data-region=attention]")!;
  const count = () => Number(document.querySelector("[data-command=needs]")!.textContent.match(/\d+/)![0]);
  const before = count();
  if (before !== waiting().querySelectorAll("li[data-id]").length) throw Error("The strip and the page count different things");
  // The permission is open. The question takes a line until it is gone to, and its field then has the keyboard.
  await click([...waiting().querySelectorAll<HTMLElement>("li:not([data-open]) button")].find(line => line.textContent.includes("rain date"))!);
  await until("The question did not open with its field", () => document.activeElement?.closest("[data-request]")?.textContent.includes("rain date"));
  const answer = document.activeElement as HTMLElement;
  if (answer.getAttribute("role") !== "textbox") throw Error("The answer does not stand under its question");
  document.execCommand("insertText", false, "Yes, the 28th.");
  await frame();
  if (!await key("Enter", true, false, answer) || !answer.textContent) throw Error("Composition sent an unfinished answer");
  await key("Enter", false, false, answer);
  await until("The answer was not sent", () => !waiting().contains(answer) || !answer.textContent);
  const first = waiting().querySelector<HTMLElement>("li[data-id]")!;
  if (!first.hasAttribute("data-open")) await click(first.querySelector("button")!);
  // The shortcut number is hidden from the accessible label. Pick by the visible decision, regardless of its position.
  const once = [...waiting().querySelectorAll<HTMLButtonElement>("button[data-choice]")].find(choice => choice.querySelector(":scope > span")?.textContent.startsWith(ui("once")));
  if (!once) throw Error("Missing permission choice: " + ui("once"));
  await click(once);
  await frame();
  if (count() !== before - 1) throw Error("A settled permission still waits");
  await click(button(ui("strip.needs", { number: String(count()) })));
  if (document.activeElement !== waiting()) throw Error("The strip did not lead to what waits");
}

async function parts() {
  const rail = await desk();
  const agent = rail.querySelector<HTMLElement>('[data-rail-section="rail/team"] .du-context-rail-label')!;
  const task = rail.querySelector<HTMLElement>('[data-rail-section="rail/parts"] [data-command="task/3"]')!;
  const x = agent.getBoundingClientRect().left;
  for (const line of [".du-context-rail-label", ".du-context-rail-description", ".preview"]) {
    const left = task.querySelector(line)?.getBoundingClientRect().left;
    if (!x || left === undefined || Math.abs(left - x) > 0.5) throw Error(`Task ${line} begins at ${left}, member at ${x}`);
  }
  if (document.querySelector("main[inert]")) await key("Escape");
  const given = [...document.querySelectorAll<HTMLElement>('.du-conversation-handoff-line[data-state="returned"]')].find(item => item.textContent.includes("Frost dates for each bed"))!;
  await click(given.querySelector<HTMLElement>("button[aria-expanded]")!);
  await click(given.querySelector<HTMLElement>("[data-part=items] button")!);
  await until("The hand-over did not lead to its part", () => heading() === "Frost dates for each bed");
  await click(document.querySelector<HTMLElement>("main [data-command=whole]")!);
  await until("The part did not lead back to its task", () => heading() === "Planting calendar");
  const field = await write("Add the herb bed.");
  await key("Enter", false, false, field);
  await until("The task did not take the words", () => !words());
}

// What a companion asked others is followed from where the person spoke to it. A question that waits further down is answered there, everyone it held up goes on,
// and each question leads to the line it came in on, and from there back.
async function asked() {
  const home = heading(), bar = () => document.querySelector<HTMLElement>(".du-conversation-activity")!;
  if (bar().dataset.state !== "needs-you") throw Error("The bar does not say who waits");
  await click([...bar().querySelectorAll("button")].at(-1)!);
  await until("The question did not take the keyboard", () => document.activeElement?.closest("[data-pane=end] [data-request]"));
  const answer = await write("Go by the new plan.", document.querySelector<HTMLElement>("[data-pane=end] [data-request] [contenteditable]")!);
  await key("Enter", false, false, answer);
  await until("Those it held up did not go on", () => bar().dataset.state === "running");
  if (heading() !== home) throw Error("Answering left the conversation");
  await click(column().querySelector<HTMLElement>('[data-rail-section="rail/parts"] [data-command="exchange/201"]')!);
  await until("The question did not lead to where it was answered", () => heading() !== home && document.querySelector('[data-entry="session/91/entry/3"]'));
  const back = () => document.querySelector<HTMLElement>('[data-rail-section="rail/related"] .du-context-rail-row [data-rail-stop]');
  if (!back()) await click(document.querySelector<HTMLElement>("main [data-command=inspect]")!);
  await until("Nothing says who asked", back);
  await click(back()!);
  await until("The answer did not lead back to where it was asked", () => heading() === home);
}

// Work given away is followed from where it was given. What a part asks is answered beside the conversation, each part has one mark wherever it is told, the
// counts agree, and what came back is one press away and leads here again.
async function given() {
  const home = heading(), bar = () => document.querySelector<HTMLElement>(".du-conversation-activity")!, marks = (root: ParentNode, lines: string) =>
    [...root.querySelectorAll<HTMLElement>(lines)].map(line => line.querySelector<HTMLElement>(".du-conversation-mark")?.dataset.state).join();
  await click([...bar().querySelectorAll("button")].at(-1)!);
  await until("The question did not take the keyboard", () => document.activeElement?.closest("[data-pane=end] [data-request]"));
  if (heading() !== home) throw Error("Answering left the conversation");
  await click(document.querySelector<HTMLElement>("[data-pane=end] [data-request] button[data-choice]")!);
  await until("The answered question still waits", () => bar().dataset.state === "running");
  const parts = () => column().querySelector<HTMLElement>('[data-rail-section="rail/parts"]')!, told = marks(parts(), ".du-context-rail-line");
  if (told !== "done,running,waiting,waiting,failed") throw Error("The parts stand as " + told);
  await click(bar().querySelector<HTMLElement>(".du-conversation-activity-line")!);
  if (marks(bar(), ".du-conversation-step-mark") !== told) throw Error("The bar tells " + marks(bar(), ".du-conversation-step-mark"));
  if (marks(document, ".du-conversation-handoff-line") !== "done,running,waiting,failed") throw Error("The conversation tells " + marks(document, ".du-conversation-handoff-line"));
  const count = parts().querySelector(".du-context-rail-count")!.textContent;
  if (bar().querySelector(".du-conversation-activity-now")!.textContent !== count) throw Error("The bar and the column count apart");
  const fold = parts().querySelector<HTMLElement>(".du-context-rail-fold")!;
  await click(fold);
  if (marks(parts(), ".du-context-rail-line") !== "done,running,waiting,failed") throw Error("A closed part lost its mark or kept its own parts open");
  await click(parts().querySelector<HTMLElement>('[data-command="task/41"]')!);
  await until("The part did not open", () => heading() !== home);
  // The way back is to the very line: the words that brought its result, or while it is still out the card it stands in.
  await click(document.querySelector<HTMLElement>("main [data-command=whole]")!);
  await until("The part did not lead back to the line that brought its result", () => heading() === home && entry("session/40/entry/3")?.contains(document.activeElement));
  if (!document.querySelector("[data-pane=end] [data-region=overview]")) await click(document.querySelector<HTMLElement>("main [data-command=inspect]")!);
  await until("The overview did not open", () => document.querySelector('[data-rail-section="rail/parts"]'));
  await click(parts().querySelector<HTMLElement>('[data-command="task/43"]')!);
  await until("The other part did not open", () => heading() !== home);
  await click(document.querySelector<HTMLElement>("main [data-command=whole]")!);
  await until("The part that is out did not lead back to its card", () => heading() === home && entry("session/40/gave/task/43")?.contains(document.activeElement));
}

// A window that opens again stands at the line the last one was read at. Where the reader goes from there is noted once they rest, and nothing at the last line.
async function resumed() {
  const area = document.querySelector<HTMLElement>(".du-conversation-flow-room")!, top = (id: string) => entry(id)!.getBoundingClientRect().top - area.getBoundingClientRect().top;
  await until("The line that was being read is not here", () => entry(line));
  await until("The window did not open at the line that was being read, but " + Math.round(top(line)) + " below the top", () => Math.abs(top(line) - 24) <= 2);
  area.scrollTop += 600;
  await until("The line the reader went on to was not noted", () => { const left = morning.kept().places["session/60"]; return left && left.row !== line && Math.abs(top(left.row) - left.offset) <= 1; });
  area.scrollTop = area.scrollHeight;
  await until("A conversation read to its last line is still kept at another", () => !morning.kept().places["session/60"]);
}

async function wentOn() {
  const before = document.querySelector("main .du-conversation-flow-room")!.textContent;
  await click(dock().querySelector<HTMLElement>("[data-command=successor]")!);
  await until("The one who has the work now did not open", () => document.querySelector("main .du-conversation-flow-room")?.textContent?.includes("接着从第七块往下改") && before !== document.querySelector("main .du-conversation-flow-room")!.textContent);
}

// What stands still is beside the talk. Its button opens on the roles they can do it in, each with its model. Nothing is given before one of them is chosen, and then
// just that task.
const ways = () => [...document.querySelectorAll<HTMLElement>("[data-du-nav-layer][data-state=open] [role=menuitem]")];
async function goOnAs(role: string, model: string, ...others: string[]) {
  await until("The ways to go on do not open", () => ways().length > 1);
  for (const words of [role, model, ...others]) if (!ways().some(way => way.textContent.includes(words))) throw Error("Not said before the press: " + words);
  if (handed.length) throw Error("Opening the choice gave the work away");
  await click(ways().find(way => way.textContent.includes(ui("unfinished.as", { role })))!);
}
async function welcomed() {
  const group = () => column().querySelector<HTMLElement>(`[data-rail-section="rail/unfinished"]`)!, line = (task: string) => group().querySelector<HTMLElement>(`[data-command="${task}"]`)!.closest("li")!;
  const give = () => line("task/22").querySelector<HTMLElement>(`[aria-label="${ui("unfinished.give", { name: "Moss", task: "座位表" })}"]`);
  if (handed.length || !group().textContent.includes("座位表") || group().textContent.includes("接驳车时刻")) throw Error("The work that was left is not told as it stands");
  await click(give()!);
  await goOnAs("finisher", "Grove · Autumn", "writer", "Meadow · Summer", ui("unfinished.kept"));
  await until("What became of the press is not told on its line", () => line("task/22").textContent.includes(ui("tasks.done.reassign")) && !give());
  if (JSON.stringify(handed) !== JSON.stringify([{ row: "task/22", payload: { companion: "moss", role: "finisher" } }])) throw Error("Not given once, to the one in this talk and as what they are: " + JSON.stringify(handed));
  if (!document.querySelector("main")!.textContent.includes("要我接哪一件")) throw Error("The talk was left");
}

// The form begins with what they are there, says what it runs on now and before, and goes back to the task's own role at a press.
async function relieved() {
  await until("The form does not say what it will run on", () => column().textContent.includes(ui("unfinished.runs", { role: "finisher", agent: "Grove · Autumn" })) && column().textContent.includes(ui("unfinished.was", { role: "writer", agent: "Meadow · Summer" })));
  for (const words of [ui("tasks.effect.reassign"), "Wren"]) if (!column().textContent.includes(words)) throw Error("The form does not say: " + words);
  await click(button(ui("unfinished.keep", { role: "writer" }), column()));
  await until("The role of the task did not come back", () => column().textContent.includes(ui("unfinished.runs", { role: "writer", agent: "Meadow · Summer" })));
  await click(button(ui("tasks.confirm"), column()));
  await until("The task was not given", () => handed.length === 1 && !column().querySelector("[data-confirm]"));
  if ((handed[0]!.payload as { role: string }).role !== "writer") throw Error("The role that was kept did not go along");
}

// The whole way from their card: a project that has roles of its own, one of them for this companion, and then the work that stands still there.
async function placed() {
  const post = () => main().querySelector<HTMLElement>(`[data-command^="post/"]`)!;
  await choose([...named("posts").querySelectorAll<HTMLElement>("button")].find(field => field.ariaLabel?.startsWith(ui("regulars.assign")))!, "社区花园");
  await until("The project is not listed", post);
  if (handed.length) throw Error("Giving them the project started something");
  await choose(post().querySelector<HTMLElement>(`[aria-label^="${ui("regulars.role")}"]`)!, "finisher");
  await until("What they are there was not kept", () => post().querySelector(`[aria-label^="${ui("regulars.role")}"]`)!.textContent!.includes("finisher"));
  await click(button(ui("unfinished.give", { name: "Moss", task: "座位表" }), post()));
  await goOnAs("finisher", "Grove · Autumn", "Meadow · Summer");
  await until("Their card does not say that the work is theirs", () => handed.length === 1 && post().textContent.includes(ui("tasks.done.reassign")));
}

// One line over the box names what waits, leads to it, and then names the next.
async function unsent() {
  const more = () => dock().querySelector<HTMLElement>("[data-command=unsent]");
  const brief = () => [...document.querySelectorAll<HTMLTextAreaElement>("[data-pane=end] textarea")].find(({ value }) => value.includes("按街道分开"));
  await click(more()!);
  await until("The form that hands work on did not come back", brief);
  if (document.querySelector("[data-pane=end]")?.closest("[inert]")) throw Error("The form is out of reach");
  // Escape puts a form away with what was written in it, never the words, and the line over the box brings it back. A key the input method takes is not for the form.
  brief()!.focus();
  await key("Escape", true);
  if (!brief()) throw Error("Escape in a composition closed the form");
  await key("Escape");
  await until("Escape did not put the form away", () => !brief());
  await until("The form that was put away is not named over the box", more);
  await click(more()!);
  await until("What was written before Escape did not come back", brief);
  await until("The words in the part are not named", () => more()?.closest("[data-tone], div")?.textContent && dock().textContent!.includes("第三位出借人"));
  await click(more()!);
  await until("The words did not lead to the page that has them", () => words().includes("第三位出借人"));
  // The next sentence is begun with an input method while the one before is still on its way. Only the new one stays.
  const field = box();
  field.focus();
  field.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", bubbles: true, cancelable: true }));
  field.dispatchEvent(new CompositionEvent("compositionstart", { bubbles: true }));
  field.append(document.createTextNode("明天再问"));
  field.dispatchEvent(new InputEvent("input", { bubbles: true, isComposing: true, inputType: "insertCompositionText" }));
  for (let i = 0; i < 6; i++) await frame();
  field.dispatchEvent(new CompositionEvent("compositionend", { bubbles: true, data: "明天再问" }));
  await until("The sentence that was sent came back with the next one: " + words(), () => words() === "明天再问");
}

// A lesson leads back to the line it came from, and another one begins at a line: with its words and whose they are, for whoever of the chat it changed.
async function learned() {
  const said = () => [...document.querySelectorAll<HTMLElement>("main [data-entry]")].find(line => line.textContent.includes("积水的小路"))!, pane = () => document.querySelector<HTMLElement>("#inspector")!;
  await click([...pane().querySelectorAll<HTMLElement>("[data-row='lesson/84'] [data-region=came-from] button")][0]!);
  await until("The quotation did not lead to its line", () => said().contains(document.activeElement));
  await click(said().querySelector<HTMLElement>("button[aria-haspopup=menu]")!);
  await until("The line's menu did not open", () => document.querySelector("[role=menu]"));
  await click([...document.querySelectorAll<HTMLElement>("[role=menu] [role^=menuitem]")].find(item => item.textContent.includes(ui("lesson.begin")))!);
  const fields = () => [...pane()?.querySelectorAll<HTMLTextAreaElement>("textarea") ?? []];
  await until("The line's words did not come into the form", () => fields().some(field => field.value.includes("两位老人走到一半就回去了")));
  await click([...pane().querySelectorAll<HTMLElement>("[data-layout=segments] button")].find(one => one.textContent === "Moss")!);
  await until("What was begun did not go over to the other companion", () => fields().length === 2 && pane().textContent.includes(ui("context.reach.companion.help", { companion: "Moss" })));
}

// Words typed in the box go where they belong from the menu beside it: the form has them and the keyboard, says whom they reach and from when, and asks for no
// reason. The box lets go of them once they are kept.
async function kept() {
  const form = () => document.querySelector<HTMLElement>("[data-pane=end] [data-region=note]"), entry = (name: string) => [...document.querySelectorAll<HTMLElement>(".du-prompt-layer button, .du-prompt-layer [role^=menuitem]")].find(one => one.textContent.includes(name));
  await write("Water at dusk");
  await click(document.querySelector<HTMLElement>("main .du-prompt-plus")!);
  await until("The menu does not say that words can be kept", () => entry(pressLabel("learn")) && entry(ui("context.reach.task")));
  await click(entry(pressLabel("learn"))!);
  await until("The menu does not name the project", () => entry(ui("context.reach.project")));
  await click(entry(ui("context.reach.project"))!);
  await until("The words did not come into the form with the keyboard", () => form()?.querySelector("textarea")?.value === "Water at dusk" && document.activeElement === form()!.querySelector("textarea"));
  if (!form()!.textContent.includes(ui("context.from.later", { task: ui("context.reach.task") }))) throw Error("Nothing says that whoever is at work does not get it");
  const add = button(ui("context.add.send"), form()!);
  if (add.disabled) throw Error("It cannot be kept without a reason");
  await click(add);
  await until("Nothing says that it was kept, or the box still has it: " + words(), () => !form() && column().textContent.includes(ui("tasks.done.learn")) && !words());
}

// The words of every line in the overview begin on one edge, whoever draws the line, and the arrow keys walk them all.
async function edges() {
  if (!document.querySelector(".du-context-rail")) await click(document.querySelector<HTMLElement>("main [data-command=inspect]")!);
  await until("The overview did not open", () => document.querySelector(".du-context-rail"));
  const rail = column(), begins = (line: Element) => {
    const words = document.createRange();
    // A name cut in two is said whole for a screen reader, in a box one pixel wide.
    words.selectNodeContents(document.createTreeWalker(line, NodeFilter.SHOW_TEXT, node => node.parentElement!.offsetWidth > 1 ? NodeFilter.FILTER_ACCEPT : NodeFilter.FILTER_REJECT).nextNode()!);
    return words.getBoundingClientRect().left;
  };
  const lines = [...rail.querySelectorAll<HTMLElement>(".du-context-rail-words, .du-context-rail-more, .du-outputs-row-words, .du-outputs-more, summary")].filter(line => line.checkVisibility());
  const outputs = lines.filter(line => line.className.includes("du-outputs-")), edge = begins(lines[0]!);
  if (!outputs.length) throw Error("The overview has no line of an output.");
  for (const line of lines) if (Math.abs(begins(line) - edge) > 0.5) throw Error(`"${line.textContent}" begins at ${begins(line)}, the first line at ${edge}`);
  const row = outputs[0]!.closest<HTMLElement>("[data-outputs-stop]")!, head = rail.querySelector<HTMLElement>("[data-rail-stop]")!;
  head.focus();
  for (let step = 0; step < lines.length * 2 && document.activeElement !== row; step++) await key("ArrowDown", false, false, document.activeElement as HTMLElement);
  if (document.activeElement !== row) throw Error("The arrow keys do not reach the outputs.");
}

async function timeline() {
  const list = document.querySelector("[data-region=timeline]")!;
  if (!list.textContent.includes(ui("tasks.replaced")) || !list.textContent.includes("697cf3fe")) throw Error("Missing drift");
  await click(button(ui("tasks.continue"), list));
  if (!list.textContent.includes(ui("views.pressTimeout")) || !list.textContent.includes("697cf3fe"))
    throw Error("A lost continuation must keep the old page until settlement");
  await click(button(ui("discard"), list));
  await frame();
  if (!list.textContent.includes(ui("tasks.emptyPage")) || button(ui("map.previous"), list).disabled)
    throw Error("Discard did not recover the bookmarked page");
  await click(button(ui("tasks.continue"), list));
  if (!list.textContent.includes(ui("views.land.content"))) throw Error("Did not reach the proof");
  const summary = list.closest("details")!.querySelector("summary")!;
  await click(summary);
  await click(summary);
  await frame();
  if (!list.textContent.includes(ui("views.pressTimeout"))) throw Error("Reopening skipped the saved visit");
  await click(button(ui("retry"), list));
  await click(button(ui("map.previous"), list));
  if (!list.textContent.includes(ui("tasks.emptyPage"))) throw Error("Lost the previous cursor");
}

async function landing() {
  const land = (await desk()).querySelector<HTMLElement>("[data-command=land]")!;
  await click(land);
  if (!column().textContent.includes(ui("tasks.effect.land"))) throw Error("Landing was not explained before it was confirmed");
  await key("Escape");
  if (document.activeElement !== land) throw Error("Did not return to Land");
  await click(button(ui("tasks.source"), column()));
  await until("The proposal did not lead to its source", () => heading() === "Irrigation log");
  await click(button(ui("views.record.retrospective"), await desk()));
  await until("The source did not lead to its proposal", () => heading() === "Explain the date format in the irrigation guide");
}

async function output() {
  const log = column().querySelector<HTMLElement>("pre")!;
  log.focus();
  if (document.activeElement !== log || !log.textContent.includes("<date>  7.9")) throw Error("Lost the check output");
  if (!column().textContent.includes("package.json:8")) throw Error("Missing Map evidence");
}

const form = () => document.querySelector<HTMLElement>("[data-row='act/task/10']")!;

async function split() {
  const mate = () => form().querySelector<HTMLElement>(".du-prompt-to-one")!;
  if (mate().getAttribute("aria-haspopup") !== "dialog") throw Error("A task still has a separate menu of companions");
  await click(mate());
  const cards = directory()!.querySelector("[data-directory-results]")!;
  if (cards.scrollHeight > cards.clientHeight) throw Error("A list that fits scrolls");
  const first = directory()!.querySelector<HTMLElement>(".du-prompt-seat-open")!, name = first.querySelector("b")!.textContent;
  await click(first);
  await until("The companion did not get this part", () => !directory() && mate().textContent.includes(name));
  await click(mate());
  await click(button(ui("companion.none"), directory()!.closest<HTMLElement>("[role=dialog]")!));
  await until("The part still names someone", () => !directory() && !mate().textContent.includes(name));
  const targets = [...form().querySelectorAll("button[aria-pressed]")];
  if (!targets.some(b => b.textContent === "Soil readings") || targets.some(b => b.textContent === "Planting page for the website"))
    throw Error("The split did not follow the offered wait targets");
  await click(button(ui("tasks.addChild"), form()));
  if (form().querySelectorAll("textarea").length !== 3) throw Error("The split lost a part");
  // Remove the empty part just added. Deleting the first would leave the new one with no brief to send.
  const confirm = () => button(ui("tasks.confirm"), form());
  if (!confirm().disabled) throw Error("A blank part could be sent");
  await click(button(ui("roles.remove"), form(), -1));
  if (confirm().disabled) throw Error("The original parts could not be sent");
  await click(confirm());
  if (!column().textContent.includes(ui("tasks.cycle")) || form().querySelectorAll("textarea").length !== 2)
    throw Error("The refused split lost the reason or the draft");
}

async function steer() {
  const confirm = () => button(ui("tasks.confirm"), form());
  const scope = () => form().querySelector("select")!;
  if (scope().value !== "tree" || !form().textContent.includes(ui("tasks.effect.stop"))) throw Error("Missing the reach or the effect of Stop");
  await click(confirm());
  if (!form().textContent.includes(ui("tasks.changed")) || !confirm().disabled) throw Error("The competing change did not invalidate the preview");
  await click(button(ui("tasks.stop"), column()));
  if (confirm().disabled || scope().value !== "tree") throw Error("Refreshing the preview lost its scope");
  await click(confirm());
  if (form()) throw Error("The refreshed stop was not accepted");
  if (words() !== "Use the dates in the log." || !button(ui("tasks.scope"), dock()).ariaLabel?.includes(ui("tasks.tree").split("{number}")[0]!.trim()))
    throw Error("Stopping took the words waiting in the box");
}

async function openTask() {
  const main = document.querySelector("main")!, project = () => button(ui("where.title"), main);
  if (!project().ariaLabel?.includes("garden") || !main.textContent.includes("7a1b940")) throw Error("Missing registered line or requirements");
  const preview = () => document.querySelector("[data-region=draft-impact]")?.textContent;
  if (!preview()?.includes("garden · seeds")) throw Error("Missing affected repositories before opening a task");
  const who = () => main.querySelector<HTMLElement>(".du-prompt-to-one")!;
  await click(who());
  await until("The project's roles have not arrived", () => directory()?.querySelector("[data-kind=role] button"));
  await click(directory()!.querySelector<HTMLElement>("[data-kind=role] button")!);
  await doneChoosing();
  const check = main.querySelector<HTMLElement>("[data-command=check]")!;
  if (check.getAttribute("aria-pressed") === "true") await click(check);
  if (!main.querySelector(".du-prompt-places")) throw Error("One agent has no choice of where it works");
  if (!preview()?.includes("garden · seeds")) throw Error("Missing affected repositories beside Start");
  const asked = impact.asked.length, issues: string[] = [];
  for (const text of ["O", "Or", "Orc", "Orch"]) {
    await write(text);
    if (!preview()?.includes("garden · seeds")) issues.push("Typing " + text + " hid the last affected repositories.");
  }
  await until("Missing impact of the finished words", () => impact.asked.at(-1) === "Orch");
  if (impact.asked.length > asked + 1) issues.push(`One burst of typing asked for its impact ${impact.asked.length - asked} times.`);
  if (issues.length) throw Error(issues.join(" "));
  impact.held.set("Lost read", async () => { throw new ShenoraError({ code: IpcErrorCodes.timeout, message: "timeout" }); });
  await write("Lost read");
  await until("Failed impact read did not show unavailable", () => preview()?.includes(ui("views.unavailable")));
  if (preview()?.includes(ui("views.pressTimeout"))) throw Error("A preview is not a press to wait for");
  await click(who());
  await click(document.querySelector<HTMLElement>("[data-command=everyone]")!);
  async function hold(brief: string) {
    let answer: ((affected: string[]) => void) | undefined;
    impact.held.set(brief, () => new Promise(resolve => { answer = resolve; }));
    await write(brief);
    await until("Missing impact read for " + brief, () => answer);
    return answer!;
  }
  const older = await hold("Update the seeds");
  const newer = await hold("Update the orchard");
  newer(["orchard"]);
  await frame();
  if (!preview()?.includes("orchard")) throw Error("Missing current impact");
  older(["seeds"]);
  await frame();
  if (!preview()?.includes("orchard") || preview()?.includes("seeds")) throw Error("Late impact displaced the current result");
  await click(project());
  await pick();
  if (preview()?.includes("orchard")) throw Error("Changed repository kept the old Map preview");
  if (main.textContent.includes("7a1b940")) throw Error("Changed line kept the old requirements");
}

// The first thing an open list offers.
async function pick(option = "[role=option]") {
  await until("No list opened", () => document.querySelector(option));
  await click(document.querySelector<HTMLElement>(option)!);
}

function button(name: string, root: ParentNode = document, index = 0) {
  const found = [...root.querySelectorAll("button")].filter(b => (b.ariaLabel ?? b.textContent).trim().startsWith(name)).at(index);
  if (!found) throw Error("Missing button: " + name);
  return found;
}

// A choice from a list is a button that shows what is chosen. What there is to choose from stands on the page only while it is open.
function choice(name: string, group?: string) {
  const titled = (part: Element) => part.ariaLabel ?? document.getElementById(part.getAttribute("aria-labelledby") ?? "")?.textContent;
  const root = group ? [...document.querySelectorAll("[role=group]")].find(part => titled(part)?.trim() === group) : document;
  const found = [...root?.querySelectorAll<HTMLButtonElement>("button:is([aria-haspopup=listbox], [aria-haspopup=dialog])") ?? []]
    .find(b => b.ariaLabel?.startsWith(name) || [...b.labels].some(l => l.textContent.startsWith(name)));
  if (!found) throw Error("Missing choice: " + name);
  return found;
}

async function key(key: string, isComposing = false, repeat = false, target = document.activeElement!) {
  const allowed = target.dispatchEvent(new KeyboardEvent("keydown", { key, ctrlKey: key === "k" || key === "n", bubbles: true, cancelable: true, isComposing, repeat }));
  await frame();
  return allowed;
}

async function click(control: HTMLElement) {
  control.click();
  await frame();
  return control;
}

export async function openSearch(text: string) {
  await key("k");
  return editText(ui("searchAll"), text);
}

// The accounts stand at the foot of the list, which a narrow window keeps in its drawer.
export async function openAccountMenu() {
  if (!document.querySelector("[data-command=accountMenu]")) await click(button(ui("sidebar")));
  return click(document.querySelector<HTMLElement>("[data-command=accountMenu]")!);
}

function inputText(input: HTMLInputElement | HTMLTextAreaElement, text: string) {
  Object.getOwnPropertyDescriptor(Object.getPrototypeOf(input), "value")!.set!.call(input, text);
  input.dispatchEvent(new Event("input", { bubbles: true }));
}

async function choose(field: HTMLElement, name: string) {
  await click(field);
  const option = () => [...document.querySelectorAll<HTMLElement>("[role=option]")].find(o => o.textContent.trim().startsWith(name));
  await until("Not offered: " + name, option);
  await click(option()!);
}

async function editText(label: string, text: string) {
  const input = document.querySelector<HTMLInputElement | HTMLTextAreaElement>(`:is(input,textarea)[aria-label="${CSS.escape(label)}"]`)!;
  inputText(input, text);
  await frame();
  return input;
}

async function draft(ask: boolean) {
  const toggle = button(ui("sidebar"));
  if (toggle.ariaExpanded === "false") {
    const main = document.querySelector("main")!, width = main.clientWidth;
    await click(toggle);
    const side = document.querySelector("nav")!;
    if (main.clientWidth !== width) throw Error("The narrow list displaced the draft");
    await key("Escape");
    await until("Escape left the narrow list open", () => !side.isConnected);
  }
  if (ask) {
    if (!card() || box().offsetParent) throw Error("The live ask did not replace the composer");
    await click(card()!.querySelector<HTMLElement>("[data-choice]")!);
    await until("Missing receipt", () => document.querySelector("[role=feed]")?.textContent.includes(ui("views.allowedOnce")));
  }
  const field = box(), original = words();
  if (!original) throw Error("Missing refused draft");
  const dataTransfer = new DataTransfer();
  dataTransfer.items.add(new File(["1,red"], "colours.csv"));
  const drop = new DragEvent("drop", { dataTransfer, bubbles: true, cancelable: true });
  // The desktop prevents navigation at capture time, before any editor sees the drop.
  if (ask) drop.preventDefault();
  if ((ask ? document.querySelector("main")! : field).dispatchEvent(drop)) throw Error("A file drop would navigate away from the draft");
  await until("File did not join the draft", () => dock().textContent.includes("colours.csv") && !dock().querySelector("[role=listitem][data-state=loading]"));
  if (words() !== original) throw Error("The file displaced the words");
  const passage = document.querySelector("[role=feed] [data-quotable] p");
  if (passage) {
    getSelection()!.selectAllChildren(passage);
    passage.dispatchEvent(new PointerEvent("pointerup", { bubbles: true }));
    const quote = () => document.querySelector<HTMLElement>(".du-conversation-selection button");
    await until("A selected passage cannot be quoted", quote);
    await click(quote()!);
    if (!dock().querySelector(".du-prompt-quotes li") || document.activeElement !== field || words() !== original)
      throw Error("The selected passage did not join the words");
  }
  if (!await key("Enter", true, false, field)) throw Error("The IME lost Enter");
  if (words() !== original) throw Error("Composition submitted the draft");
  await key("Enter", false, true, field);
  if (words() !== original) throw Error("Key repeat submitted the draft");
  // What launched a turn is told under its line, and an open one stays open in another language.
  const turn = entry("turn")!, line = turn.querySelector<HTMLElement>(".du-conversation-turn-line")!;
  await click(line);
  setLanguage(lang === "en" ? "zh-Hans" : "en");
  if (await key("Enter", false, false, field)) throw Error("Enter did not submit");
  await until("A successful Send did not clear the draft", () => !words());
  if (dock().textContent.includes("colours.csv")) throw Error("Submitted file stayed in the draft");
  if (!line.isConnected || line.ariaExpanded !== "true" || !turn.textContent.includes(ui("views.attempt", { number: "1" }))
    || ![...turn.querySelectorAll("dt")].some(({ textContent }) => textContent === ui("record"))) throw Error("The open conversation kept the previous language");
}

async function navigation() {
  const toggle = button(ui("sidebar"));
  // Opening a session with an extension can turn the list into a drawer, and leaving it can bring the list back.
  async function find(text: string) {
    const input = await openSearch(text);
    if (document.activeElement !== input) throw Error("Search did not take focus");
    return input;
  }
  toggle.focus();
  await key("k", true);
  if (document.activeElement !== toggle) throw Error("IME opened search");
  // Stop waits in the menu of the heading, and Send is the box itself.
  for (const [name, control] of [["stop", document.querySelector(".du-conversation-header [aria-haspopup=menu]")], ["send", box()]] as const) {
    await find(pressLabel(name));
    await key("Enter");
    if (document.activeElement !== control) throw Error("Search missed " + name);
    if (await key("Enter", false, true)) throw Error("Held Enter could activate " + name);
  }
  const panels = document.querySelector<HTMLElement>("[data-command=displays]")!;
  if (panels.ariaExpanded !== "true") await click(panels);
  const panel = document.querySelector<HTMLElement>("[data-region=panels]")!;
  if (!panel?.textContent?.includes(lang === "en" ? "Planting journal" : "种植日志")) throw Error("No live panel in the session");
  if (!panel.querySelector("h3")?.textContent?.includes("March")) throw Error("Missing journal content");
  await click([...panel.querySelectorAll("a")].find(link => link.textContent === ui("inspect.show"))!);
  await until("Panel missed the linked session", () => heading()?.includes("整理花园笔记"));
  await click(button(ui("goBack")));
  const input = await find("greenhouse");
  if (document.querySelectorAll("[role=listbox] [data-item]").length !== 1) throw Error("Last words did not find one session");
  await key("Enter", true);
  if (!input.isConnected || document.activeElement !== input) throw Error("IME selected a result");
  await key("Enter");
  await until("Wrong session opened", () => heading()?.includes("整理花园笔记"));
  await until("The drawer covered the selected session", () => !document.querySelector("[data-region=shell][data-narrow] [data-pane=start] nav"));
  if (document.activeElement !== document.querySelector("main")) throw Error("Lost focus after selection");
  await click(button(ui("goBack")));
  await until("Back missed the prior session", () => heading()?.includes("Check the planting calendar"));
  window.dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowRight", altKey: true, cancelable: true }));
  await until("Alt+Right missed the visited session", () => heading()?.includes("整理花园笔记"));
  await find("calendar");
  const line = () => document.querySelector("[role=option] mark")?.closest<HTMLElement>("[role=option]");
  await until("The search missed what was said", () => !!line());
  await click(line()!);
  await until("The search did not lead to the line", () => entry("entry/2")?.querySelector("[data-marked]"));
  const list = button(ui("sidebar"));
  if (list.ariaExpanded !== "true") await click(list);
  const name = "session/2", tell = (press: string) => { listed(name)!.focus(); return key(press); };
  await until("Missing session in the list", () => listed(name));
  await tell("e");
  await until("Archived session stayed in recents", () => !listed(name));
  await click(document.querySelector<HTMLElement>("[data-pane=start] [data-kind=archived] h3 button")!);
  if (!listed(name) || listed(name)!.closest("section") !== listed("session/1")?.closest("section")) throw Error("Archive lost a session");
  await tell("e");
  await until("Unarchive kept it in the archive", () => listed(name)?.closest("section") !== listed("session/1")?.closest("section"));
  await tell("F2");
  const rename = document.querySelector<HTMLInputElement>("nav [data-naming] input")!, issues: string[] = [];
  inputText(rename, "Water log");
  const navigation = { position: 8, seen: 8, pinned: false, archived: false, muted: true, unread: false, group: "Green team" };
  watch.change(name, { navigation: { ...navigation, name: "Irrigation" }, text: "Irrigation" });
  await frame();
  if (!rename.isConnected || rename.value !== "Water log") issues.push("A name given elsewhere took the one being typed.");
  await key("Enter", false, false, rename);
  await until("The new name was not saved", () => listed(name)?.textContent.includes("Water log"));
  await until("Saving a name dropped the focus.", () => document.activeElement === listed(name));
  watch.change(name, { navigation: { ...navigation, name: "Wells" }, text: "Wells" });
  await frame();
  if (!listed(name)?.textContent.includes("Wells")) issues.push("A saved name hid the next one.");
  if (issues.length) throw Error(issues.join(" "));
  await key("n");
  await until("New work missed the words", () => !heading() && document.activeElement === box());
}

const main = () => document.querySelector<HTMLElement>("main")!;
const named = (command: string) => main().querySelector<HTMLElement>(`[data-command="${CSS.escape(command)}"]`)!;
const setting = (key: string) => named("setting/" + key);
const section = (kind: string) => click(document.querySelector<HTMLElement>("#settings-" + kind)!);
const draftOf = () => main().querySelector<HTMLElement>("[data-row=draft]")!;
/// Save stays in reach while it waits, so that its reason can be read.
const refused = () => button(ui("save"), draftOf()).ariaDisabled === "true";
const saved = (row: () => HTMLElement) => until("No Saved beside the control", () => !!row()?.textContent.includes(ui("settings.saved")));

// A read, a save or a change that arrives on its own time.
async function until(problem: string, met: () => unknown) {
  for (let i = 0; i < 120 && !met(); i++) await frame();
  if (!met()) throw Error(problem);
}

function pressed(name: string, row: HTMLElement) {
  if (button(name, row).ariaPressed !== "true") throw Error(name + " is not the choice in force");
}

// What a person meets on opening Settings: a few choices in words, each applied at the press.
async function settings() {
  const theme = () => setting("general.theme"), layout = () => setting("general.layout");
  if (/\b(general|defaults|roles)\.\w/.test(main().innerText)) throw Error("Settings opened on raw keys");
  const tabs = document.querySelector<HTMLElement>("#settings-general")!.closest<HTMLElement>("[role=tablist]")!;
  if (tabs.scrollWidth > tabs.clientWidth + 1) throw Error("Settings navigation cuts off a page name");
  if (theme().getBoundingClientRect().top > innerHeight / 2) throw Error("The first choices start below the middle of the window");
  button(ui("settings.dark"), theme()).click();
  button(ui("settings.wide"), layout()).click();
  await saved(layout);
  const tab = () => main().querySelector<HTMLButtonElement>("[role=tab][aria-selected=true]")!;
  const general = tab();
  general.focus();
  await key("ArrowRight", true);
  if (general !== tab()) throw Error("Composition switched sections");
  await key("ArrowRight");
  if (document.activeElement !== tab() || tab() === general) throw Error("Lost the next section");
  await section("general");
  pressed(ui("settings.dark"), theme());
  pressed(ui("settings.wide"), layout());
  await section("all");
  await choose(choice(ui("settings.scope")), "garden");
  await editText(ui("settings.search"), "@modified autumn");
  const found = main().querySelectorAll('[data-command^="setting/"]');
  if (found.length !== 1 || !found[0]!.textContent.includes("春天")) throw Error("Search missed the overridden value");
  await section("accounts");
  await section("roles");
  if (!choice(ui("settings.scope")).textContent.includes("garden")) throw Error("Visiting Accounts lost the workspace");
  await key("k");
  await editText(ui("searchAll"), ui("settings.theme"));
  await key("Enter");
  if (document.activeElement !== theme()) throw Error("Search did not land on the theme");
}

// Settings is an errand from the work: one press or Escape ends it wherever it was read to, and both sides are found as they were left.
async function wayHome() {
  const out = () => main().querySelector<HTMLElement>("[data-region=settings] button")!, area = () => main().querySelector<HTMLElement>("[data-scroll]")!;
  const inWork = (how: string) => until(how + " did not lead back to the conversation", () => heading()?.includes("Check the planting calendar"));
  const inSettings = () => until("Settings did not open", () => document.querySelector("#settings-general"));
  const down = async (top: number) => { area().scrollTop = top; await frame(); return area().scrollTop; };
  const seen = () => { const { top, bottom } = out().getBoundingClientRect(), { top: edge } = area().getBoundingClientRect(); return top >= edge && bottom <= edge + 96; };
  if (!out().textContent.includes("Check the planting calendar")) throw Error("The way out does not name the work it leads to");
  await section("roles");
  await click(named("role/builder").querySelector<HTMLElement>("button[aria-expanded]")!);
  if (await down(1e5) < 50) throw Error("There is nothing to read down to");
  if (!seen()) throw Error("The way out went away with what was read");
  // Words that are being typed are not put out of sight by one key, and another page does not lose them.
  const name = () => named("addRole").querySelector("input")!;
  inputText(name(), "gardener");
  name().focus();
  await key("Escape");
  if (!document.querySelector("#settings-roles")) throw Error("Escape left with words in a field");
  const left = await down(120);
  await section("general");
  if (area().scrollTop) throw Error("Another page did not begin at its top");
  await click(button(ui("goBack")));
  await until("Back missed the page before", () => named("addRole"));
  if (name().value !== "gardener") throw Error("Another page lost the name being typed");
  if (area().scrollTop !== left) throw Error("Back lost the reading place in Settings");
  await click(out());
  await inWork("The way out");
  if (document.activeElement !== box() || words() !== "Also check the frost dates.") throw Error("The words in hand are not ready to go on with");
  window.dispatchEvent(new KeyboardEvent("keydown", { key: ",", ctrlKey: true, cancelable: true }));
  await inSettings();
  await until("The search did not take the keyboard", () => document.activeElement?.matches("[data-region=settings] input[type=search]"));
  await key("Escape");
  await inWork("Escape");
  // Where the overview covers the conversation it keeps out of the way of Settings, and covers the conversation again afterwards.
  const beside = main().querySelector<HTMLElement>("[data-command=inspect]")!;
  if (beside.ariaExpanded !== "true") await click(beside);
  const covers = main().inert, opened = !!column().textContent;
  window.dispatchEvent(new KeyboardEvent("keydown", { key: ",", ctrlKey: true, cancelable: true }));
  await inSettings();
  if (main().inert) throw Error("Settings opened under what stands beside the work");
  await click(out());
  await inWork("The way out");
  await frame();
  if (!opened || main().inert !== covers || !column()?.textContent) throw Error("What stood beside the work is gone");
  if (covers && !column().contains(document.activeElement)) throw Error("What covers the work did not take the keyboard");
  if (covers) await key("Escape");
  // Home and its pages are read down as well, and the mouse has a button for each way.
  const members = () => document.querySelector<HTMLElement>("[data-pane=start] [data-command=members]");
  if (!members()) await click(button(ui("sidebar")));
  await click(members()!);
  await until("The members did not open", () => main().querySelector("[data-region=member]"));
  main().style.maxHeight = "200px";
  const read = await down(90);
  await click(button(ui("team.manage")));
  await inSettings();
  if (!out().textContent.includes(ui("nav.members"))) throw Error("The way out does not lead to the members");
  await click(out());
  await until("The members did not come back", () => main().querySelector("[data-region=member]"));
  if (!read || area().scrollTop !== read) throw Error("The members were not found where they were left");
  window.dispatchEvent(new MouseEvent("mouseup", { button: 3, cancelable: true }));
  await inWork("The mouse");
}

async function firstUse() {
  await click(button(ui("settings.openAccounts")));
  const add = button(ui("accounts.register"));
  await click(add);
  await click(document.querySelector<HTMLElement>('[role=menu] [role=menuitem]')!);
  const field = () => draftOf().querySelector("input")!, card = (name: string) => named("account/Meadow/" + name);
  const refused = () => button(ui("accounts.add"), draftOf()).ariaDisabled === "true";
  if (refused()) throw Error("The form does not open ready to be saved");
  inputText(field(), "");
  await frame();
  if (!refused() || !draftOf().textContent.includes(ui("accounts.unnamed"))) throw Error("An account without a name could be saved, or nothing said why not");
  inputText(field(), "day");
  await frame();
  if (refused()) throw Error("A named account could not be saved");
  // The first is the one that is probably signed in already. Another goes from the press to the page and back without a folder or a second press.
  await click(button(ui("accounts.add"), draftOf()));
  await until("The first account is not listed", () => card("day"));
  if (card("day").querySelector("[data-step]")) throw Error("Using the sign-in that is there began another");
  await click(button(ui("accounts.register")));
  await click(document.querySelector<HTMLElement>('[role=menu] [role=menuitem]')!);
  const name = field().value;
  await until("The keyboard did not go into the new form", () => draftOf().contains(document.activeElement));
  const go = button(ui("accounts.addAndSignIn"), draftOf());
  go.focus();
  await click(go);
  await until("The new account did not go on to its sign-in", () => card(name)?.querySelector("[data-step=waiting]"));
  await until("The page to sign in on did not take the keyboard", () => document.activeElement?.matches("[data-step] a[href]"));
  const code = card(name).querySelector<HTMLInputElement>("[data-step] input")!;
  inputText(code, "you");
  await frame();
  await click(button(pressLabel("return"), card(name)));
  await until("The account did not become ready", () => !card(name).querySelector("[data-step]") && card(name).textContent.includes("you@example.org"));
}

// Everything added comes through one folder. What holds a plugin offers it, and what holds none asks before native code is installed.
async function extensions() {
  const native = (name: string) => named("native/" + name), toggle = (root: HTMLElement) => root.querySelector<HTMLInputElement>("[role=switch]")!;
  if (!main().textContent!.includes(ui("plugins.changed"))) throw Error("A plugin whose files changed does not say so");
  await click(toggle(named("plugin/tidy")));
  await saved(() => named("plugin/tidy"));
  if (toggle(named("plugin/tidy")).checked) throw Error("The plugin stayed on in this scope");
  await click(toggle(native("Echo")));
  await frame();
  if (toggle(native("Echo")).checked || !main().textContent!.includes(ui("extensions.restart")))
    throw Error("An extension turned off does not say the change waits for the next start");
  await click(button(ui("extensions.watch"), native("Journal")));
  if (!named("extension/Journal")?.textContent!.includes("act.plant@1")) throw Error("The way to what a service does now is lost");
  await click(button(ui("extensions.openDisplay"), named("extension/Journal")));
  await until("See the panel did not lead to the page that has it", () => !named("extension/Journal"));
  await click(button(ui("goBack")));
  await until("Going back lost the extension", () => named("extension/Journal"));
  await click(main().querySelector<HTMLElement>("[role=radiogroup] input")!);
  await click(button(ui("extensions.add"), main()));
  await frame();
  await click(button(ui("plugins.install"), named("adding")));
  await frame();
  if (!named("plugin/press")) throw Error("The installed plugin is not on the list");
}

async function roles() {
  const brief = () => setting("roles.builder.instructions");
  if (!brief()) await click(button("builder", named("role/builder")));
  await click(button(ui("settings.edit"), brief()));
  const text = draftOf()?.querySelector("textarea");
  if (!text?.value.includes("brief.\nRead the garden's")) throw Error("Instructions did not open beside their setting as the text they are");
  if (document.activeElement !== text) throw Error("The editor did not take focus");
  inputText(text, text.value + "\n先读一遍旧笔记。");
  await frame();
  await click(setting("roles.builder.reviseOnce").querySelector<HTMLElement>("[role=switch]")!);
  await saved(() => setting("roles.builder.reviseOnce"));
  await section("general");
  await click(button(ui("settings.continue"), main()));
  if (!draftOf()?.querySelector("textarea")?.value.endsWith("旧笔记。")) throw Error("Another section or another setting's save lost the words being typed");
  await click(button(ui("save"), draftOf()));
  await saved(brief);
  if (draftOf() || !brief().textContent.includes("先读一遍旧笔记。")) throw Error("The saved instructions are not shown");
  if (document.activeElement !== brief()) throw Error("Focus did not return to the setting");
}

// A picture of any shape is chosen, framed, seen before it is saved, and taken away again with the words left as they were.
async function portrait() {
  const card = () => named("companion/wren"), row = () => setting("companions.wren"), faces = () => [...card().querySelectorAll("img")].map(face => face.src);
  const before = faces()[0], words = draftOf().querySelector("textarea")!.value;
  if (!before || faces().some(face => face !== before)) throw Error("The picture they have is not shown");
  const sheet = new OffscreenCanvas(900, 500), pen = sheet.getContext("2d")!;
  pen.fillStyle = "teal";
  pen.fillRect(0, 0, 900, 500);
  const chosen = new DataTransfer(), input = draftOf().querySelector<HTMLInputElement>("input[type=file]")!;
  chosen.items.add(new File([await sheet.convertToBlob()], "teal.png", { type: "image/png" }));
  input.files = chosen.files;
  input.dispatchEvent(new Event("change", { bubbles: true }));
  const dialog = () => document.querySelector<HTMLElement>("[role=dialog]:not([data-pane])")!;
  await until("The picture was not put up to be framed", () => dialog()?.querySelector("img[data-ready]"));
  if (faces()[0] !== before) throw Error("A picture was taken before the person took it");
  await click(button(ui("companions.picture.use"), dialog()));
  await until("The new picture is not shown before Save", () => faces().length === 2 && faces().every(face => face !== before && face.startsWith("data:image/webp;base64,")));
  const shown = new Image();
  shown.src = faces()[0]!;
  await shown.decode();
  if (shown.naturalWidth !== shown.naturalHeight || shown.naturalWidth > 500) throw Error(`The kept picture is ${shown.naturalWidth} by ${shown.naturalHeight}`);
  await click(button(ui("save"), draftOf()));
  await saved(row);
  if (faces()[0] !== shown.src || !row().textContent.includes(words.split("\n")[0]!)) throw Error("The saved picture or the words beside it are lost");
  const face = () => card().querySelector("img")!;
  await click(face());
  if (faces().length !== 1) throw Error("Choosing the picture did not fold the card");
  await click(face());
  if (faces().length !== 2) throw Error("Choosing the picture did not open the card");
  await click(button(ui("settings.edit"), row()));
  await click(button(ui("companions.picture.remove"), draftOf()));
  await click(button(ui("save"), draftOf()));
  await until("The removed picture is still there", () => !draftOf() && !faces().length);
  if (!row().textContent.includes(words.split("\n")[0]!)) throw Error("The words went with the picture");
}

// From the card of a companion alone: a project more, what they do there, a room that goes by its workspace again, and out of one place.
async function posted() {
  const post = (scope: string) => main().querySelector<HTMLElement>(`[data-command="post/${CSS.escape(scope)}"]`)!, press = (words: string, at: HTMLElement) => click(button(words, at));
  const assign = () => [...named("posts").querySelectorAll<HTMLElement>("button")].find(field => field.ariaLabel?.startsWith(ui("regulars.assign")))!;
  await choose(assign(), "field");
  await until("The new place is not listed", () => post("workspaces/field"));
  await press(ui("regulars.for"), post("workspaces/field"));
  inputText(draftOf().querySelector("input")!, "Counts the seeds");
  await frame();
  await click(button(ui("save"), draftOf()));
  await until("What they do there was not kept", () => !draftOf() && post("workspaces/field").textContent.includes("Counts the seeds"));
  await press(ui("regulars.follow", { workspace: "garden" }), post("rooms/garden/Planning"));
  await until("The room does not go by its workspace again", () => !post("rooms/garden/Planning"));
  await press(ui("regulars.leave"), post("repositories/orchard"));
  if (!post("repositories/orchard").textContent.includes(ui("regulars.leaving", { name: "Wren", place: "orchard" }))) throw Error("Nothing says what taking them out changes");
  await press(ui("regulars.leave"), post("repositories/orchard"));
  await until("They are still at the place they were taken out of", () => !post("repositories/orchard"));
  if (!post("workspaces/garden") || !post("workspaces/field")) throw Error("Another post went along");
}

// One more colleague, at a project nobody has opened, saved with the permission. Then one press takes the permission back and the colleagues stay.
async function assigned() {
  const team = () => setting("roles.builder.delegates"), may = () => setting("roles.builder.doors.split");
  pressed(ui("permissions.allow"), draftOf());
  await click(button(ui("roles.addDelegate"), draftOf()));
  if (!refused()) throw Error("A colleague without a role could be saved");
  await click([...draftOf().querySelectorAll<HTMLElement>("[data-command=choose-role]")].at(-1)!);
  await click([...document.querySelectorAll<HTMLElement>("[role=dialog] .du-prompt-seat-open")].find(seat => seat.textContent.includes("lead"))!);
  await click([...draftOf().querySelectorAll("button")].filter(place => place.ariaLabel?.startsWith(ui("roles.place"))).at(-1)!);
  await until("Nothing to name a new project in", () => document.activeElement instanceof HTMLInputElement);
  inputText(document.activeElement as HTMLInputElement, "pond");
  await frame();
  await click([...document.querySelectorAll<HTMLElement>("[role=option]")].find(option => option.textContent.includes(ui("where.new", { name: "pond" })))!);
  await click(button(ui("save"), draftOf()));
  await saved(team);
  for (const words of ["reviewer", "field", "lead", "pond"]) if (!team().textContent.includes(words)) throw Error("Not saved among the colleagues: " + words);
  pressed(ui("permissions.allow"), may());
  await click(button(ui("permissions.refused"), may()));
  await saved(may);
  pressed(ui("permissions.refused"), may());
  if (!may().textContent.includes(ui("roles.handing.refused")) || !team().textContent.includes("pond")) throw Error("Taking the permission back is not told, or took the colleagues along");
  // A reset says what it takes and can be left again, so no editor is held by a question nobody sees.
  const reset = () => click(button(ui("settings.reset"), team()));
  await reset();
  if (!team().contains(draftOf())) throw Error("The reset asks nothing beside its setting");
  await click(button(ui("press.cancel"), draftOf()));
  if (draftOf() || button(ui("settings.edit"), setting("roles.builder.instructions")).ariaDisabled === "true") throw Error("A reset that was left still holds the page");
  await reset();
  await click(button(ui("save"), draftOf()));
  await until("The colleagues were not reset", () => !draftOf() && !team().textContent.includes("pond"));
  pressed(ui("permissions.refused"), may());
}

async function cast() {
  const primary = ui("roles.primary");
  for (const account of ["day", "night"]) {
    if (account === "night") await choose(choice(ui("account"), primary), account);
    if (refused()) throw Error("A complete cast could not be saved on " + account);
    for (const group of [primary, ui("roles.fallback", { number: "2" })]) {
      const model = await click(choice(ui("model"), group)), chosen = document.querySelector("[role=option][aria-selected=true]");
      if (!model.textContent.includes("Summer") || (chosen?.ariaDisabled === "true") !== (account === "day"))
        throw Error(group + " lost the saved model or used the wrong catalogue for " + account);
      await key("Escape");
      if (!draftOf()) throw Error("Closing a list put the whole draft away");
    }
  }
  const fallback = ui("roles.fallback", { number: "2" });
  await click(choice(ui("model"), fallback).parentElement!.querySelector<HTMLElement>("button[tabindex='-1']")!);
  if (!refused()) throw Error("An incomplete fallback could be saved");
  await click(choice(ui("model"), fallback));
  await settle("Spring");
  if (refused()) throw Error("A complete fallback could not be saved");
}

// The catalogue of models. A press on a row only marks it; Enter, a second press or the button takes it.
const models = () => document.querySelector<HTMLElement>(".du-prompt-catalogue")!, finder = () => models().querySelector<HTMLInputElement>("input")!;
const marked = () => models().querySelector<HTMLElement>("[role=option][aria-selected=true]");
const told = () => models().querySelector<HTMLElement>(".du-prompt-model-said")!.textContent;
const sees = (what: string, met: unknown) => { if (!met) throw Error(what + ": " + (models() ? `${marked()?.textContent} | ${told()}` : "closed")); };
const offered = (name: string) => [...models().querySelectorAll<HTMLElement>("[role=option]")].find(row => row.querySelector(".du-prompt-model-name")!.textContent === name)!;
export async function look(text: string) {
  inputText(finder(), text);
  await frame();
}
async function settle(name: string) {
  await click(offered(name));
  await click([...models().querySelectorAll<HTMLElement>("footer button")].at(-1)!);
  await until("The catalogue stayed after " + name, () => !models());
}

/// The levels of effort that are offered for the marked model.
const levels = () => [...models().querySelectorAll<HTMLElement>(".du-prompt-effort [role=radio]")].map(level => level.textContent);
const usual = () => lang === "en" ? "Default" : "默认";
/// Ctrl with Up or Down, as many times as asked, from wherever the focus is.
async function step(key: "ArrowUp" | "ArrowDown", times = 1) {
  for (; times > 0; times--) document.activeElement!.dispatchEvent(new KeyboardEvent("keydown", { key, ctrlKey: true, bubbles: true, cancelable: true })), await frame();
}
export const adjust = () => models().querySelector<HTMLElement>(".du-prompt-model-adjust")!;
/// Turns to what can be set for the marked model, which a narrow window has on a page of its own, and comes back to the list.
async function beside(act: () => unknown) {
  const paged = !!adjust()?.getClientRects().length;
  if (paged) await click(adjust());
  await act();
  if (paged) await key("Escape"); else finder().focus();
}
async function onAccount(name: string) {
  await click(models().querySelector<HTMLElement>("[data-accounts]")!);
  await click([...models().querySelectorAll<HTMLElement>(".du-prompt-accounts [role=radio]")].find(one => one.querySelector(".du-prompt-account-name > span")!.textContent.startsWith(name))!);
}

async function catalogue() {
  const chip = document.querySelector<HTMLElement>("main .du-prompt-chip")!, run = () => JSON.parse(document.querySelector("[data-kit=run]")!.textContent) as Record<string, string>, first = JSON.stringify(run());
  const open = async () => { chip.focus(); await click(chip); }, narrow = innerWidth < 600;
  sees("It did not open on the model in use, ready to type", document.activeElement === finder() && marked()?.textContent.includes("Summer 5.1"));
  sees("Not every model is listed", models().querySelectorAll("[role=option]").length === 355);
  await look("orchard winter5");
  sees("Spaces and points decide what is found", marked()?.textContent.includes("Winter 5.1") && told().startsWith("Winter 5.1"));
  await look("");
  sees("Clearing the search forgot the choice", told().startsWith("Summer 5.1") && told().includes("Max"));
  await key("ArrowUp");
  const box = models().querySelector("[role=listbox]")!.getBoundingClientRect(), row = marked()!.getBoundingClientRect();
  sees("The marked row is out of sight", row.top >= box.top && row.bottom <= box.bottom + 1 && box.height > 150);
  const list = models().querySelector<HTMLElement>("[role=listbox]")!;
  list.scrollTop += row.bottom - box.bottom;
  list.style.maxHeight = "112px";
  await until("Shrinking the window hid the chosen model", () => {
    const view = list.getBoundingClientRect(), item = marked()!.getBoundingClientRect();
    return view.height <= 113 && item.top >= view.top && item.bottom <= view.bottom + 1;
  });
  list.style.removeProperty("max-height");
  await look("orchard spring 5.1");
  sees("An effort the model lacks was not lowered in sight", told().includes("Medium"));
  await look("orchard winter 5.1");
  sees("A model without effort shows one", !told().includes("Medium") && !told().includes("Max"));
  await look("orchard river 5.1");
  sees("The effort asked for was lost on the way", told().includes("Max"));
  const account = lang === "en" ? "Work" : "工作";
  sees("The account in use is not named", told().includes(account));
  await look("meadow river 5.1");
  sees("An account went along to another maker", !told().includes(account));
  await look("orchard river 5.1");
  sees("The account asked for was lost on the way", told().includes(account));
  await look("meadow river 5.1");
  sees("An effort went along to another maker", !told().includes("Max"));
  await look("brook river 5.1");
  await beside(async () => {
    const written = models().querySelector<HTMLInputElement>(".du-prompt-effort input");
    sees("Levels nobody reported cannot be written", written && !levels().length && !told().includes("Max"));
    inputText(written!, "deep");
    await frame();
    sees("The written level is not told", told().includes("deep"));
  });
  await look("orchard river 5.1");
  await beside(async () => {
    sees("A model's own levels are not all in sight", levels().join() === [usual(), "Low", "Medium", "High", "Max"].join() && told().includes("Max"));
    await onAccount(lang === "en" ? "Lab" : "实验");
    sees("Another account of the maker kept what only the first can do", levels().join() === [usual(), "Low", "Medium"].join() && told().includes("Medium") && models().textContent.includes("128k"));
    await onAccount(account);
    sees("Going back to the account lost the effort asked for", told().includes("Max") && told().includes(account));
  });
  await step("ArrowDown", 2);
  sees("The keys did not lower the effort", told().includes("Medium"));
  await step("ArrowUp", 5);
  sees("The keys did not stop at the deepest level", told().includes("Max"));
  if (narrow) {
    await click(models().querySelector<HTMLElement>(".du-prompt-model-adjust")!);
    sees("The settings of a model have no page of their own", !finder().getClientRects().length && document.activeElement?.matches("[data-back]"));
    await key("Escape");
    sees("Going back closed the catalogue", models() && document.activeElement === finder());
  } else {
    sees("The settings are not beside the list", models().querySelector(".du-prompt-model-side .du-prompt-effort")?.getClientRects().length);
    await click(models().querySelector<HTMLElement>("[data-accounts]")!);
    sees("The accounts did not open in their column", document.activeElement?.matches("[data-back]") && models().querySelector("[role=option]"));
    await key("Escape");
    sees("Leaving the accounts did not lead back to where they opened", document.activeElement?.matches("[data-accounts]"));
    finder().focus();
  }
  await key("Escape");
  sees("The first Escape did more than clear the search", models() && !finder().value);
  await key("Escape");
  await until("Escape did not close it", () => !models());
  if (JSON.stringify(run()) !== first || document.activeElement !== chip) throw Error("Leaving changed the choice or lost the focus");
  await open();
  await click(models().querySelector<HTMLElement>("[data-maker=Meadow]")!);
  sees("Looking at a maker chose something", told().startsWith("Summer 5.1") && models().querySelectorAll("[role=option]").length === 64);
  await look("harbor");
  sees("Another maker was found inside this one", !marked());
  await click(models().querySelector<HTMLElement>(".du-prompt-model-wider")!);
  sees("The search did not widen", marked()?.textContent.includes("Harbor"));
  await look("orchard spring 5.1");
  await key("Enter");
  await until("Enter did not take it", () => !models());
  if (JSON.stringify(run()) !== JSON.stringify({ model: "orchard/spring-5.1", account: "work", effort: "medium" }) && (run().effort !== "medium" || run().account !== "work")) throw Error("Took " + JSON.stringify(run()));
  await open();
  await look("prairie spring 5.1");
  await key("Enter");
  sees("A model nobody can use was taken", models() && run().model === "orchard/spring-5.1");
  await key("Escape");
}

// In a role's cast: the same maker keeps the account and the effort, another one brings itself along, and a name nobody reported can be written. The effort is a list
// where its levels are known, words where they are not, and says so where there is none.
async function castAnew() {
  const primary = ui("roles.primary"), field = () => choice(ui("model"), primary);
  const effort = () => [...draftOf().querySelectorAll<HTMLElement>(".du-forms-field")].find(one => one.querySelector(".du-forms-label")?.textContent === ui("effort"))!;
  const drafted = () => ({ provider: choice(ui("roles.provider"), primary).textContent, account: choice(ui("account"), primary).textContent,
    effort: effort().querySelector("input")?.value ?? effort().querySelector("button")!.textContent, model: field().textContent });
  await look("meadow day autumn 4.2");
  await key("Enter");
  await until("The model was not taken", () => field().textContent.includes("Autumn 4.2"));
  if (drafted().effort !== "high" || !drafted().account.startsWith("day")) throw Error("The same maker lost its account or effort: " + JSON.stringify(drafted()));
  await choose(choice(ui("effort"), primary), "max");
  await choose(choice(ui("account"), primary), "night");
  if (drafted().effort !== "max" || !effort().querySelector(".du-forms-note[data-tone=warning]")?.textContent.includes("max")) throw Error("Nothing says that the other account has no such level: " + effort().textContent);
  await choose(choice(ui("account"), primary), "day");
  if (effort().querySelector("[data-tone=warning]")) throw Error("The level is still in doubt on the account that has it");
  await click(field());
  await look("grove summer");
  sees("Nothing says what another maker changes", told().includes(ui("roles.elsewhere", { provider: "Grove" })));
  await key("Enter");
  await until("The maker did not come along", () => drafted().provider.includes("Grove"));
  if (!drafted().effort.startsWith(usual()) || !drafted().effort.includes("medium") || drafted().account.startsWith("day")) throw Error("Another maker kept what was not its own: " + JSON.stringify(drafted()));
  await click(field());
  await look("grove autumn 5.1");
  await step("ArrowUp", 4);
  await key("Enter");
  await until("The effort was not taken with the model", () => field().textContent.includes("Autumn 5.1") && drafted().effort === "xhigh");
  await click(field());
  await look("harbor river 5.1");
  await key("Enter");
  await until("A model without levels still takes one", () => drafted().provider.includes("Harbor") && (effort().querySelector("button") as HTMLButtonElement | null)?.disabled);
  await click(field());
  await look("Heather 9 Preview");
  sees("A name of one's own is not offered where the maker reported nothing", models().querySelectorAll("[role=option]").length === 1 && marked()?.textContent.includes("Heath"));
  await key("Enter");
  await until("The written name was not taken", () => drafted().provider.includes("Heath") && field().textContent.includes("Heather 9 Preview"));
  if (!effort().querySelector("input")) throw Error("The effort of a model nobody told of cannot be written");
  field().focus();
  await key("s");
  sees("A letter on the field did not start the search", finder().value === "s" && document.activeElement === finder());
  await look("lantern river 5.1");
  marked()!.dispatchEvent(new MouseEvent("dblclick", { bubbles: true, cancelable: true }));
  await until("A second press did not take it", () => drafted().provider.includes("Lantern") && field().textContent.includes("River 5.1"));
  await click(field());
  await key("Escape");
  if (!draftOf() || !field().textContent.includes("River 5.1")) throw Error("Closing the catalogue put the draft away");
  field().focus();
  await key("Delete");
  if (models() || field().textContent.includes("River 5.1") || !drafted().provider.includes("Lantern")) throw Error("Delete did not empty the model alone: " + JSON.stringify(drafted()));
}

async function direction() {
  const chip = () => [...document.querySelectorAll<HTMLElement>("main .du-prompt-chip[aria-haspopup=dialog]")].at(-1)!;
  await look("grove summer 5.1");
  await step("ArrowUp", 3);
  await key("Enter");
  await until("The new direction kept its model", () => chip().textContent.includes("Summer 5.1") && chip().ariaLabel?.includes("Summer 5.1") && chip().textContent.includes("high"));
  if (!box().textContent.includes("Try the shorter calendar.")) throw Error("The words went with the model");
  if (document.activeElement !== chip()) throw Error("The focus did not come back to the model");
  await click(chip());
  await look("meadow autumn 4.2");
  await beside(async () => {
    sees("What only one account can do is offered for all of them", !levels().includes("max") && !told().includes("high") && models().textContent.includes("200k"));
    await onAccount("day");
    sees("The account chosen does not tell what it can do", levels().includes("max") && models().textContent.includes("1,000,000"));
  });
  await step("ArrowUp", 5);
  await key("Enter");
  await until("The account and the effort were not taken together", () => ["Autumn 4.2", "max", "day"].every(word => chip().textContent.includes(word)));
  const before = chip().textContent;
  await click(chip());
  await look("orchard summer 5.1");
  await step("ArrowUp");
  await key("Escape");
  await key("Escape");
  await until("Escape did not close it", () => !models());
  if (chip().textContent !== before) throw Error("Only looking changed the new direction: " + chip().textContent);
}

// A model changed where the conversation stands: the two chips under the words, the list each opens, and what stands over the words meanwhile.
const chipOf = (part: "model" | "effort") => document.querySelector<HTMLElement>(`.du-prompt-run-switch [data-part=${part}]`)!;
const ladder = () => document.querySelector<HTMLElement>(".du-prompt-layer [role=listbox]"), marks = () => ladder()?.querySelector("[data-active=true]")?.textContent ?? "";
const waits = () => dock().querySelector<HTMLElement>(".du-prompt-notice[data-tone=accent]"), picks = () => sample.sent.filter(({ verb }) => verb === "move");
const says = (what: string, met: unknown) => { if (!met) throw Error(`${what}: ${chipOf("model")?.textContent} | ${chipOf("effort")?.textContent} | ${waits()?.textContent ?? "nothing waits"} | ${picks().length}`); };
async function deepen(to: string) {
  if (!ladder()) await click(chipOf("effort"));
  await key("Home");
  for (let i = 0; i < 12 && !marks().startsWith(to); i++) await key("ArrowDown");
  says("The level is not in the list: " + to, marks().startsWith(to));
}
const atRest = (model: string, effort: string) => until(`Not at work with ${model} at ${effort}`, () => chipOf("model").textContent === model && chipOf("effort").textContent === effort && !waits());

async function change() {
  says("The list did not take the keyboard", ladder()?.contains(document.activeElement) && marks().startsWith("medium"));
  await key("ArrowDown");
  says("Looking at a level took it", marks().startsWith("high") && chipOf("effort").textContent === "medium" && !picks().length);
  await key("Escape");
  says("Escape did not lead back to the level", !ladder() && document.activeElement === chipOf("effort"));
  await write("And the sign at the gate?");
  await deepen("high");
  await key("Enter");
  says("The person cannot go on writing", document.activeElement === box());
  await atRest("Summer 5.1", "high");
  says("The words were lost", words() === "And the sign at the gate?" && picks().length === 1);
  await until("The record does not tell the two levels apart", () => /medium.*high/s.test(document.querySelector("main .du-conversation-flow, main [role=log], main")!.textContent));
  // The list of models, from the keyboard and back.
  chipOf("model").focus();
  await key("ArrowUp");
  sees("It does not open on the one at work", models() && marked()?.textContent.includes("Summer 5.1"));
  await look("grove autumn 5.1");
  await key("Escape");
  if (models()) await key("Escape");
  await until("Escape did not close the list", () => !models());
  says("Leaving it changed something", picks().length === 1 && document.activeElement === chipOf("model"));
  await click(chipOf("model"));
  await look("meadow autumn 5.1");
  await beside(() => onAccount("night"));
  await key("Enter");
  await until("The list stayed", () => !models());
  says("The person cannot go on writing", document.activeElement === box());
  // Another maker starts from its own default, which goes out as nothing.
  await atRest("Autumn 5.1", usual());
  const { payload } = picks().at(-1)!;
  says("The account did not go along: " + JSON.stringify(payload), JSON.stringify(payload) === JSON.stringify({ provider: "Meadow", model: "Autumn 5.1", account: "night" }));
  says("The words were lost", words() === "And the sign at the gate?");
  // The role's order is one step on, and back.
  await click(chipOf("model"));
  if (adjust().getClientRects().length) await click(adjust());
  await click(button(ui("choose.order"), models()));
  const window = () => document.querySelector<HTMLElement>("[role=dialog]:not([data-pane])");
  says("The order is not a step on", !models() && window()?.textContent.includes(ui("relay.way.pick")));
  await click(button(ui("relay.way.pick"), window()!));
  sees("The list is not a step back", models());
  await key("Escape");
  const line = chipOf("model").closest(".du-prompt-foot")!.getBoundingClientRect(), chips = [chipOf("model"), chipOf("effort")].map(chip => chip.getBoundingClientRect());
  says("The line under the words leaves the page", chips.every(({ left, right }) => left >= line.left && right <= line.right + 1));
}

async function awaited() {
  says("Nothing says what comes and when", waits()?.textContent.includes("Autumn 5.1 · high") && waits()!.textContent.includes("Summer 5.1") && !picks().length);
  await click(button(pressLabel("cancel"), waits()!));
  says("It cannot be taken back", !waits() && chipOf("model").textContent === "Summer 5.1");
  await write("Then the date.");
  await deepen("low");
  await key("Enter");
  says("A level alone does not wait", waits()?.textContent.includes(ui("tune.after.turn", { to: "low" })) && waits()!.textContent.includes(ui("tune.until", { from: "medium" })) && chipOf("model").dataset.tone === "neutral" && chipOf("effort").dataset.tone === "accent" && !picks().length);
  await click(button(ui("tune.now"), waits()!));
  await atRest("Summer 5.1", "low");
  says("It was not asked once", picks().length === 1 && words() === "Then the date.");
}

async function stays() {
  const told = () => dock().querySelector<HTMLElement>(".du-prompt-notice[data-tone=warning]");
  await until("Nothing says why", () => told()?.textContent.includes("the sign-in has expired"));
  await write("Shorter, please.");
  await click(told()!.querySelector<HTMLElement>(".du-prompt-notice-close")!);
  says("What was read stays", !told());
  await deepen("high");
  await key("Enter");
  await until("The second refusal was not told", () => told());
  await atRest("Summer 5.1", "medium");
  says("The words were lost", words() === "Shorter, please.");
}

async function unnamed() {
  await click(chipOf("effort"));
  const field = document.querySelector<HTMLInputElement>(".du-prompt-layer input")!;
  says("A level cannot be written", field && document.activeElement === field);
  inputText(field, "deep");
  await frame();
  says("A level half written was taken", !picks().length);
  await key("Enter");
  await atRest("Heath", "deep");
  await click(chipOf("model"));
  sees("The program at work is not in the list", offered("Heath")?.textContent.includes(lang === "en" ? "In use" : "正在用"));
  await settle("Autumn 5.1");
  await until("Another maker could not take over", () => chipOf("model").textContent === "Autumn 5.1");
}

// After two changes of the effort: each is one line, the control tells what really ran, and the next change starts from what is known here.
async function retuned() {
  const cards = () => document.querySelectorAll("main .du-conversation-handoff-line[data-relay], main [data-relay]").length, before = cards();
  says("The control does not say what really ran", chipOf("effort").dataset.tone === "warning" && chipOf("effort").ariaLabel?.includes("medium"));
  await click(chipOf("effort"));
  const layer = document.querySelector<HTMLElement>(".du-prompt-layer")!;
  says("The list does not say what a change came to: " + layer.textContent, layer.textContent.includes(ui("tune.last.read")) && layer.textContent.includes(ui("tune.ran", { effort: "medium" })));
  await key("Escape");
  box().focus();
  box().dispatchEvent(new KeyboardEvent("keydown", { key: "M", ctrlKey: true, shiftKey: true, bubbles: true, cancelable: true }));
  await until("The keyboard did not open the list", () => models());
  await look("meadow autumn 5.1 low");
  sees("A level after the name was not taken along", marked()?.textContent.includes("Autumn 5.1") && told().includes("low") && told().includes(ui("choose.keeps")));
  await step("ArrowUp");
  sees("The level that was written holds against the hand", told().includes("medium") && !told().includes(" · low"));
  await key("Enter");
  await until("The list stayed", () => !models());
  await atRest("Autumn 5.1", "medium");
  says("It was not asked for as it was picked", JSON.stringify(picks().at(-1)!.payload) === JSON.stringify({ provider: "Meadow", model: "Autumn 5.1", effort: "medium" }));
  await until("Another model is no hand-over: " + before, () => cards() > before);
}

async function queued() {
  says("Nothing says that the queue goes first", waits()?.textContent.includes(ui("tune.after.queue", { to: "high" })) && !waits()!.textContent.includes(ui("tune.now")));
  await click(button(pressLabel("cancel"), waits()!));
  says("It cannot be taken back", !waits() && chipOf("effort").textContent === "medium" && !picks().length);
}

// Several in one chat: the one spoken to has their own controls, and everyone's model is one press away.
async function each() {
  const people = () => document.querySelector<HTMLElement>(".du-prompt-run-switch [data-part=people]")!, rows = () => [...document.querySelectorAll<HTMLElement>(".du-prompt-layer [role=option]")];
  says("The one spoken to has no controls", chipOf("model")?.textContent === "Summer 5.1" && chipOf("effort").textContent === "medium");
  await click(people());
  says("Not everyone is there: " + rows().map(row => row.textContent), ["Wren", "Moss", "Fern"].every((name, i) => rows()[i]?.textContent.includes(name)) && rows()[1]!.textContent.includes("Autumn 5.1 · high"));
  await click(rows()[1]!);
  await until("The list is not about the one that was pressed", () => models()?.textContent.includes(ui("choose.title", { who: "Moss" })) && marked()?.textContent.includes("Autumn 5.1"));
  await key("Escape");
  await until("Escape did not close the list", () => !models());
  await click(document.querySelector<HTMLElement>(".du-prompt-to .du-prompt-person > button")!);
  await until("With everyone spoken to one model still stands for all", () => !chipOf("model") && people().textContent.includes(ui("choose.several", { number: "3" })));
  await click(people());
  await click(rows()[2]!);
  await until("The list did not open for the third", () => models());
  await look("orchard summer 5.1 high");
  await key("Enter");
  await until("Nothing says whose change waits", () => waits()?.textContent.startsWith("Fern · " + ui("tune.after.turn", { to: "high" })));
}

// Whoever could not join is named with the reason, and the words that wait are for them alone. Once those have gone nothing is left to say, and
// the next ones are for everyone.
async function asksAgain() {
  const told = () => [...document.querySelectorAll<HTMLElement>(".du-prompt-notice")].find(item => item.textContent.includes(ui("chat.absent", { who: "Moss" })));
  const to = () => document.querySelector<HTMLElement>(".du-prompt-to")?.textContent ?? "";
  if (!told()?.textContent.includes("is not there")) throw Error("Nothing says who is missing and why");
  if (lang === "en" && !/\b1 line\b/.test(dock().textContent)) throw Error("The attachment should show one line");
  if (!to().includes("Moss") || to().includes("Wren") || !words() || !dock().textContent.includes("去年开放日.txt"))
    throw Error("The opening or its attachment is missing or addressed to " + to());
  await click([...dock().querySelectorAll<HTMLElement>(".du-prompt-send")].at(-1)!);
  await until("The words or the old answer stayed after they were sent again", () => !told() && !words());
  await until("The next words are not for everyone: " + to(), () => to().includes(ui("chat.everyone")));
}

async function unread() {
  const read = () => sample.sent.filter(({ row, verb }) => row === "accounts" && verb === "inspect").length;
  says("It does not say that it is reading", ladder()?.ariaBusy === "true" && marks().startsWith("medium") && read() === 1);
  sample.listed();
  await until("The levels did not come", () => ladder()?.querySelectorAll("[role=option]").length === 5);
  await frame();
  says("The mark moved off the level at work", marks().startsWith("medium") && ladder()!.contains(document.activeElement));
  await key("Escape");
  await click(chipOf("model"));
  sees("The list is not read by now", marked()?.textContent.includes("Summer 5.1") && read() === 1);
}

// Both open on what can be set for the marked model, in a narrow window on the page of its own.
const shown = () => models().querySelector<HTMLElement>(".du-prompt-model-side")!.textContent;
async function apart() {
  const names = levels().join();
  sees("Nothing says that the accounts differ", names === [usual(), "low", "medium", "high"].join() && shown().includes("200,000"));
  await onAccount("day");
  sees("The account does not show its own", levels().length === 6 && shown().includes("1,000,000"));
  await onAccount(lang === "en" ? "Automatic" : "自动选择");
  sees("Automatic promises more than every account can do", levels().join() === names);
}
async function untold() {
  sees("Levels were made up", !levels().length && !!models().querySelector(".du-prompt-effort input"));
  inputText(models().querySelector<HTMLInputElement>(".du-prompt-effort input")!, "deep");
  await frame();
  await key("Enter", false, false, models().querySelector(".du-prompt-effort input")!);
  await until("Enter in the field did not take the model with its level", () => !models());
  if (![...document.querySelectorAll("main .du-prompt-chip")].some(chip => chip.textContent.includes("River 5.1") && chip.textContent.includes("deep"))) throw Error("The written level did not go along");
}

// One press sets an action. What an outside rule still refuses is said beside it.
async function permissions() {
  const publish = () => setting("roles.builder.doors.publish");
  await click(main().querySelector<HTMLElement>("[data-command=choose-role]")!);
  const field = directory()!.querySelector("input")!;
  inputText(field, "Meadow builder");
  await frame();
  if (!seat("builder") || directory()!.querySelectorAll(".du-prompt-seat").length !== 1) throw Error("A provider and a role did not narrow the list");
  await key("Escape", false, false, directory()!.querySelector<HTMLElement>("button")!);
  await until("Leaving the role list did not restore the permissions", () => !directory());
  const outside = main().querySelector("[data-row=constraint]")!;
  if (outside.querySelector("button, select, input") || !outside.textContent?.includes("/work/limits.json"))
    throw Error("Outside constraint lost its source or offered edits");
  if (publish().getBoundingClientRect().bottom > innerHeight) throw Error("The first action is below the first screen");
  pressed(ui("permissions.ask"), publish());
  await click(button(ui("permissions.allow"), publish()));
  await saved(publish);
  pressed(ui("permissions.allow"), publish());
  if (!publish().textContent.includes(ui("permissions.effect", { verdict: ui("permissions.refused") }))
    || !publish().textContent.includes("/work/limits.json")) throw Error("The gate's own verdict is not beside the choice");
}

async function grants() {
  const publish = () => setting("roles.builder.doors.publish");
  await click(button(ui("permissions.revoke"), publish()));
  await saved(publish);
  button(ui("permissions.grant"), publish());
  const run = () => setting("roles.builder.doors.run");
  if (run()) throw Error("An action nobody approved is among the approvals");
  await choose(choice(ui("permissions.grant")), actionName("run", "act.own.run@1"));
  if (!run()?.textContent.includes("act.own.run@1")) throw Error("Granting did not name what it covers");
  await click(button(ui("permissions.confirm"), run()));
  await until("The confirmed grant was not kept", () => run().textContent.includes(ui("permissions.revoke")));
}

async function conflict() {
  if (!draftOf().textContent.includes("秋天") || !refused()) throw Error("The newer value is not beside the draft");
  await click(button(ui("settings.keep"), draftOf()));
  await click(button(ui("save"), draftOf()));
  await until("Keeping the change did not save it", () => !draftOf() && main().textContent.includes("夏天"));
}

async function rejected() {
  await click(button(ui("settings.fix")));
  const text = draftOf()?.querySelector("textarea");
  if (!text?.value.includes('"instructions": false')) throw Error("A refused file did not open from its own message");
  inputText(text, text.value.replace("false", '"春天"'));
  await frame();
  await click(button(ui("save"), draftOf()));
  await until("The mended file still reads as refused", () => !main().textContent.includes(ui("settings.fix")));
}

async function accounts() {
  const link = main().querySelector<HTMLAnchorElement>('a[href="https://example.org/login"]');
  if (!link?.closest("[role=status]")?.textContent.includes("ABCD")) throw Error("The sign-in link cannot be pressed beside its code");
  if (/\/\d+m\b|five_hour/.test(main().innerText) || !main().querySelector("[role=meter]")) throw Error("A quota window kept its wire name");
  const night = () => named("account/Meadow/night");
  await click(button(ui("settings.edit"), night()));
  const fields = () => [...draftOf().querySelectorAll("input")].map(input => input.value);
  if (!night().contains(draftOf()) || !fields().includes("night") || fields().includes("day")) throw Error("Editing one account opened another");
  await click(button(pressLabel("folder"), draftOf()));
  await until("The chosen folder did not reach the draft", () => fields().includes("/work/garden"));
  await click(button(ui("save"), draftOf()));
  await saved(night);
}

async function menu() {
  const list = document.querySelector<HTMLElement>("[role=menu]")!, opener = document.querySelector<HTMLElement>("[data-command=accountMenu]")!;
  if (list.scrollHeight > list.clientHeight) throw Error("Six accounts do not fit the menu");
  if (!list.contains(document.activeElement)) throw Error("Menu missed focus");
  await key("Escape");
  if (document.activeElement !== opener || document.querySelector("[role=menu]")) throw Error("Menu did not return focus");
  await openAccountMenu();
  await click(button("night", document.querySelector("[role=menu]")!));
  if (document.activeElement !== named("account/Meadow/night")) throw Error("The menu did not lead to its account");
}

async function history(restarting: boolean) {
  const area = document.querySelector<HTMLElement>(".du-conversation-flow-room")!;
  const above = () => area.querySelector<HTMLElement>(".du-conversation-flow-top button");
  const latest = () => document.querySelector<HTMLElement>(".du-conversation-flow-latest")!;
  const foot = () => Math.abs(area.scrollTop + area.clientHeight - area.scrollHeight) <= 2;
  const last = [...area.querySelectorAll<HTMLElement>("[data-entry] article")].at(-1)!;
  const grow = (pixels: number) => {
    last.style.paddingBottom = pixels + "px";
    return frame();
  };
  if (restarting) {
    const context = dock().querySelector<HTMLElement>("[data-command=context]")!;
    await click(context);
    await until("Context did not load beside the conversation.", () => document.querySelector("#inspector")?.textContent.includes("Check the planting calendar"));
    await click(context);
    button(ui("dismiss")).click();
    await grow(area.clientHeight);
    await until("The reader did not follow the growing entry.", foot);
    // The first press is refused, the second gets no answer, and the third finds a new stream.
    for (const failure of ["refusal", "timeout"]) {
      await until("Earlier cannot be asked for after " + failure, above);
      await click(above()!);
      await until("The " + failure + " was not told where it was asked", () => area.querySelector(".du-conversation-flow-top [role=alert]"));
    }
    await click(above()!);
    await until("Retry lost the longer tail.", () => entry("entry/1"));
    if (document.querySelector('[role="alert"]')) throw Error("The new stream repeated the dismissed loss.");
    return;
  }
  if (area.scrollHeight <= area.clientHeight || !foot()) throw Error("History did not open at the foot.");
  const first = area.querySelector<HTMLElement>("[data-entry]")!;
  area.scrollTop = 0;
  await frame();
  const offset = () => first.getBoundingClientRect().top - area.getBoundingClientRect().top, top = offset();
  // Going up asks for what came before. A reader who is quicker can ask for it by hand.
  if (area.querySelector("[data-entry]") === first) above()?.click();
  await until("Going up did not bring the earlier lines.", () => area.querySelector("[data-entry]") !== first);
  await frame();
  if (Math.abs(offset() - top) > 40) throw Error("Earlier lost the reading position.");
  const old = area.scrollTop;
  await grow(220);
  if (Math.abs(area.scrollTop - old) > 1) throw Error("Pulled to the foot after scrolling away.");
  await click(latest());
  await until("The way down did not reach the foot.", foot);
  await grow(440);
  await until("The reader did not resume following the foot.", foot);
  area.scrollTop = old;
  await frame();
  const place = offset();
  async function visit(name: string) {
    if (!document.querySelector("nav")) await click(button(ui("sidebar")));
    await click(button(name, document.querySelector("[data-pane=start]")!));
  }
  await visit(ui("views.home"));
  await until("Home did not open", () => !document.querySelector("[role=feed]"));
  await visit("Check the planting calendar");
  const back = () => { const row = entry(first.dataset.entry!), room = row?.closest(".du-conversation-flow-room"); return row && room && row.getBoundingClientRect().top - room.getBoundingClientRect().top; };
  await until("Reopening lost the saved reading position", () => { const now = back(); return now !== undefined && now !== null && Math.abs(now - place) <= 8; });
  // A reader in the middle of a step comes back to that very line with the step still open, however much was said meanwhile.
  const room = () => document.querySelector<HTMLElement>(".du-conversation-flow-room")!, stands = () => entry("work")!.getBoundingClientRect().top - room().getBoundingClientRect().top;
  const reads = (id: string, act: string) => { const said = entry(id)?.querySelector(`[data-part="call/${act}/output/0"]`); return !!said?.textContent.includes("March") && !said.closest("[inert]"); };
  const unfold = (id: string) => click(entry(id)!.querySelector<HTMLElement>("[aria-expanded=false]")!);
  await unfold("entry/3");
  await unfold("work");
  await until("The step did not open", () => reads("work", "act"));
  room().scrollTop += stands() + 60;
  await frame();
  const line = stands();
  await visit(ui("views.home"));
  await until("Home did not open again", () => !document.querySelector("[role=feed]"));
  watch.work(90);
  await visit("Check the planting calendar");
  await until("The new lines are not marked", () => document.querySelector(".du-conversation-flow-unread"));
  await until("The line that was being read did not come back with the rest", () => entry("work"));
  await until("Coming back closed the step that was being read", () => reads("work", "act"));
  await until("What was new took the reader from their line", () => Math.abs(stands() - line) <= 2);
  await until("Nothing says how much is new", () => document.querySelector(".du-conversation-flow-latest[data-shown]")?.textContent.includes("91"));
  // One who was at the end comes back to what is new. With all of it in sight they are at the end again, and go along with what comes next.
  await click(document.querySelector<HTMLElement>(".du-conversation-flow-latest")!);
  await visit(ui("views.home"));
  await until("Home did not open a third time", () => !document.querySelector("[role=feed]"));
  watch.work();
  await visit("Check the planting calendar");
  await until("The new work is not in sight", () => entry("going/2"));
  const end = () => room().scrollHeight - room().clientHeight - room().scrollTop <= 2;
  await until("What is new does not end the view", end);
  entry("going/2")!.querySelector("article")!.style.paddingBottom = "220px";
  await frame();
  await until("The reader at the end was left behind", end);
  // The work goes on under a step that is open, and leaves it open.
  await unfold("going/2");
  await until("The step under way did not open", () => reads("going/2", "act/1"));
  watch.change("going/2", { children: ["act/1", "act/2", "act/3", "act/4", "act/5"] });
  await frame();
  if (!entry("going/2")!.textContent.includes("5")) throw Error("The work did not go on.");
  if (!reads("going/2", "act/1")) throw Error("The next step closed the one that was being read.");
}
