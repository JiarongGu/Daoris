import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode, type ToggleEvent } from "react";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import "./menu.css";

/// One choice of a menu: what it is called, the sentence that says what it does, the heading it stands under (none, under the one before), and its press.
export type MenuItem = { label: string; tip?: string; group?: string; choose: () => void };

/// A button that opens its items over the window (the browser's top layer, so no card or scroller cuts them), each run of them under its group's heading as a
/// labelled group. Enter or Space opens it (a held key opens it once) and the focus goes to the list; the arrows move among the items, Enter chooses one, Esc
/// closes it and gives the focus back to the button, Tab closes it. Choosing an item is its press, after which the focus goes back to the button, whose owner moves
/// it on. It opens below the button, or above where there is no room, never past the window's edge; a scroll or a resize closes it.
export function Menu({ label, items, head }: { label: string; items: MenuItem[]; head?: ReactNode }) {
  const id = useId();
  const opener = useRef<HTMLButtonElement>(null);
  const list = useRef<HTMLElement>(null);
  const [open, setOpen] = useState(false);
  const entries = () => [...(list.current?.querySelectorAll<HTMLButtonElement>("[role=menuitem]") ?? [])];
  const groups = items.reduce<{ heading?: string; items: MenuItem[] }[]>((all, item) =>
    all.length > 0 && (!item.group || item.group === all[all.length - 1]!.heading) ? (all[all.length - 1]!.items.push(item), all) : [...all, { heading: item.group, items: [item] }], []);

  useEffect(() => {
    if (!open || !opener.current || !list.current) return;
    const at = opener.current.getBoundingClientRect(), box = list.current, gap = 4;
    const below = window.innerHeight - at.bottom - gap >= box.offsetHeight || at.top < box.offsetHeight + gap;
    box.style.top = `${below ? at.bottom + gap : at.top - gap - box.offsetHeight}px`;
    box.style.left = `${Math.max(gap, Math.min(at.left, window.innerWidth - box.offsetWidth - gap))}px`;
    box.focus();
    const close = () => box.hidePopover();
    window.addEventListener("resize", close);
    window.addEventListener("scroll", close, true);
    return () => { window.removeEventListener("resize", close); window.removeEventListener("scroll", close, true); };
  }, [open]);

  const toggled = (e: ToggleEvent<HTMLElement>) => {
    const shown = e.newState === "open";
    setOpen(shown);
    if (!shown && list.current?.contains(document.activeElement)) opener.current?.focus();   // Esc or a choice: the focus goes back to the button
  };
  const keys = (e: KeyboardEvent) => {
    if ((e.target as Element).closest("input, textarea")) {   // a field at the head of the list is typed in; the down arrow leaves it for the first item
      if (e.key === "ArrowDown") { e.preventDefault(); entries()[0]?.focus(); }
      return;
    }
    if (e.repeat) { e.preventDefault(); return; }   // a held key chooses once
    if (e.key === "Tab") { list.current?.hidePopover(); return; }
    const all = entries(), at = all.indexOf(document.activeElement as HTMLButtonElement);
    const to = e.key === "ArrowDown" ? at + 1 : e.key === "ArrowUp" ? (at < 0 ? all.length : at) - 1 : e.key === "Home" ? 0 : e.key === "End" ? all.length - 1 : null;
    if (to === null || all.length === 0) return;
    e.preventDefault();
    all[(to + all.length) % all.length]?.focus();
  };
  return (
    <>
      <Button ref={opener} aria-haspopup="menu" aria-expanded={open} popoverTarget={id} onKeyDown={(e) => { if (e.repeat) e.preventDefault(); }}>
        <Text>{label}</Text><Icon name="chevron" tone="menu-chevron" />
      </Button>
      <Box id={id} className="menu-list" role="menu" label={label} popover="auto" tabIndex={-1} reference={list} onToggle={toggled} onKeyDown={keys}>
        {head ? <Box className="menu-head">{head}</Box> : null}
        {groups.map((group, g) => (
          <Box key={g} className="menu-group" role="group" label={group.heading}>
            {group.heading ? <Text tone="faint">{group.heading}</Text> : null}
            {group.items.map((item, n) => (
              <Button key={n} variant="ghost" role="menuitem" title={item.tip} aria-description={item.tip}
                onClick={() => { list.current?.hidePopover(); item.choose(); }}>{item.label}</Button>
            ))}
          </Box>
        ))}
      </Box>
    </>
  );
}
