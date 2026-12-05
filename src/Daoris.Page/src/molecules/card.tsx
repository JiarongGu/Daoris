import type { KeyboardEvent, ReactNode, Ref } from "react";
import type { RowState } from "../gen/contract.ts";
import { Box } from "../atoms/box.tsx";
import "./card.css";

/// The one frame of a card: an edge, a radius and the raised ground. The row's state names the edge (the owner's amber where it waits on them, the failure's
/// crimson), so the edge is drawn here and nowhere else; the part that uses it adds its own padding and layout under its own class. `focusable` lets a press that
/// settles it give it the focus.
export function Card({ as = "article", className, label, data, state, reference, focusable = false, onKeyDown, children }: {
  as?: "article" | "section" | "div"; className?: string; label?: string; data?: string; state?: RowState; reference?: Ref<HTMLElement>; focusable?: boolean; onKeyDown?: (event: KeyboardEvent) => void; children: ReactNode;
}) {
  return <Box as={as} className={className ? `card ${className}` : "card"} label={label} data={data} data-state={state} reference={reference} tabIndex={focusable ? -1 : undefined} onKeyDown={onKeyDown}>{children}</Box>;
}
