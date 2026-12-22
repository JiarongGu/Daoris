import { IpcErrorCodes, ShenoraError } from "@shenora/react";
import { lang, pressLabel, setLanguage, ui } from "../core/translate.ts";
import { impactReads } from "./rows.ts";

// Allow React to commit a scheduled change and the browser to lay it out.
export const frame = () => new Promise<void>(done => requestAnimationFrame(() => requestAnimationFrame(() => done())));

// Run in the browser after saving the still. Capture and its test share this list.
export const checks = {
  "inspect-changes": inspect,
  "inspect-terminal": terminal, machine, usage,
  board, "task-split": split, "task-steer": steer, "task-open": openTask,
  "task-timeline": timeline, "task-proposal": proposal, "task-output": output,
  navigation, settings, "settings-accounts": accounts, "settings-permissions": permissions,
  refused: () => draft(false), ask: () => draft(true),
  history: () => history(false), restart: () => history(true),
};

async function terminal() {
  const pane = () => document.querySelector<HTMLElement>("[data-region=terminal]")!;
  if (pane().querySelector("pre")?.tabIndex !== 0) throw Error("Cannot focus program output");
  const input = pane().querySelector("input")!;
  inputText(input, "April");
  input.focus();
  await key("Enter", true);
  await click(button(ui("inspect.plan")));
  await click(button(ui("inspect.terminal")));
  if (pane().querySelector("input")?.value !== "April") throw Error("Terminal lost input across tabs");
  await click(button(ui("press.stop"), pane()));
  const command = pane().querySelector("input")!;
  inputText(command, "node");
  await frame();
  command.focus();
  await key("Enter");
  await frame();
  if (pane().querySelector("pre")?.textContent !== "ready" || pane().querySelector("input")?.value !== "")
    throw Error("New command inherited earlier output or pending input");
}

const monitor = () => document.querySelector<HTMLElement>("[data-region=monitor]")!;
async function machine() {
  await click(button(ui("press.refresh"), monitor()));
  if (!monitor().textContent.includes("1248") || !monitor().textContent.includes("/work/saved"))
    throw Error("Machine lost programs or saved work");
  await click(document.querySelector<HTMLElement>("[data-command=show-usage]")!);
  if (document.activeElement !== button(ui("usage.title"), monitor()) || !monitor().querySelector("meter"))
    throw Error("Status bar did not focus costs and limits");
}

async function usage() {
  if (monitor().querySelectorAll("[data-row=shared-reset]").length !== 1 || !monitor().querySelector("meter"))
    throw Error("Missing usage or repeated shared reset");
  const shared = monitor().querySelector("[data-row=shared-reset]")!.textContent;
  if (!shared.includes("meadow/300m") || !shared.includes("meadow/10080m") || !monitor().querySelector("[data-row=turn-limit]"))
    throw Error("Missing reset windows or separate turn limit");
  await click(monitor().querySelector("summary")!);
  const text = monitor().querySelector("details")!.innerText;
  if (!text.includes("0.0081") || !text.includes(ui("views.unreported"))) throw Error("Lost reported or missing cost");
}

async function inspect() {
  const draft = document.querySelector<HTMLTextAreaElement>("[data-region=dock] textarea")!;
  const split = document.querySelector<HTMLElement>('[role="separator"]');
  if (split) {
    split.focus();
    const width = split.ariaValueNow;
    await key("ArrowRight");
    if (width === split.ariaValueNow) throw Error("The splitter did not move");
  } else if (!document.querySelector('main[inert]') || !document.querySelector('[role="dialog"]'))
    throw Error("Missing inspection sheet");
  const box = document.querySelector<HTMLInputElement>(".addition input")!;
  await click(box);
  await click(button(ui("inspect.send")));
  if (!draft.value.includes("greenhouse")) throw Error("Sending the selection cleared the draft");
  await click(button(ui("inspect.plan")));
  if (!document.querySelector("#inspector")?.textContent.includes("Update the calendar")) throw Error("Missing plan");
  await key("Escape", true);
  if (!document.querySelector("#inspector")) throw Error("Composition closed the pane");
  await key("Escape");
  if (document.querySelector("#inspector") || document.activeElement !== button(ui("inspect.open")))
    throw Error("Close did not restore focus");
  draft.focus();
  draft.dispatchEvent(new KeyboardEvent("keydown", { key: "e", ctrlKey: true, shiftKey: true, bubbles: true }));
  await frame();
  await frame();
  if (!document.querySelector("#inspector")?.textContent.includes("calendar.md")) throw Error("Did not open the file list");
  await key("Escape");
  if (document.activeElement !== draft) throw Error("Lost the composer");
}

