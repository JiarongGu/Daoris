import { createContext, useContext, useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode, type RefObject } from "react";
import { composing, stride } from "../core/keys.ts";
import { placed, type Align, type Side } from "../core/placing.ts";
import { Button, IconButton } from "./button.tsx";
import { Icon, type IconName } from "./icon.tsx";
import "./floating.css";

const reachable = 'button:enabled:not([tabindex="-1"]), input:enabled, select:enabled, textarea:enabled, a[href], [tabindex="0"]';
const items = '[role^="menuitem"]:enabled';

/// A list the platform has open. `:is` keeps an engine that does not know `:open` from refusing the whole selector.
export const opened = ":is(select:open)";
/// Whether something floats over the window. Escape belongs to it first, before a pane or a drawer.
export const floating = () => !!document.querySelector("[data-floating], " + opened);

/// What opens beside a control and over everything else. It keeps to the window as the page scrolls or the window changes, takes the focus, and
/// gives it back to the control when it goes. A press outside, Escape, or the focus leaving closes it.
function Floating({ anchor, close, role, label, id, side, align, children }: {
  anchor: RefObject<HTMLButtonElement | null>; close: () => void; role: "menu" | "dialog"; label: string; id: string;
  side: Side; align: Align; children: ReactNode;
}) {
  const panel = useRef<HTMLDivElement>(null);
  useLayoutEffect(() => {
    const own = panel.current!, from = anchor.current!;
    const place = () => {
      const size = { width: own.offsetWidth, height: own.scrollHeight + own.offsetHeight - own.clientHeight };
      const at = placed(from.getBoundingClientRect(), size, { width: innerWidth, height: innerHeight }, side, align);
      own.style.top = at.top + "px";
      own.style.left = at.left + "px";
      own.style.maxHeight = at.room + "px";
    };
    place();
    const grown = new ResizeObserver(place);
    for (const child of own.children) grown.observe(child);
    window.addEventListener("resize", place);
    window.addEventListener("scroll", place, true);
    (own.querySelector<HTMLElement>('[aria-checked="true"]') ?? own.querySelector<HTMLElement>(role === "menu" ? items : reachable) ?? own)
      .focus({ preventScroll: true });
    return () => {
      grown.disconnect();
      window.removeEventListener("resize", place);
      window.removeEventListener("scroll", place, true);
      if (own.contains(document.activeElement)) from.focus({ preventScroll: true });
    };
  }, [anchor, side, align, role]);
  useEffect(() => {
    const outside = (event: PointerEvent) => {
      const target = event.target as Node;
      if (!panel.current?.contains(target) && !anchor.current?.contains(target)) close();
    };
    document.addEventListener("pointerdown", outside, true);
    return () => document.removeEventListener("pointerdown", outside, true);
  }, [anchor, close]);
  const press = (event: KeyboardEvent<HTMLDivElement>) => {
    if (composing(event)) return;
    if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      close();
      return;
    }
    if (role !== "menu") return;
    const all = [...event.currentTarget.querySelectorAll<HTMLElement>(items)], at = all.indexOf(event.target as HTMLElement);
    const letter = event.key.length === 1 && event.key !== " " && !event.ctrlKey && !event.metaKey && !event.altKey && event.key.toLowerCase();
    const next = letter ? [...all.slice(at + 1), ...all.slice(0, at + 1)].find(item => item.textContent.trim().toLowerCase().startsWith(letter))
      : all[stride(event.key, at, all.length, "vertical") ?? -1];
    if (!next) return;
    event.preventDefault();
    event.stopPropagation();
    next.focus();
  };
  return <div ref={panel} id={id} className={"floating " + role} data-floating="" role={role} aria-label={label} tabIndex={-1} onKeyDown={press}
    onBlur={event => {
      const to = event.relatedTarget;
      if (to && !event.currentTarget.contains(to) && !anchor.current?.contains(to)) close();
    }}>{children}</div>;
}

const Closing = createContext<() => void>(() => {});

/// A control and what it opens: a `menu` of acts, or a small `dialog` that holds fields. With an `icon` the control is that mark, named by the
/// label; otherwise it is the `trigger`'s own words. `opened` runs once each time it opens, for a reading that is only worth having then.
export function Popup({ label, icon, trigger, role = "menu", side = "bottom", align = "start", command, disabled, small, opened, children }: {
  label: string; icon?: IconName; trigger?: ReactNode; role?: "menu" | "dialog"; side?: Side; align?: Align;
  command?: string; disabled?: boolean; small?: boolean; opened?: () => void; children: ReactNode;
}) {
  const [open, show] = useState(false);
  const anchor = useRef<HTMLButtonElement>(null);
  const id = useId();
  const [close] = useState(() => () => show(false));
  const toggle = () => {
    show(!open);
    if (!open) opened?.();
  };
  return <span className="popup" onKeyDown={event => {
    if (open || composing(event) || event.key !== "ArrowDown" && event.key !== "ArrowUp" || event.target !== anchor.current) return;
    event.preventDefault();
    event.stopPropagation();
    toggle();
  }}>
    {icon ? <IconButton ref={anchor} icon={icon} label={label} small={small} command={command} disabled={disabled} onClick={toggle}
      aria-haspopup={role} aria-expanded={open} aria-controls={open ? id : undefined} />
      : <Button ref={anchor} variant="ghost" command={command} disabled={disabled} onClick={toggle}
        aria-haspopup={role} aria-expanded={open} aria-controls={open ? id : undefined}>{trigger ?? label}<Icon name={side === "top" ? "up" : "down"} /></Button>}
    {open && <Closing value={close}>
      <Floating anchor={anchor} close={close} role={role} label={label} id={id} side={side} align={align}>{children}</Floating>
    </Closing>}
  </span>;
}

/// One act of a menu. The menu closes on the press unless the act is worth repeating (`keep`). A choice in force is `checked`.
export function MenuItem({ icon, children, trail, danger, checked, disabled, title, keep, act }: {
  icon?: IconName; children: ReactNode; trail?: ReactNode; danger?: boolean; checked?: boolean; disabled?: boolean; title?: string;
  keep?: boolean; act: () => void;
}) {
  const close = useContext(Closing);
  return <button type="button" className={danger ? "item danger" : "item"} role={checked === undefined ? "menuitem" : "menuitemcheckbox"} aria-checked={checked}
    tabIndex={-1} disabled={disabled} title={title} onClick={() => { if (!keep) close(); act(); }}
    onPointerMove={event => { if (document.activeElement !== event.currentTarget) event.currentTarget.focus({ preventScroll: true }); }}>
    {(icon || checked !== undefined) && <span className="lead">{icon ? <Icon name={icon} /> : checked && <Icon name="check" />}</span>}
    <span className="words">{children}</span>
    {(trail || icon && checked) && <span className="trail">{trail} {icon && checked && <Icon name="check" />}</span>}
  </button>;
}

/// Acts that belong together, set off by a hairline from the group before, under a name when the acts need one.
export function MenuGroup({ label, children }: { label?: string; children: ReactNode }) {
  return <div className="group" role="group" aria-label={label}>{label && <span className="name" aria-hidden="true">{label}</span>}{children}</div>;
}
