import { useEffect, useId, useRef, type KeyboardEvent, type PointerEvent, type ReactElement, type ReactNode } from "react";
import { useLabels } from "../core/labels";
import { focusables, type DismissReason } from "../core/layers";
import { IconButton } from "../../foundation/button.tsx";
import type { Align, Side } from "../core/position";
import { cx, useControlled, useEvent, useSlot } from "../core/react";
import { Floating } from "./Floating";
import "../core/tokens.css";
import "./floating.css";

export interface PopoverProps {
  /** The control it opens from. It stays the caller's own element. */
  trigger: ReactElement;
  open?: boolean;
  defaultOpen?: boolean;
  onOpenChange?: (open: boolean, reason: DismissReason) => void;
  title?: ReactNode;
  description?: ReactNode;
  /** The name when there is no title. */
  label?: string;
  side?: Side;
  align?: Align;
  /** As wide as its trigger at least. */
  matchWidth?: boolean;
  /** No room around the content. */
  flush?: boolean;
  closable?: boolean;
  className?: string;
  children: ReactNode | ((close: () => void) => ReactNode);
}

const fields = 'input:not([type="hidden"]):not([disabled]), textarea:not([disabled]), select:not([disabled]), [data-autofocus]';

/** A small panel with anything in it. It takes the focus, Tab leaves it for what follows its trigger, and it closes when the focus goes. */
export function Popover({ trigger, open: held, defaultOpen = false, onOpenChange, title, description, label, side = "bottom", align = "start", matchWidth, flush, closable, className, children }: PopoverProps) {
  const labels = useLabels(), id = useId(), anchor = useRef<HTMLElement>(null), panel = useRef<HTMLDivElement>(null);
  const reason = useRef<DismissReason>("trigger");
  const [open, setOpen] = useControlled(held, defaultOpen, next => onOpenChange?.(next, reason.current));
  const close = useEvent((why: DismissReason) => { reason.current = why; setOpen(false); });
  const slot = useSlot(trigger, {
    onClick: () => { reason.current = "trigger"; setOpen(!open); },
    "aria-haspopup": "dialog", "aria-expanded": open, "aria-controls": open ? id : undefined, "data-state": open ? "open" : "closed",
  }, anchor);
  // Tab goes on from the trigger, as if the panel stood right after it.
  const tab = (event: KeyboardEvent<HTMLElement>) => {
    if (event.key !== "Tab" || event.defaultPrevented || !panel.current?.contains(event.target as Node)) return;
    const all = focusables(panel.current), at = document.activeElement;
    if (event.shiftKey ? at !== all[0] && at !== panel.current : at !== all.at(-1) && !!all.length) return;
    if (event.shiftKey) event.preventDefault();
    anchor.current?.focus({ preventScroll: true });
    close("tab");
  };
  return <>{slot}
    <Floating ref={panel} open={open} onDismiss={close} anchor={() => anchor.current} anchors={() => [anchor.current]} returnTo={() => anchor.current} leave
      side={side} align={align} matchWidth={matchWidth} id={id} role="dialog" className={cx("du-navigation-popover", className)}
      focus={node => node.querySelector<HTMLElement>(fields) ?? node}
      panel={{ onKeyDown: tab, "aria-label": title ? undefined : label, "aria-labelledby": title ? id + "-title" : undefined,
        "aria-describedby": description ? id + "-detail" : undefined, "data-flush": flush ? "" : undefined }}>
      {(title || closable) && <div className="du-navigation-popover-head">
        <div className="du-navigation-popover-words">
          {title && <div id={id + "-title"} className="du-navigation-popover-title">{title}</div>}
          {description && <div id={id + "-detail"} className="du-navigation-popover-detail">{description}</div>}
        </div>
        {closable && <IconButton size="sm" icon="close" label={labels.close} onClick={() => close("close")} />}
      </div>}
      <div className="du-navigation-popover-body">{typeof children === "function" ? children(() => close("close")) : children}</div>
    </Floating>
  </>;
}

export interface HoverCardProps {
  trigger: ReactElement;
  children: ReactNode;
  label?: string;
  side?: Side;
  align?: Align;
  delay?: number;
  onOpenChange?: (open: boolean) => void;
  className?: string;
}

/** A look at what a link leads to. Nothing in it may be the only way to something: a finger never sees it. */
export function HoverCard({ trigger, children, label, side = "bottom", align = "start", delay = 380, onOpenChange, className }: HoverCardProps) {
  const [open, setOpen] = useControlled<boolean>(undefined, false, onOpenChange);
  const id = useId(), anchor = useRef<HTMLElement>(null), timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const after = (wait: number, next: boolean) => { clearTimeout(timer.current); timer.current = setTimeout(() => setOpen(next), wait); };
  useEffect(() => () => clearTimeout(timer.current), []);
  const slot = useSlot(trigger, {
    onPointerEnter: (event: PointerEvent) => { if (event.pointerType !== "touch") after(delay, true); },
    onPointerLeave: () => after(160, false),
    onPointerDown: () => { clearTimeout(timer.current); setOpen(false); },
    onFocus: (event: { target: Element }) => { if (event.target.matches(":focus-visible")) after(delay, true); },
    onBlur: () => after(0, false),
    "aria-describedby": open ? id : undefined,
  }, anchor);
  return <>{slot}
    <Floating open={open} onDismiss={() => setOpen(false)} anchor={() => anchor.current} anchors={() => [anchor.current]} focus="none" side={side} align={align} id={id}
      role="group" className={cx("du-navigation-hovercard", className)}
      panel={{ "aria-label": label, onPointerEnter: () => clearTimeout(timer.current), onPointerLeave: () => after(160, false) }}>{children}</Floating>
  </>;
}
