import type { Tone } from "../../core/display.ts";
import "./tone.css";

const shapes: Record<Tone, string> = {
  plain: "M6 2.75a3.25 3.25 0 1 1 0 6.5 3.25 3.25 0 0 1 0-6.5Z",
  live: "M6 2a4 4 0 1 1 0 8 4 4 0 0 1 0-8Z",
  good: "m2 6.5 2.75 2.75L10 3.5",
  warn: "M6 1.75 11 10.5H1ZM6 5v2.25M6 8.9h.01",
  bad: "m3 3 6 6m0-6-6 6",
};

/// How something stands, by outline first and colour second: a ring at rest, a disc under way, a tick, a triangle and a cross.
export function ToneMark({ tone }: { tone: Tone }) {
  return <svg className={`tone-mark ${tone}`} viewBox="0 0 12 12" aria-hidden="true" focusable="false"><path d={shapes[tone]} /></svg>;
}

/// A short word that stands somehow. Plain is a quiet label without a mark.
export function Tag({ children, tone }: { children: string; tone: Tone }) {
  return <span className={`shown-tag ${tone}`}>{tone !== "plain" && <ToneMark tone={tone} />}{children}</span>;
}