async function timeline() {
  const list = document.querySelector("[data-region=board] details[open] [data-region=timeline]")!;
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

async function proposal() {
  await click(button(ui("tasks.proposal")));
  const writer = document.querySelector<HTMLDetailsElement>('[data-row="task/1.proposal"] details')!;
  if (!writer.open || !writer.contains(document.activeElement)) throw Error("Proposal did not open at the writer");
}

async function output() {
  const task = document.querySelector('[data-row="task/4"]')!;
  const log = task.querySelector("pre")!;
  log.focus();
  if (document.activeElement !== log || !log.textContent.includes("<date>  7.9")) throw Error("Lost the check output");
  if (!task.textContent.includes("package.json:8")) throw Error("Missing Map evidence");
}

async function split() {
  const task = document.querySelector('[data-row="task/2"]')!;
  const targets = [...task.querySelectorAll("button[aria-current]")];
  if (!targets.some(b => b.textContent.includes("(#4)")) || targets.some(b => b.textContent.includes("(#2)")))
    throw Error("The split did not follow the offered wait targets");
  await click(button(ui("tasks.addChild"), task));
  if (task.querySelectorAll("textarea").length !== 3) throw Error("The split lost a child");
  await click(button(ui("roles.remove"), task));
  await click(button(ui("tasks.confirm"), task));
  if (!task.textContent.includes(ui("tasks.cycle")) || task.querySelectorAll("textarea").length !== 2)
    throw Error("The refused split lost the reason or the draft");
}

async function steer() {
  const task = document.querySelector('[data-row="task/2"]')!;
  const words = task.querySelector("textarea")!.value;
  const confirm = () => button(ui("tasks.confirm"), task);
  if (choice(ui("tasks.scope")).value !== "tree" || !task.textContent.includes(ui("tasks.effect.redirect")))
    throw Error("Missing subtree preview");
  await click(confirm());
  if (!task.textContent.includes(ui("tasks.changed")) || !confirm().disabled)
    throw Error("The competing steer did not invalidate the preview");
  await click(button(pressLabel("redirect"), task));
  if (confirm().disabled || task.querySelector("textarea")?.value !== words || choice(ui("tasks.scope")).value !== "tree")
    throw Error("Refreshing the preview lost the re-brief or its scope");
  await click(confirm());
  if (task.querySelector("textarea")) throw Error("The refreshed re-brief was not accepted");
}

async function openTask() {
  const repository = choice(ui("tasks.registered"));
  if (repository.value !== "garden" || !document.querySelector("main")!.textContent.includes("7a1b940"))
    throw Error("Missing registered line or requirements");
  const preview = () => document.querySelector("[data-region=draft-impact]")?.textContent;
  if (!preview()?.includes("garden · seeds")) throw Error("Missing affected repositories before opening a task");
  await click(button(ui("newSession")));
  if (!preview()?.includes("garden · seeds")) throw Error("Missing affected repositories beside Start");
  impactReads.set("Lost read", async () => { throw new ShenoraError({ code: IpcErrorCodes.timeout, message: "timeout" }); });
  await editText(ui("brief"), "Lost read");
  if (!preview()?.includes(ui("views.unavailable")) || preview()?.includes(ui("views.pressTimeout")))
    throw Error("Failed impact read did not show unavailable");
  await click(button(ui("tasks.new")));
  async function hold(brief: string) {
    let answer: ((affected: string[]) => void) | undefined;
    impactReads.set(brief, () => new Promise(resolve => { answer = resolve; }));
    await editText(ui("brief"), brief);
    if (!answer) throw Error("Missing impact read for " + brief);
    return answer;
  }
  const older = await hold("Update the seeds");
  const newer = await hold("Update the orchard");
  newer(["orchard"]);
  await frame();
  if (!preview()?.includes("orchard")) throw Error("Missing current impact");
  older(["seeds"]);
  await frame();
  if (!preview()?.includes("orchard") || preview()?.includes("seeds")) throw Error("Late impact displaced the current result");
  await choose(choice(ui("tasks.registered")), "");
  if (preview()?.includes("orchard")) throw Error("Changed repository kept the old Map preview");
  if (document.querySelector("main")!.textContent.includes("7a1b940")) throw Error("Changed line kept the old requirements");
}

async function board() {
  const grid = document.querySelector<HTMLElement>('[role="treegrid"]')!;
  const first = grid.querySelector<HTMLElement>('[role="row"]')!;
  first.focus();
  if (!await key("ArrowLeft", true) || first.ariaExpanded !== "true") throw Error("Composition collapsed a task");
  await key("ArrowLeft");
  if (first.getAttribute("aria-expanded") !== "false") throw Error("The parent stayed open");
  await key("ArrowRight");
  await key("ArrowDown");
  if (document.activeElement?.getAttribute("aria-level") !== "2") throw Error("Missed the first child");
  await key("ArrowLeft");
  if (document.activeElement !== first) throw Error("Missed the parent");
  const pause = await click(button(pressLabel("pause"), first));
  if (document.activeElement !== choice(ui("tasks.scope"))) throw Error("Missing steering scope");
  await key("Escape");
  if (document.activeElement !== pause) throw Error("Did not return to Pause");
  await click(first.querySelector<HTMLButtonElement>('[data-command="task/4"]')!);
  if (!grid.querySelector<HTMLDetailsElement>('[data-row="task/4"] details')?.open) throw Error("Blocker link missed its task");
}

function button(name: string, root: ParentNode = document) {
  const found = [...root.querySelectorAll("button")].find(b => (b.ariaLabel ?? b.textContent).trim().startsWith(name));
  if (!found) throw Error("Missing button: " + name);
  return found;
}

function choice(name: string, group?: string) {
  const root = group ? document.querySelector(`[role=group][aria-label="${CSS.escape(group)}"]`)! : document;
  const found = [...root.querySelectorAll("select")].find(s => [...s.labels].some(l => l.textContent.startsWith(name)));
  if (!found) throw Error("Missing choice: " + name);
  return found;
}

async function key(key: string, isComposing = false, repeat = false, target = document.activeElement!) {
  const allowed = target.dispatchEvent(new KeyboardEvent("keydown", { key, ctrlKey: key === "k", bubbles: true, cancelable: true, isComposing, repeat }));
  await frame();
  return allowed;
}

async function click(control: HTMLElement) {
  control.click();
  await frame();
  return control;
}

export const openAccountMenu = () => click(document.querySelector<HTMLButtonElement>('button[aria-haspopup="menu"]')!);

function inputText(input: HTMLInputElement | HTMLTextAreaElement, text: string) {
  Object.getOwnPropertyDescriptor(Object.getPrototypeOf(input), "value")!.set!.call(input, text);
  input.dispatchEvent(new Event("input", { bubbles: true }));
}

async function choose(field: HTMLSelectElement, value: string) {
  field.value = value;
  field.dispatchEvent(new Event("change", { bubbles: true }));
  await frame();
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
    if (side.isConnected) throw Error("Escape left the narrow list open");
  }
  if (ask) {
    if (document.querySelector("textarea")) throw Error("The live ask did not replace the composer");
    await click(button(ui("once")));
    if (!document.querySelector("[data-region=dock] summary")?.textContent.includes(ui("views.allowedOnce")))
      throw Error("Missing receipt");
  }
  const draft = document.querySelector("textarea")!;
  if (!draft?.value) throw Error("Missing refused draft");
  const original = draft.value;
  const dataTransfer = new DataTransfer();
  dataTransfer.items.add(new File(["1,red"], "colours.csv"));
  const drop = new DragEvent("drop", { dataTransfer, bubbles: true, cancelable: true });
  if (draft.dispatchEvent(drop)) throw Error("A file drop would navigate away from the draft");
  await frame();
  const dock = document.querySelector("[data-region=dock]")!;
  while (dock.textContent?.includes(ui("materials.reading"))) await frame();
  if (!dock.textContent?.includes("colours.csv") || draft.value !== original) throw Error("File did not join the draft");
  if (!await key("Enter", true, false, draft)) throw Error("The IME lost Enter");
  if (draft.value !== original) throw Error("Composition submitted the draft");
  await key("Enter", false, true, draft);
  if (draft.value !== original) throw Error("Key repeat submitted the draft");
  const entry = document.querySelector<HTMLDetailsElement>('[data-row="attempt"] details')!;
  entry.open = true;
  setLanguage(lang === "en" ? "zh-Hans" : "en");
  if (await key("Enter", false, false, draft)) throw Error("Enter did not submit");
  if (dock.textContent?.includes("colours.csv")) throw Error("Submitted file stayed in the draft");
  if (draft.value || !document.querySelector('[role="status"]')) throw Error("A successful Send did not clear the draft");
  if (!entry.isConnected || !entry.open || !entry.querySelector("summary")!.textContent.includes(ui("views.attempt", { number: "1" }))
    || entry.querySelector("dt")!.textContent !== ui("record")) throw Error("The open transcript kept the previous language");
}

