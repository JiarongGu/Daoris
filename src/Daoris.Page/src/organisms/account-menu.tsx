import { pressAccount, refreshable, refreshAll } from "../core/accounts.ts";
import { needsPerson } from "../core/settings.ts";
import type { Store } from "../core/store.ts";
import { ui } from "../core/translate.ts";
import { part } from "../core/view.ts";
import { Box } from "../atoms/box.tsx";
import { IconButton } from "../atoms/button.tsx";
import { MenuGroup, MenuItem, Popup } from "../atoms/floating.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { AccountState, siteName } from "../molecules/account.tsx";
import { Empty } from "../molecules/notice.tsx";
import { Feedback } from "../molecules/press.tsx";

/// Every enabled account on one line, each leading to its place in Settings.
export const AccountMenu = part(function AccountMenu({ store, manage, visit }: { store: Store; manage: (target: string) => void; visit: (target: string) => void }) {
  const row = store.read().rows.get("accounts");
  if (!row) return null;
  const active = row.providers?.flatMap(p => p.accounts.flatMap(item => item.enabled ? [{ provider: p.provider, place: item.site && siteName(p, item.site), item }] : [])) ?? [];
  const waiting = active.filter(({ item }) => needsPerson(item)).length;
  return <Box layout="split">
    <Popup label={waiting ? `${ui("accounts.title")} · ${ui("needsYou")} ${waiting}` : ui("accounts.title")} command="accountMenu" side="top" opened={() => void pressAccount(store, "inspect")}
      trigger={<><Icon name="person" />{ui("accounts.title")} {waiting ? <Text tone="attention"><Icon name="alert" /> {waiting}</Text> : active.length}</>}>
      <MenuGroup>
        {!active.length && <Box padding="compact"><Empty>{ui("accounts.empty")}</Empty></Box>}
        {active.map(({ provider, place, item }) => <MenuItem key={JSON.stringify([provider, item.name])} trail={<AccountState item={item} brief />}
          act={() => manage("account/" + provider + "/" + item.name)}><Text tone="strong">{item.name}</Text> <Text tone="caption">{[provider, place].filter(Boolean).join(" · ")}</Text></MenuItem>)}
      </MenuGroup>
      <MenuGroup>
        <MenuItem icon="settings" act={() => manage("accounts")}>{ui("accounts.manage")}</MenuItem>
        <MenuItem icon="refresh" keep disabled={!refreshable(row.providers).length} act={() => void refreshAll(store)}>{ui("accounts.refreshAll")}</MenuItem>
      </MenuGroup>
      <Feedback actions={store.actions} row="accounts" names={["inspect", "refresh"]} />
    </Popup>
    <Box layout="toolbar">
      <IconButton small icon="monitor" command="show-machine" label={ui("machine.title")} onClick={() => visit("machine")} />
      <IconButton small icon="gauge" command="show-usage" label={ui("usage.title")} onClick={() => visit("usage")} />
    </Box>
  </Box>;
});
