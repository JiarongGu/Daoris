import type { ReactNode } from "react";
import { leads, outside, type Visit } from "../../core/display.ts";
import { ui } from "../../core/translate.ts";
import "./link.css";

/// Something to open. A place of the window opens with its usual history, an address opens in the browser and says so. Words that lead
/// nowhere stay words.
export function Anchor({ to, visit, children, look = "inline", stop = true }: {
  to: string; visit: Visit; children: ReactNode; look?: "inline" | "row" | "button" | "main";
  /// False inside something that is one keyboard stop itself and follows the link on Enter.
  stop?: boolean;
}) {
  if (outside(to)) return <a className={`shown-link ${look}`} href={to} tabIndex={stop ? undefined : -1} target="_blank" rel="noreferrer" title={to}>
    {children}<span className="shown-link-out" aria-label={ui("display.outside")} role="img">↗</span>
  </a>;
  if (!leads(to)) return <span>{children}</span>;
  return <a className={`shown-link ${look}`} href={"#" + to} tabIndex={stop ? undefined : -1} onClick={event => {
    event.preventDefault();
    event.stopPropagation();
    visit(to);
  }}>{children}</a>;
}

export function Anchors({ children }: { children: ReactNode }) {
  return <div className="shown-links">{children}</div>;
}
