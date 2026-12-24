import { useLayoutEffect, useRef, useState, type RefObject } from "react";

// What a target needs before it can be focused: the opening that is given to one agent holds these.
export const direct = new Set(["direct", "preview", "start", "origins"]);
const tops = new Set(["team", "machine", "usage", "attention"]);

// The box for the person's own words is the last one on the page. What stands above it is for words that are being changed, and what waits for the person
// has boxes of its own.
const box = (area: HTMLElement) => [...area.querySelectorAll<HTMLElement>('[role="textbox"][contenteditable]:not([contenteditable="false"])')]
  .findLast(field => !field.closest("[data-region=attention]")) ?? null;

function find(area: HTMLElement, target: string): HTMLElement | null {
  // A conversation that takes no words now is read, not written in. Its words are sent, and what runs is stopped, from the box itself.
  // While a permission stands in its place, that is what is answered there.
  if (["brief", "compose", "send", "interrupt", "start"].includes(target)) return box(area)?.closest("[inert]") ? area.querySelector("[data-request]") : box(area);
  if (target === "chooseProject" || target === "direct" || target === "folder") return area.querySelector(".du-prompt-places button") ?? box(area);
  if (target === "role" || target === "preview" || target === "origins")
    return area.querySelector(".du-prompt-to-part") ?? area.querySelector(".du-prompt-to-one");
  if (target === "attention") return area.querySelector("[data-region=attention]");
  if (target === "settingsSearch") return area.querySelector("input[type=search]");
  // An act of a conversation that has no button of its own waits in the menu of its heading.
  return area.querySelector(`[data-command="${CSS.escape(target)}"]`) ?? area.querySelector(".du-conversation-header [aria-haspopup=menu]");
}

/// Puts the keyboard on something. In the box to type in it goes on after what is written there.
function focus(element: HTMLElement) {
  element.focus();
  if (!element.isContentEditable) return;
  const caret = document.getSelection();
  caret?.selectAllChildren(element);
  caret?.collapseToEnd();
}

/// Where the keyboard is after the window moves. A visit lands on what it was for, or on the page. `list` and `beside` go into a column, and
/// `back` and `column` give the focus back to where it was when the person went there, or to the page when that has gone.
export function useLanding(main: RefObject<HTMLElement | null>) {
  const [target, land] = useState<string>();
  const left = useRef<{ list?: HTMLElement; column?: HTMLElement }>({});
  const leave = (from: "list" | "column") => {
    const now = document.activeElement;
    if (now instanceof HTMLElement && now !== document.body && !now.closest(`[data-pane=${from === "list" ? "start" : "end"}]`)) left.current[from] = now;
  };
  useLayoutEffect(() => {
    if (!target) return;
    land(undefined);
    const area = main.current;
    if (!area) return;
    if (target === "list") {
      const list = document.querySelector("[data-pane=start]");
      (list?.querySelector<HTMLElement>('[data-row][aria-current="page"]') ?? list?.querySelector<HTMLElement>("[data-row], button"))?.focus();
      return;
    }
    if (target === "beside") {
      const column = document.querySelector("[data-pane=end]");
      if (column && !column.contains(document.activeElement)) {
        const tab = column.querySelector<HTMLElement>('[role=tab][aria-selected="true"]');
        (tab ?? column.querySelector<HTMLElement>('[role=tabpanel][tabindex], button'))?.focus({ preventScroll: true });
      }
      return;
    }
    let element: HTMLElement | null | undefined;
    if (target === "back" || target === "column") {
      const from = target === "back" ? "list" : "column", origin = left.current[from];
      left.current[from] = undefined;
      element = origin?.isConnected && !origin.closest("[inert]") ? origin : from === "column" ? area.querySelector<HTMLElement>("[data-command=inspect]") : null;
    } else if (target !== "main") element = find(area, target);
    // An act that waits in a fold is still one the search can lead to.
    for (let fold = element?.closest("details"); fold; fold = fold.parentElement?.closest("details")) fold.open = true;
    focus(element ?? area);
    if (area.contains(element ?? null)) element?.scrollIntoView({ block: tops.has(target) ? "start" : "nearest" });
    if (["chooseProject", "role", "preview", "origins"].includes(target) && element?.matches("button:not([aria-expanded=true])")) element.click();
  }, [target]);
  return { land, leave };
}
