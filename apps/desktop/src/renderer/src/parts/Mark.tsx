import { useId } from "react";

/** 道衍 as a seal: one solid field with three arms and a centre knocked out of it, one source and three directions. It is one masked shape, since drawing it
 *  twice would paint the cut-outs back in. */
export function Mark() {
  const id = `mark-${useId().replace(/[^\w-]/g, "")}`;
  return <svg className="mark" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
    <rect width="24" height="24" rx="5.5" mask={`url(#${id})`} />
    <mask id={id}>
      <rect width="24" height="24" fill="white" />
      <g stroke="black" strokeWidth="2.4" strokeLinecap="round">{[0, 120, 240].map(turn => <line key={turn} x1="12" y1="12" x2="12" y2="5.6" transform={`rotate(${turn} 12 12)`} />)}</g>
      <circle cx="12" cy="12" r="2.6" fill="black" />
    </mask>
  </svg>;
}
