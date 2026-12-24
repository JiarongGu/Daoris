import { useEffect, useLayoutEffect, useRef } from "react";
import { along, composing } from "../core/keys.ts";
import { nearby, type Visit } from "../core/navigation.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Text } from "../atoms/text.tsx";
import { Entry } from "../molecules/entry.tsx";
import "./switcher.css";

/// Ctrl+Tab visits the selected entry when Ctrl comes up. Choosing Recent from File keeps the same list open until a press.
export const Switcher = part(function Switcher({ store, visit, open, show }: {
  store: Store; visit: Visit; open: boolean; show: (open: boolean) => void;
}) {
  const screen = store.read();
  const root = useRef<HTMLElement>(null), start = useRef(0), stepping = useRef(false);
  const saved = useRef<HTMLElement | null>(null);
  const entries = open ? nearby(screen, store.visited) : [];
  const selector = "[role=menuitem]";
  const items = () => [...root.current?.querySelectorAll<HTMLElement>(selector) ?? []];
  const close = (focus = true) => {
    stepping.current = false;
    show(false);
    if (focus) saved.current?.focus({ preventScroll: true });
  };
  const choose = (go: () => void) => { stepping.current = false; show(false); go(); };
  const focus = (at: number) => { const all = items(); if (all.length) all[(at + all.length) % all.length]?.focus(); };
  const step = (by: number) => focus(items().indexOf(document.activeElement as HTMLElement) + by);
  useLayoutEffect(() => {
    if (!open) return;
    saved.current = document.activeElement as HTMLElement;
    if (items().length) focus(stepping.current ? start.current : 0);
    else root.current?.focus();
  }, [open]);
  const keys = useRef({ press(_: KeyboardEvent) {}, release(_: KeyboardEvent) {} });
  keys.current = {
    press(event) {
      if (event.key !== "Tab" || !event.ctrlKey || event.altKey || event.metaKey || composing(event) || store.read().seeking) return;
      event.preventDefault();
      event.stopPropagation();
      if (!open && !nearby(store.read(), store.visited).length) return;
      stepping.current = true;
      if (open) return step(event.shiftKey ? -1 : 1);
      start.current = event.shiftKey ? -1 : 0;
      show(true);
    },
    release(event) {
      if (event.key !== "Control" || !stepping.current) return;
      stepping.current = false;
      const on = document.activeElement;
      if (on instanceof HTMLElement && items().includes(on)) on.click(); else close();
    },
  };
  useEffect(() => {
    const press = (event: KeyboardEvent) => keys.current.press(event), release = (event: KeyboardEvent) => keys.current.release(event);
    window.addEventListener("keydown", press, true);
    window.addEventListener("keyup", release, true);
    return () => {
      window.removeEventListener("keydown", press, true);
      window.removeEventListener("keyup", release, true);
    };
  }, []);
  useEffect(() => {
    if (!open) return;
    const away = (event: Event) => { if (event.type === "blur" || !root.current?.contains(event.target as Node)) { stepping.current = false; show(false); } };
    const left = (event: Event) => { if (event.target === window) away(event); };
    document.addEventListener("pointerdown", away);
    window.addEventListener("blur", left);
    return () => {
      document.removeEventListener("pointerdown", away);
      window.removeEventListener("blur", left);
    };
  }, [open]);
  if (!open) return null;
  return <Box region="switcher" reference={root} tabIndex={-1}
    onBlur={event => { if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) show(false); }}
    onKeyDown={event => {
      if (along(event, selector) || composing(event) || event.key !== "Escape") return;
      event.preventDefault();
      event.stopPropagation();
      close();
    }}>
    <Box region="switcher-menu" role="menu" label={ui("switch.recent")} layout="panel" fill="raised" shadow="floating">
      <Box padding="small"><Text tone="caption">{ui("switch.recent")}</Text></Box>
      {entries.length ? <Box role="group" label={ui("switch.recent")}>
        {entries.map(row => <Button key={row.id} role="menuitem" full variant="ghost" onClick={() => choose(() => visit(row.id))}>
          <Entry row={row} />
        </Button>)}
      </Box> : <Box padding="compact"><Text tone="muted">{ui("switch.none")}</Text></Box>}
    </Box>
  </Box>;
});
