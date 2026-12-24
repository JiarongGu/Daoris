import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { composing } from "../core/keys.ts";
import "./pane.css";

type Range = { least: number; most: number; usual: number };

/// The edge between a column and the page: dragged, or moved in steps from the keyboard. A double press gives the usual width back, and a drag
/// well past the least one puts the column away.
function Edge({ side, label, width, range, dragging, drag, resize, close }: {
  side: "start" | "end"; label: string; width: number; range: Range; dragging: boolean;
  drag: (on: boolean) => void; resize: (width: number) => void; close: () => void;
}) {
  const from = useRef(0), way = side === "start" ? 1 : -1;
  const change = (value: number) => resize(Math.min(range.most, Math.max(range.least, Math.round(value))));
  return <div role="separator" aria-label={label} title={label} tabIndex={0} aria-orientation="vertical" aria-valuemin={range.least}
    aria-valuenow={width} aria-valuemax={range.most} className={dragging ? "pane-edge dragging" : "pane-edge"}
    onPointerDown={event => {
      if (event.button !== 0) return;
      from.current = width - way * event.clientX;
      event.currentTarget.setPointerCapture(event.pointerId);
      drag(true);
    }}
    onPointerMove={event => {
      if (!event.currentTarget.hasPointerCapture(event.pointerId)) return;
      const value = from.current + way * event.clientX;
      if (value < range.least / 2) { drag(false); close(); } else change(value);
    }}
    onLostPointerCapture={() => drag(false)}
    onDoubleClick={() => change(range.usual)}
    onKeyDown={event => {
      if (composing(event)) return;
      const value = { ArrowLeft: width - way * 16, ArrowRight: width + way * 16, Home: range.least, End: range.most }[event.key];
      if (value !== undefined) { event.preventDefault(); change(value); }
    }} />;
}

/// A column of the window. It slides in beside the page, or over it where the window has no room (`floating`), and what it holds stays mounted until
/// it is out of sight. A `full` one takes the whole window. Closed, it holds nothing and takes no focus. Whoever opens it says where the focus goes.
export function Pane({ side, label, edge, width, range, open, floating, full, resize, close, children }: {
  side: "start" | "end"; label: string; edge: string; width: number; range: Range; open: boolean; floating: boolean; full?: boolean;
  resize: (width: number) => void; close: () => void; children: ReactNode;
}) {
  const panel = useRef<HTMLElement>(null);
  const [kept, keep] = useState(open);
  const [dragging, drag] = useState(false);
  if (open && !kept) keep(true);
  useLayoutEffect(() => {
    const column = panel.current;
    if (open || !kept || !column) return;
    // Without motion no transition ends, so there is nothing to wait for.
    if (!parseFloat(getComputedStyle(column).transitionDuration)) { keep(false); return; }
    const ended = (event: TransitionEvent) => { if (event.target === column) keep(false); };
    column.addEventListener("transitionend", ended);
    column.addEventListener("transitioncancel", ended);
    return () => {
      column.removeEventListener("transitionend", ended);
      column.removeEventListener("transitioncancel", ended);
    };
  }, [open, kept]);
  const modal = floating && side === "end";
  const As = side === "start" ? "div" : "aside";
  const splitter = open && !floating && <Edge side={side} label={edge} width={width} range={range} dragging={dragging} drag={drag}
    resize={resize} close={close} />;
  return <>
    {floating && open && <div className="pane-cover" onPointerDown={close} />}
    {side === "end" && splitter}
    <As ref={panel as never} data-pane={side} className={`pane ${side}${floating ? " floating" : ""}${dragging ? " dragging" : ""}`} data-open={open || undefined}
      inert={!open} aria-label={side === "end" ? label : undefined} role={modal ? "dialog" : undefined} aria-modal={modal || undefined}
      style={{ width: open || floating && kept ? full ? "100%" : width : 0 }}
      onKeyDown={event => {
        if (!modal || event.key !== "Tab") return;
        // What a closed fold holds takes no focus, so it cannot be where the round ends.
        const controls = [...panel.current!.querySelectorAll<HTMLElement>(
          'button:enabled:not([tabindex="-1"]), input:enabled, textarea:enabled, a[href], select:enabled, summary, [tabindex="0"]')]
          .filter(control => control.checkVisibility());
        const first = controls[0], last = controls.at(-1);
        if (event.target === (event.shiftKey ? first : last)) {
          event.preventDefault();
          (event.shiftKey ? last : first)?.focus();
        }
      }}>
      {kept && <div className="pane-body" style={{ width: full ? "100%" : width }}>{children}</div>}
    </As>
    {side === "start" && splitter}
  </>;
}
