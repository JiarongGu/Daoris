import type { ReactNode } from "react";
import { Sparkline } from "@daoris/ui/data";
import { figure, type Tone } from "../../core/display.ts";
import { ToneMark } from "./tone.tsx";
import "./values.css";

/// Labels and what stands beside them. Short ones share a line while there is room.
export function Pairs({ items }: { items: { label: string; value: ReactNode; note?: string }[] }) {
  return <dl className="shown-pairs">{items.map(({ label, value, note }, i) => <div key={i}>
    <dt>{label}</dt>
    <dd>{value}{note && <small>{note}</small>}</dd>
  </div>)}</dl>;
}

/// Earlier values as a reader who does not see the line hears them: the first, the last and the extremes.
const went = (label: string, values: number[]) =>
  `${label}: ${figure(values[0]!)} → ${figure(values.at(-1)!)} (${figure(Math.min(...values))}–${figure(Math.max(...values))})`;

/// Figures that are read at a glance, each with the way it has been going, oldest first.
export function Figures({ items }: { items: { label: string; value: ReactNode; note?: string; tone: Tone; trend?: number[] }[] }) {
  return <ul className="shown-figures">{items.map(({ label, value, note, tone, trend }, i) => <li key={i} data-stands={tone}>
    <span className="shown-figure-label">{tone !== "plain" && <ToneMark tone={tone} />}{label}</span>
    <strong>{value}</strong>
    {note && <small>{note}</small>}
    {trend && trend.length > 1 && <Sparkline fluid kind="area" values={trend} label={went(label, trend)} />}
  </li>)}</ul>;
}
