import type { AccountView, SharedReset, UsageWindow } from "../gen/views.ts";
import { lang, say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Text } from "../atoms/text.tsx";
import { Age, Time } from "../atoms/time.tsx";
import { Meter } from "../atoms/meter.tsx";

function quotaStatus(value: string) {
  return ["allowed", "allowed_warning", "rejected"].includes(value) ? say({ key: "accounts." + value }) : value;
}

function Usage({ item: { at, quota, percent }, shared }: { item: UsageWindow; shared: SharedReset[] }) {
  const { utilization: value, overage, resets } = quota;
  const label = quota.window ?? ui("accounts.usage");
  const amount = value == null ? undefined : percent ? new Intl.NumberFormat(lang, { style: "percent" }).format(value)
    : ui("accounts.utilization") + " " + String(value);
  return <Box layout="stack">
    <Box layout="split">
      <Text tone="strong">{label} · {quotaStatus(quota.status)}</Text>
      <Text>{amount ?? ui("views.unreported")}</Text>
    </Box>
    {value != null && <Meter label={label} value={value} text={amount!} />}
    <Box layout="toolbar">
      {overage && <Text tone="muted">{ui("accounts.overage")} · {quotaStatus(overage)}</Text>}
      {!resets ? <Text tone="muted">{ui("usage.resetMissing")}</Text> :
        !shared.some(r => r.at === resets) && <Text tone="muted">{ui("accounts.reset")} <Time iso={resets} /></Text>}
      <Text tone="caption">{ui("accounts.reported")} <Time iso={at} /> · <Age iso={at} /></Text>
    </Box>
  </Box>;
}

export function Resets({ shared }: { shared: SharedReset[] }) {
  return shared.map(({ at, accounts }) => <Box key={at} layout="toolbar" data="shared-reset">
    <Text tone="strong">{ui("usage.shared")} · {accounts.map(name => name ?? ui("usage.default")).join(", ")}</Text>
    <Time iso={at} />
  </Box>);
}

export function Allowances({ usage, shared }: { usage: UsageWindow[]; shared: SharedReset[] }) {
  return usage.length ? usage.map((item, i) => <Usage key={i} item={item} shared={shared} />)
    : <Text tone="caption">{ui("accounts.usage")} · {ui("views.unreported")}</Text>;
}

export function AccountSummary({ item, order, shared }: { item: AccountView; order: number; shared: SharedReset[] }) {
  return <>
    <Box layout="split">
      <Text tone="strong">{order} · {item.name}</Text>
      <Text tone={item.ready ? "live" : "wait"}>{say({ key: "accounts." + item.phase })}</Text>
    </Box>
    <Box layout="toolbar">
      <Text>{ui("accounts.identity")} · {item.identity ?? ui("views.unreported")}</Text>
      <Text tone="muted">{ui(!item.enabled ? "accounts.disabled" : item.ready ? "accounts.ready" : "accounts.enabled")}</Text>
      {item.busy && !item.prompt && <Text tone="muted">{ui("accounts.reading")}</Text>}
    </Box>
    <Allowances usage={item.usage} shared={shared} />
    {item.problem && <Text tone="warning">{say(item.problem)}</Text>}
    {item.readAt && <Text tone="caption">{ui(item.problem ? "accounts.stale" : "accounts.readAt")} <Age iso={item.readAt} /></Text>}
  </>;
}