async function navigation() {
  const toggle = button(ui("sidebar"));
  const narrow = toggle.ariaExpanded === "false";
  if (!narrow) for (const detail of document.querySelectorAll<HTMLElement>("[data-region=session-detail]")) {
    const line = Math.max(...Array.from(detail.children, child => parseFloat(getComputedStyle(child).lineHeight)));
    if (detail.offsetHeight > line + 1) throw Error("Agent metadata squeezed a status into multiple lines");
  }
  async function find(text: string) {
    await key("k");
    const input = await editText(ui("searchAll"), text);
    if (document.activeElement !== input) throw Error("Search did not take focus");
    return input;
  }
  toggle.focus();
  await key("k", true);
  if (document.activeElement !== toggle) throw Error("IME opened search");
  for (const name of ["stop", "send"]) {
    const command = button(pressLabel(name));
    await find(pressLabel(name));
    await key("Enter");
    if (document.activeElement !== command) throw Error("Search missed " + name);
    if (await key("Enter", false, true)) throw Error("Held Enter could activate " + name);
    if (!await key("Enter")) throw Error("A fresh Enter could not activate " + name);
  }
  const panel = document.querySelector<HTMLElement>("[data-region=panels]")!;
  if (!panel?.textContent?.includes("Planting journal")) throw Error("No live panel in the session");
  await click(panel.querySelector("summary")!);
  if (!panel.querySelector("h3")?.textContent?.includes("March")) throw Error("Missing journal content");
  await click(button(ui("inspect.show"), panel));
  if (!document.querySelector("main h1")?.textContent.includes("整理花园笔记")) throw Error("Panel missed the linked session");
  await click(button(ui("goBack")));
  const input = await find("greenhouse");
  if (document.querySelectorAll("nav [data-region=session-item]").length !== 1) throw Error("Last words did not filter sessions");
  await key("Enter", true);
  if (!input.isConnected || document.activeElement !== input) throw Error("IME selected a result");
  await key("Enter");
  if (!document.querySelector("main h1")?.textContent.includes("整理花园笔记")) throw Error("Wrong session opened");
  if (narrow && document.querySelector("nav")) throw Error("The drawer covered the selected session");
  if (document.activeElement !== document.querySelector("main")) throw Error("Lost focus after selection");
  await click(button(ui("goBack")));
  if (!document.querySelector("main h1")?.textContent.includes("Check the planting calendar")) throw Error("Back missed the prior session");
  window.dispatchEvent(new KeyboardEvent("keydown", { key: "ArrowRight", altKey: true, cancelable: true }));
  await frame();
  if (!document.querySelector("main h1")?.textContent.includes("整理花园笔记")) throw Error("Alt+Right missed the visited session");
  await key("k");
  const nav = document.querySelector("nav")!;
  const name = "Irrigation log";
  const options = ui("sessionOptions", { title: name });
  await click(button(options, nav));
  await click(button(ui("press.archive"), nav));
  if (nav.textContent?.includes(name)) throw Error("Archived session stayed in recents");
  await click(button(ui("archived"), nav));
  if (!nav.querySelector('[data-section="archived"]')?.textContent?.includes(name)) throw Error("Archive lost a session");
  if (button(options, nav).ariaExpanded !== "true") await click(button(options, nav));
  await click(button(ui("press.unarchive"), nav));
  if (nav.querySelector('[data-section="archived"]')?.textContent?.includes(name)) throw Error("Unarchive kept a copy in the archive");
  await click(button(ui("newSession")));
  if (!document.activeElement?.matches("main textarea")) throw Error("New session missed the brief");
}

