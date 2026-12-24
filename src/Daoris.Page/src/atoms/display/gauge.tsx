import type { ReactNode } from "react";
import { RankBars } from "@daoris/ui/data";
import { formatShare, ProgressBar } from "@daoris/ui/foundation";
import { figure, type Tone } from "../../core/display.ts";
import { lang, ui } from "../../core/translate.ts";
import { ToneMark } from "./tone.tsx";
import "./gauge.css";

export interface GaugeLine { label: ReactNode; name: string; done?: number; of?: number; note?: string; tone: Tone }

const tones = { plain: "neutral", live: "accent", good: "success", warn: "warning", bad: "danger" } as const satisfies Record<Tone, string>;

/// How far things have come. One without a figure is under way and nobody can say how far, which its moving track and its words say.
export function Gauges({ items }: { items: GaugeLine[] }) {
  return <ul className="shown-gauges">{items.map(({ label, name, done, of, note, tone }, i) => {
    const share = done === undefined ? undefined : of === undefined ? done : of > 0 ? done / of : 0;
    const reads = done === undefined ? ui("display.underway") : of === undefined ? formatShare(done, lang) : `${figure(done)} / ${figure(of)}`;
    return <li key={i}>
      <span className="shown-gauge-head"><ToneMark tone={tone} /><span className="shown-gauge-label">{label}</span><output>{reads}</output></span>
      <ProgressBar size="sm" label={name} value={share} max={1} valueText={reads} tone={tones[tone]} />
      {note && <small>{note}</small>}
    </li>;
  })}</ul>;
}

/// Quantities against the largest of them, in the order the author gave. The figure is always written, so the length only helps to compare. An
/// amount below nought is as long as it is far from nought.
export function Bars({ items }: { items: { label: string; value: number; reads?: string; tone: Tone }[] }) {
  return <RankBars keepOrder limit={items.length} items={items.map(({ label, value, reads, tone }, i) =>
    ({ key: String(i), name: label, value: Math.abs(value), text: reads ?? figure(value), tone: tones[tone] }))} />;
}
