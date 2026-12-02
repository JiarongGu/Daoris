import "./cut.css";
import { cuttable } from "../core/cuttable.ts";

/// A long unbroken text (a folder) cut in its middle by the width it has, so both its start and its end stay in view when it does not fit; the whole of it is the tip.
/// Where it fits it shows whole: no count of characters decides. Any other text wraps, anywhere if a run of it is too long for the line.
export function Cut({ text, tail = 22 }: { text: string; tail?: number }) {
  if (!cuttable(text)) return <span className="cut-wrap">{text}</span>;
  const cut = Math.min(tail, Math.floor(text.length / 2));
  return <span className="cut" title={text}><span className="cut-head">{text.slice(0, text.length - cut)}</span><span className="cut-tail">{text.slice(text.length - cut)}</span></span>;
}