async function editChoice(title: string, label = title) {
  const edit = button(ui("settings.edit") + " " + title);
  await click(edit);
  const field = choice(label);
  if (document.activeElement !== field) throw Error(title + " missed its choices");
  await click(button(ui("discard")));
  if (document.activeElement !== edit.closest("article")) throw Error("Discard lost " + title);
  return field;
}

async function settings() {
  await editChoice(ui("settings.theme"));
  const tab = () => document.querySelector<HTMLButtonElement>('main [role=tab][aria-selected=true]')!;
  const person = tab();
  person.focus();
  await key("ArrowRight", true);
  if (person !== tab()) throw Error("Composition switched scopes");
  await key("ArrowRight");
  if (document.activeElement !== tab() || tab() === person) throw Error("Lost the workspace tab");
  await editText(ui("settings.search"), "@modified autumn");
  const found = document.querySelectorAll("main article");
  if (found.length !== 1 || !found[0]!.textContent.includes("春天")) throw Error("Search missed the overridden value");
}

async function permissions() {
  const outside = document.querySelector("[data-row=constraint]")!;
  if (outside.querySelector("button, select") || !outside.textContent?.includes("/work/limits.json"))
    throw Error("Outside constraint lost its source or offered edits");
  const title = ui("permissions.cell") + " · publish";
  const cell = await editChoice(title, ui("permissions.cell"));
  if (cell.value !== "ask" || cell.options.length !== 3) throw Error("The gate verdict displaced the local door setting");
  await click(button(ui("permissions.standing")));
  await click(button(ui("permissions.revoke") + " " + title));
  if (!document.querySelector("[data-row=draft]")?.textContent?.includes("act.*"))
    throw Error("Revocation did not show the original declaration");
}

