import type { KeyboardEvent, ReactNode } from "react";
import { composing, stride } from "../core/keys.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import "./tabs.css";

/// The arrows, Home and End along a row or a column of buttons. Gives the one they reach, already holding the focus.
function along(event: KeyboardEvent<HTMLElement>, index: number, side = false) {
  if (composing(event)) return undefined;
  const buttons = event.currentTarget.querySelectorAll<HTMLElement>("button");
  const at = stride(event.key, index, buttons.length, "horizontal") ?? (side ? stride(event.key, index, buttons.length, "vertical") : undefined);
  if (at === undefined) return undefined;
  event.preventDefault();
  buttons[at]?.focus();
  return at;
}

/// The parts of one place, one shown at a time. The arrows show the next as they reach it. `nested` ones sit inside another place's part. At the `side`
/// they stand in a column, and across the top where there is no room for one.
export function Tabs({ panel, label, options, display, value, choose, nested, side }: {
  panel: string; label: string; options: string[]; display: (key: string) => ReactNode;
  value: string; choose: (key: string) => void; nested?: boolean; side?: boolean;
}) {
  return <Box role="tablist" label={label} layout={side ? undefined : nested ? "segments" : "toolbar"} data-tabs={side ? "side" : undefined}
    aria-orientation={side ? "vertical" : undefined} onKeyDown={event => {
      const at = along(event, options.indexOf(value), side);
      if (at !== undefined) choose(options[at]!);
    }}>
    {options.map(key => <Button key={key} role="tab" id={panel + "-" + key} aria-selected={value === key} full={side}
      aria-controls={panel} tabIndex={value === key ? 0 : -1} variant="ghost" onClick={() => choose(key)}>
      {display(key)}
    </Button>)}
  </Box>;
}

/// A few choices side by side. The press is the change, so the arrows only move along them. `locked` says why none can be made just now.
export function Segments({ label, options, value, display, locked, choose }: {
  label: string; options: string[]; value?: string; display: (value: string) => string; locked?: string; choose: (value: string) => void;
}) {
  return <Box role="group" label={label} layout="segments" onKeyDown={event => {
    along(event, [...event.currentTarget.querySelectorAll("button")].indexOf(event.target as HTMLButtonElement));
  }}>{options.map(option => <Button key={option} variant="ghost"
    aria-pressed={option === value} disabled={!!locked} title={locked} onClick={() => { if (option !== value) choose(option); }}>{display(option)}</Button>)}</Box>;
}
