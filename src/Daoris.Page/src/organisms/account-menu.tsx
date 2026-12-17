import { useEffect, useLayoutEffect, useRef, useState } from "react";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Heading, Text } from "../atoms/text.tsx";
import { AccountSummary } from "../molecules/account.tsx";
import { Feedback } from "../molecules/press.tsx";
import "./account-menu.css";

export function AccountMenu({ store, manage }: { store: Store; manage: () => void }) {
  const [open, toggle] = useState(false);
  const bar = useRef<HTMLElement>(null);
  const row = store.read().rows.get("accounts");
  const active = row?.providers?.flatMap(p => p.accounts.flatMap((item, index) =>
    item.enabled ? [{ provider: p.provider, item, order: index + 1 }] : [])) ?? [];
  useLayoutEffect(() => {
    if (!open) return;
    bar.current?.querySelector<HTMLElement>("[role=menuitem]")?.focus();
    void store.actions.run("accounts", row?.version ?? 0, "inspect");
  }, [open, store]);
  useEffect(() => {
    if (!open) return;
    const close = (event: PointerEvent) => { if (!bar.current?.contains(event.target as Node)) toggle(false); };
    document.addEventListener("pointerdown", close);
    return () => document.removeEventListener("pointerdown", close);
  }, [open]);
  if (!row) return null;
  return <Box region="account-bar" reference={bar} layout="toolbar" fill="page" edge="top"
    onBlur={event => { if (event.relatedTarget && !event.currentTarget.contains(event.relatedTarget)) toggle(false); }}
    onKeyDown={event => {
      if (event.nativeEvent.isComposing || event.keyCode === 229) return;
      if (event.key === "Escape" && open) {
        toggle(false);
        bar.current?.querySelector("button")?.focus();
      }
      if (!["ArrowUp", "ArrowDown", "Home", "End"].includes(event.key)) return;
      event.preventDefault();
      if (!open) { toggle(true); return; }
      const items = [...event.currentTarget.querySelectorAll<HTMLElement>("[role=menuitem]:enabled")];
      const index = items.indexOf(event.target as HTMLElement);
      const next = event.key === "Home" ? 0 : event.key === "End" ? items.length - 1
        : (index + (event.key === "ArrowUp" ? -1 : 1) + items.length) % items.length;
      items[next]?.focus();
    }}>
    <Button variant="ghost" command="accountMenu" aria-controls="account-menu" aria-haspopup="menu" aria-expanded={open}
      onClick={() => toggle(!open)}>{ui("accounts.title")} · {active.length}</Button>
    {open && <Box region="account-menu" id="account-menu" role="menu" label={ui("accounts.title")}
      layout="panel" shadow="floating">
      <Button role="menuitem" onClick={() => { toggle(false); manage(); }}>{ui("accounts.manage")}</Button>
      {!active.length && <Text tone="muted">{ui("accounts.empty")}</Text>}
      {active.map(({ provider, item, order }) => <Box key={JSON.stringify([provider, item.name])} layout="stack" edge="bottom" padding="compact">
        <Heading level={3}>{provider}</Heading>
        <AccountSummary item={item} order={order} />
        <Button role="menuitem" variant="ghost" disabled={item.busy || !item.canConnect}
          onClick={() => void store.actions.run("accounts", row.version, "refresh", { provider, account: item.name })}>
          {ui("press.refresh")} · {item.name}
        </Button>
      </Box>)}
      <Feedback actions={store.actions} row="accounts" names={["inspect", "refresh"]} />
    </Box>}
  </Box>;
}
