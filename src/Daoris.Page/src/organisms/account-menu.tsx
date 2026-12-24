import { Button, Empty, Icon, Text } from "@daoris/ui/foundation";
import { Menu, MenuItem, MenuSeparator } from "@daoris/ui/navigation";
import { pressAccount, refreshable, refreshAll } from "../core/accounts.ts";
import { needsPerson } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { IconButton } from "../atoms/button.tsx";
import { AccountState, siteName } from "../molecules/account.tsx";
import { Feedback } from "../molecules/press.tsx";

/// Every enabled account on one line, each leading to its place in Settings. They are read again each time it opens.
export const AccountMenu = part(function AccountMenu({ store, manage, visit }: { store: Store; manage: (target: string) => void; visit: (target: string) => void }) {
  const row = store.read().rows.get("accounts");
  if (!row) return null;
  const active = row.providers?.flatMap(p => p.accounts.flatMap(item => item.enabled ? [{ provider: p.provider, place: item.site && siteName(p, item.site), item }] : [])) ?? [];
  const waiting = active.filter(({ item }) => needsPerson(item)).length;
  return <Box layout="split">
    <Menu side="top" label={waiting ? `${ui("accounts.title")} · ${ui("needsYou")} ${waiting}` : ui("accounts.title")} onOpenChange={open => { if (open) void pressAccount(store, "inspect"); }}
      trigger={<Button variant="ghost" icon="person" trailing="chevronUp" data-command="accountMenu">{ui("accounts.title")}{" "}
        {waiting ? <Text tone="warning"><Icon name="alert" size={14} /> {waiting}</Text> : active.length}</Button>}>
      {!active.length && <Empty size="line" title={ui("accounts.empty")} />}
      {active.map(({ provider, place, item }) => <MenuItem key={JSON.stringify([provider, item.name])} description={[provider, place].filter(Boolean).join(" · ")}
        trailing={<Box as="span" data-page-slot=""><AccountState item={item} brief /></Box>} onSelect={() => manage("account/" + provider + "/" + item.name)}>{item.name}</MenuItem>)}
      <MenuSeparator />
      <MenuItem icon="settings" onSelect={() => manage("accounts")}>{ui("accounts.manage")}</MenuItem>
      <MenuItem icon="refresh" keepOpen disabled={!refreshable(row.providers).length} onSelect={() => void refreshAll(store)}>{ui("accounts.refreshAll")}</MenuItem>
      <Feedback actions={store.actions} row="accounts" names={["inspect", "refresh"]} />
    </Menu>
    <Box layout="toolbar">
      <IconButton small icon="monitor" command="show-machine" label={ui("machine.title")} onClick={() => visit("machine")} />
      <IconButton small icon="gauge" command="show-usage" label={ui("usage.title")} onClick={() => visit("usage")} />
    </Box>
  </Box>;
});
