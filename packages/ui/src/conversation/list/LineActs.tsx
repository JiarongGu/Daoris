// What can be done with a line of the list, laid over its end while the pointer or the keyboard is on it. A row and a heading have the same.
import type { KeyboardEvent, ReactNode } from "react";
import "../base.css";
import "../conversation-list.css";

export function LineActs({ children }: { children: ReactNode }) {
  // Left and right walk through them, and left of the first is the line itself.
  const walk = (event: KeyboardEvent<HTMLElement>) => {
    const own = event.currentTarget, at = event.target as HTMLElement, all = [...own.querySelectorAll<HTMLElement>("button")], n = all.indexOf(at);
    if (n < 0) return;
    if (event.key === "ArrowDown" && at.hasAttribute("aria-haspopup")) at.click();
    else if (event.key === "ArrowRight") all[n + 1]?.focus();
    else if (event.key === "ArrowLeft") (all[n - 1] ?? own.parentElement?.querySelector<HTMLElement>("[data-row], [data-heading]"))?.focus();
    else return;
    event.preventDefault();
    event.stopPropagation();
  };
  return <span className="du-conversation-list-acts" onKeyDown={walk}>{children}</span>;
}

/** From a line into its first action. */
export const intoActs = (line: HTMLElement) => line.parentElement?.querySelector<HTMLElement>(".du-conversation-list-acts > button")?.focus();
