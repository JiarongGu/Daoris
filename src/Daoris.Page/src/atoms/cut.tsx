import "./cut.css";

/// A long unbroken text (a folder) cut in its middle so both its start and its end stay in view; the whole of it is the tip. Text with spaces wraps as text does.
export function Cut({ text, tail = 22 }: { text: string; tail?: number }) {
  if (text.length <= tail * 2 || /\s/.test(text)) return <>{text}</>;
  return <span className="cut" title={text}><span className="cut-head">{text.slice(0, -tail)}</span><span className="cut-tail">{text.slice(-tail)}</span></span>;
}
