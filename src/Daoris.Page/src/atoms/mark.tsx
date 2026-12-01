import { useId } from "react";
import "./mark.css";

/// The mark: 道衍 as a seal, one solid rounded field in the ink with three arms and a centre knocked out of it (one source, three directions). Solid and straight so it
/// reads at the strip's size, where thin lines have no silhouette. The field is one masked shape: drawing it twice would paint the cut-outs back in.
export function Mark() {
  const id = `mark-${useId().replace(/[^\w-]/g, "")}`;
  return (
    <svg className="mark" viewBox="0 0 24 24" aria-hidden="true" focusable="false">
      <rect width="24" height="24" rx="5.5" mask={`url(#${id})`} />
      <mask id={id}>
        <rect width="24" height="24" fill="white" />
        <g stroke="black" strokeWidth="2.4" strokeLinecap="round">
          <line x1="12" y1="12" x2="12" y2="5.6" />
          <line x1="12" y1="12" x2="12" y2="5.6" transform="rotate(120 12 12)" />
          <line x1="12" y1="12" x2="12" y2="5.6" transform="rotate(240 12 12)" />
        </g>
        <circle cx="12" cy="12" r="2.6" fill="black" />
      </mask>
    </svg>
  );
}
