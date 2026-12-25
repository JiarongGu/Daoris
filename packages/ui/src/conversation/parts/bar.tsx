// What stands with the presses: a row of them, and the line that says one did not go through.
import { useLayoutEffect, useRef, type KeyboardEvent, type ReactNode } from "react";
import { InlineMessage } from "../../foundation/feedback.tsx";
import { stride } from "../core/hooks";
import "../base.css";

/** 一排按钮。Tab 只停一次，方向键在里面移动。 */
export function Toolbar({ label, className, children }: { label: string; className?: string; children: ReactNode }) {
  const ref = useRef<HTMLDivElement>(null), at = useRef<HTMLButtonElement>(null);
  const presses = () => [...ref.current?.querySelectorAll<HTMLButtonElement>(":scope > button") ?? []];
  const mark = () => {
    const all = presses(), current = at.current && all.includes(at.current) ? at.current : all[0];
    for (const press of all) press.tabIndex = press === current ? 0 : -1;
  };
  useLayoutEffect(mark);
  const move = (event: KeyboardEvent) => {
    const all = presses(), to = stride(event.key, all.indexOf(document.activeElement as HTMLButtonElement), all.length, "horizontal", true);
    if (to === undefined) return;
    event.preventDefault();
    event.stopPropagation();
    all[to]?.focus();
  };
  return <div ref={ref} role="toolbar" aria-label={label} className={className} onKeyDown={move}
    onFocus={event => { if (event.target instanceof HTMLButtonElement) { at.current = event.target; mark(); } }}>{children}</div>;
}

export const Problem = ({ children }: { children?: ReactNode }) => children ? <InlineMessage tone="danger" className="du-conversation-problem">{children}</InlineMessage> : null;
