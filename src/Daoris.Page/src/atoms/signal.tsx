import type { Signal as Kind } from "../gen/views.ts";
import "./signal.css";

const shapes: Record<Kind, string> = {
  you: "M6 .75 11.25 6 6 11.25.75 6Z",
  live: "M6 2a4 4 0 1 1 0 8 4 4 0 0 1 0-8Z",
  rest: "M6 2.75a3.25 3.25 0 1 1 0 6.5 3.25 3.25 0 0 1 0-6.5Z",
  ok: "m2 6.5 2.75 2.75L10 3.5",
  fail: "m3 3 6 6m0-6-6 6",
  person: "M3 3h6v6H3Z",
  move: "M1.5 6H10M7 3l3 3-3 3",
};

/// The mark beside a line: a diamond for what waits on the person, a disc for work under way, a ring for what rests, a tick and a cross for an
/// outcome, a square for the person's own words and an arrow for work changing hands. Each has its own outline, so none is told by its colour
/// alone, and the words beside it say the same to a reader who sees neither.
export function Signal({ kind }: { kind: Kind }) {
  return <svg className={`signal ${kind}`} viewBox="0 0 12 12" aria-hidden="true" focusable="false"><path d={shapes[kind]} /></svg>;
}