async function accounts() {
  if (!document.querySelector("main meter") || !document.querySelector("main [role=status]")?.textContent?.includes("ABCD"))
    throw Error("Account usage or sign-in prompt missing");
  const menu = await openAccountMenu();
  if (document.activeElement !== button(ui("accounts.manage"))) throw Error("Menu missed focus");
  await key("Escape");
  if (document.activeElement !== menu || document.querySelector("[role=menu]")) throw Error("Menu did not return focus");
  await click(button(ui("settings.roles")));
  await click(button(ui("roles.cast") + " builder"));
  const primary = ui("roles.primary");
  const save = () => button(ui("save"), document.querySelector("[data-row=draft]")!);
  for (const account of ["day", "night"]) {
    if (account === "night") await choose(choice(ui("account"), primary), account);
    if (save().disabled) throw Error("A complete cast could not be saved on " + account);
    for (const group of [primary, ui("roles.fallback", { number: "2" })]) {
      const model = choice(ui("model"), group);
      if (model.value !== "Summer" || model.selectedOptions[0]?.disabled !== (account === "day"))
        throw Error(group + " lost the saved model or used the wrong catalogue for " + account);
    }
  }
  const fallback = ui("roles.fallback", { number: "2" });
  await choose(choice(ui("model"), fallback), "");
  if (!save().disabled || !save().title.includes(ui("roles.resolve")))
    throw Error("Save did not explain the missing fallback model");
  await choose(choice(ui("model"), fallback), "Spring");
  if (save().disabled) throw Error("Choosing a fallback model did not restore Save");
}

