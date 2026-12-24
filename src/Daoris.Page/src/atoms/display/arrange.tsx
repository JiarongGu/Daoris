import { useId, useState, type ReactNode } from "react";
import type { Tone } from "../../core/display.ts";
import { Icon } from "../icon.tsx";
import { ToneMark } from "./tone.tsx";
import "./arrange.css";

export function Stacked({ children }: { children: ReactNode }) {
  return <div className="shown-stack">{children}</div>;
}

/// Side by side while each has room to be read, else one under another.
export function SideBySide({ children }: { children: ReactNode }) {
  return <div className="shown-columns">{children}</div>;
}

/// Content under its own title, which the person can put away.
export function Titled({ title, folded, children }: { title: string; folded: boolean; children: ReactNode }) {
  const [open, turn] = useState(!folded);
  return <details className="shown-section" open={open} onToggle={event => turn(event.currentTarget.open)}>
    <summary><Icon name="chevron" /><span>{title}</span></summary>
    <div className="shown-stack">{children}</div>
  </details>;
}

/// One of several at a time. The arrows walk the titles, as in every row of tabs.
export function Tabbed({ titles, children }: { titles: string[]; children: ReactNode[] }) {
  const id = useId();
  const [chosen, choose] = useState(0);
  const at = Math.min(chosen, titles.length - 1);
  return <div className="shown-tabs">
    <div role="tablist" onKeyDown={event => {
      const step = event.key === "ArrowRight" ? 1 : event.key === "ArrowLeft" ? -1 : 0;
      const next = event.key === "Home" ? 0 : event.key === "End" ? titles.length - 1 : step ? (at + step + titles.length) % titles.length : -1;
      if (next < 0 || event.altKey || event.ctrlKey || event.metaKey) return;
      event.preventDefault();
      choose(next);
      (event.currentTarget.children[next] as HTMLElement).focus();
    }}>{titles.map((title, i) => <button key={i} type="button" role="tab" id={`${id}-${i}`} aria-controls={id} aria-selected={i === at}
      tabIndex={i === at ? 0 : -1} onClick={() => choose(i)}>{title}</button>)}</div>
    <div role="tabpanel" id={id} aria-labelledby={`${id}-${at}`}>{children[at]}</div>
  </div>;
}

/// Something the reader should not pass over.
export function Callout({ tone, title, children }: { tone: Tone; title: string; children?: ReactNode }) {
  return <div className={`shown-callout ${tone}`} role={tone === "bad" ? "alert" : "note"}>
    <ToneMark tone={tone} />
    <div><strong>{title}</strong>{children}</div>
  </div>;
}
