import "./cut.css";

/// Text a line can break wherever it likes (a space, or a script written without them: Han, kana, Hangul) wraps as text does and is never cut.
const wraps = /[\s\p{Script=Han}\p{Script=Hiragana}\p{Script=Katakana}\p{Script=Hangul}]/u;

/// A long unbroken text (a folder) cut in its middle by the width it has, so both its start and its end stay in view when it does not fit; the whole of it is the tip.
/// Where it fits it shows whole: no count of characters decides.
export function Cut({ text, tail = 22 }: { text: string; tail?: number }) {
  if (wraps.test(text)) return <>{text}</>;
  const cut = Math.min(tail, Math.floor(text.length / 2));
  return <span className="cut" title={text}><span className="cut-head">{text.slice(0, text.length - cut)}</span><span className="cut-tail">{text.slice(text.length - cut)}</span></span>;
}