async function history(restarting: boolean) {
  const area = document.querySelector<HTMLElement>(`[aria-label="${ui("views.session")}"][tabindex]`)!;
  const earlier = () => button(ui("views.earlier").split("{number}")[0]!, area);
  const latest = () => button(ui("latestMessage"));
  const foot = () => Math.abs(area.scrollTop + area.clientHeight - area.scrollHeight) <= 2;
  const last = area.querySelector<HTMLElement>("article:last-child")!;
  const grow = (pixels: number) => {
    last.style.paddingBottom = pixels + "px";
    return frame();
  };
  if (restarting) {
    const issues = [];
    const summaries = ["attempt", "run", "turn"].map(kind => area.querySelector<HTMLElement>(`[data-kind="${kind}"] summary`)!);
    const head = document.querySelector<HTMLElement>("[data-region=session-head] summary")!;
    const style = (el: HTMLElement) => {
      const s = getComputedStyle(el);
      return [s.color, s.fontSize, s.gap, s.padding, s.borderRadius].join();
    };
    if (style(head) !== style(summaries[0]!)) issues.push("Header and transcript use different disclosures.");
    if (innerWidth >= 1024 && new Set(summaries.map(el => el.getBoundingClientRect().top)).size !== 1)
      issues.push("Short attempt, run and turn should fit together.");
    head.click();
    const context = document.querySelector<HTMLElement>("[data-region=session-head] details details summary");
    if (!context || style(context) !== style(head)) issues.push("Context needs the same disclosure.");
    if (issues.length) throw Error(issues.join(" "));
    await click(context!);
    const brief = area.querySelector('[data-kind="brief"] p')!.textContent!;
    if (!document.querySelector("[data-region=context]")?.textContent?.includes(brief)) throw Error("Context did not load on disclosure.");
    await click(head);
    button(ui("dismiss")).click();
    await grow(area.clientHeight);
    if (!foot()) throw Error("The reader did not follow the growing entry.");
    earlier().click();
    for (const failure of ["refusal", "timeout"]) {
      await frame();
      const retry = button(ui("retry"));
      await grow(last.offsetHeight);
      if (!foot()) {
        await click(latest());
        if (!foot()) throw Error("Earlier stranded the reader after " + failure);
      }
      if (failure === "timeout") {
        area.style.overflowAnchor = "none";
        area.scrollTop = 0;
        await frame();
        const first = area.querySelector<HTMLElement>("[data-row]")!;
        const offset = () => first.getBoundingClientRect().top - area.getBoundingClientRect().top;
        const before = offset();
        await click(retry);
        if (Math.abs(offset() - before) > 4) throw Error("Retry lost the Earlier anchor.");
      } else retry.click();
    }
    await frame();
    if (!area.querySelector('[data-row="entry/1"]')) throw Error("Retry lost the longer tail.");
    if (document.querySelector('[role="alert"]')) throw Error("The new stream repeated the dismissed loss.");
    return;
  }
  if (area.scrollHeight <= area.clientHeight || !foot()) throw Error("History did not open at the foot.");
  area.scrollTop = 0;
  await frame();
  const first = area.querySelector<HTMLElement>("[data-row]")!;
  if (getComputedStyle(latest()).borderRadius !== getComputedStyle(earlier()).borderRadius) throw Error("Transcript buttons have different radii.");
  const top = first.getBoundingClientRect().top;
  await click(earlier());
  if (area.querySelector("[data-row]") === first || Math.abs(first.getBoundingClientRect().top - top) > 4)
    throw Error("Earlier lost the reading position.");
  const old = area.scrollTop;
  await grow(220);
  if (Math.abs(area.scrollTop - old) > 1) throw Error("Pulled to the foot after scrolling away.");
  await click(latest());
  await grow(440);
  if (!foot()) throw Error("The reader did not resume following the foot.");
  area.scrollTop = old;
  await frame();
  const offset = first.getBoundingClientRect().top;
  async function visit(name: string) {
    if (!document.querySelector("nav")) await click(button(ui("sidebar")));
    await click(button(name, document.querySelector("nav")!));
  }
  await visit(ui("newSession"));
  await visit("Check the planting calendar");
  const back = document.querySelector<HTMLElement>(`[data-row="${first.dataset.row}"]`);
  if (!back || Math.abs(back.getBoundingClientRect().top - offset) > 4) throw Error("Reopening lost the saved reading position");
}
