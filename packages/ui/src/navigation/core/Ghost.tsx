import { Counter } from "../../foundation/Status.tsx";
import type { ReactNode } from "react";
import { Portal } from "./Layers";
import "./tokens.css";
import "./ghost.css";

/** What the pointer carries during a drag. It names the thing and never gets in the way of what it is over. */
export function Ghost({ at, from, children, count, refusal }: { at: { x: number; y: number }; from?: () => Element | null; children: ReactNode; count?: number; /** Why it may not be let go here. */ refusal?: string | undefined }) {
  return <Portal open from={from} className="du-navigation-ghost-host">
    <div className="du-navigation-ghost" style={{ transform: `translate(${at.x + 12}px, ${at.y + 10}px)` }} aria-hidden="true">
      {children}{count !== undefined && count > 1 && <Counter strong tone="accent" value={count} />}{refusal && <small>{refusal}</small>}
    </div>
  </Portal>;
}
