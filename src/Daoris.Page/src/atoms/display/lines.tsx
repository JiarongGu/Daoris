import type { ReactNode } from "react";
import type { Tone } from "../../core/display.ts";
import { Time } from "../time.tsx";
import { ToneMark } from "./tone.tsx";
import "./lines.css";

/// Things of one kind, one under another: a title, a sentence about it, and a short value at the end.
export function Lines({ items }: { items: { title: ReactNode; text?: ReactNode; aside?: ReactNode; tone: Tone }[] }) {
  return <ul className="shown-lines">{items.map(({ title, text, aside, tone }, i) => <li key={i}>
    <ToneMark tone={tone} />
    <div><strong>{title}</strong>{text && <p>{text}</p>}</div>
    {aside !== undefined && <span className="shown-aside">{aside}</span>}
  </li>)}</ul>;
}

/// What happened, joined by a rail in the order it is given.
export function Moments({ items }: { items: { at: string; title: ReactNode; text?: ReactNode; tone: Tone }[] }) {
  return <ol className="shown-moments">{items.map(({ at, title, text, tone }, i) => <li key={i}>
    <span className="shown-rail"><ToneMark tone={tone} /></span>
    <div>
      <span className="shown-moment-head"><strong>{title}</strong><Time brief iso={at} /></span>
      {text}
    </div>
  </li>)}</ol>;
}
