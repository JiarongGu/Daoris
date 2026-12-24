import { DataPanel, UpcomingTimeline } from "@daoris/ui/data";
import { formatShare, ProgressRing } from "@daoris/ui/foundation";
import { Countdown, LimitMeter, tightest, type LimitWindow } from "@daoris/ui/operations";
import type { AccountView, ProviderView, ReportedAccount, UsageWindow } from "../gen/views.ts";
import { useClock } from "../core/age.ts";
import { ms } from "../core/chart.ts";
import { systemName } from "../core/overview.ts";
import { quotaWindow, severalIn, windowLength } from "../core/quota.ts";
import { needsPerson } from "../core/settings.ts";
import { lang, say, short, ui } from "../core/translate.ts";
import { resetsOf } from "../core/usage.ts";
import { Box } from "../atoms/box.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { Time } from "../atoms/time.tsx";

const known = ["allowed", "allowed_warning", "rejected"];
const quotaStatus = (value: string) => known.includes(value) ? say({ key: "accounts." + value }) : value;

/// The system an account lives at, by name.
export const siteName = (provider: ProviderView | undefined, id: string) => systemName(provider ? [provider] : [], id);

/// The figure as the provider gave it. Only one that reports a share is written as a percentage.
function amountOf({ quota: { utilization: value }, percent: share }: UsageWindow) {
  return value == null ? ui("views.unreported") : share ? ui("accounts.used", { value: formatShare(value, lang) }) : ui("accounts.utilization") + " " + String(value);
}

/// A provider's readings as the windows the components draw. The provider says how each stands: the figure alone never decides it.
export const limitsOf = ({ usage }: Pick<ReportedAccount, "usage">): LimitWindow[] => {
  const several = severalIn(usage.map(item => item.quota));
  return usage.map((item, i) => {
    const { window, status, utilization, overage, resets, blocks } = item.quota;
    return {
      id: window ?? String(i), label: quotaWindow(item.quota, several), used: utilization ?? undefined, value: amountOf(item), level: blocks ? "spent" : status === "allowed" ? "clear" : "close",
      state: [status !== "allowed" && quotaStatus(status), overage && ui("accounts.overage") + " · " + quotaStatus(overage)].filter(Boolean).join(" · ") || undefined,
      resetsAt: resets ?? undefined, length: windowLength(item.quota), readAt: item.at,
    };
  });
};

/// Everything known about what an account may still use. One with no reading says so: it is not an account with nothing used.
export function Allowances({ account }: { account: ReportedAccount }) {
  const { limit } = account, windows = limitsOf(account);
  return <>
    {limit && <Box layout="toolbar" data="turn-limit">
      <Text tone="attention"><Icon name="clock" /> {ui("usage.turnLimit")}</Text>
      <Time iso={limit.at} brief />
      <Text tone="caption">{limit.resets ? <Countdown to={limit.resets} prefix={time => ui("usage.resetsIn", { time })} /> : ui("usage.resetMissing")}</Text>
    </Box>}
    {(windows.length ? windows : [{ id: "", label: ui("accounts.usage") }]).map(window => <LimitMeter key={window.id} window={window} ahead={false} />)}
  </>;
}

/// When room comes back, across every provider: the work that waits for a limit and the work about to meet one both plan by it.
export function ResetHorizon({ providers }: { providers: readonly ProviderView[] }) {
  const now = useClock(), coming = resetsOf(providers).filter(reset => ms(reset.at) > now);
  return coming.length > 0 && <DataPanel title={ui("usage.horizon")}><UpcomingTimeline label={ui("usage.horizon")} now={now}
    items={coming.map(({ at, provider, accounts, blocked }) => ({
      key: provider + "/" + at, at, tone: blocked ? "warning" as const : "accent" as const, title: provider + (accounts.length > 1 ? " · " + ui("usage.shared") : ""),
      note: accounts.map(({ name, windows, turn }, i) => <Box key={i}>{[name ?? ui("usage.default"),
        ...windows.map(window => quotaWindow(window, severalIn(windows))), ...turn ? [ui("usage.turnLimit")] : []].join(" · ")}</Box>),
    }))} /></DataPanel>;
}

/// Where an account stands: what kind of news it is, a mark and a word.
export function standingOf(item: AccountView) {
  const { enabled, ready, busy, step, phase, limit, usage, problem } = item, waits = needsPerson(item);
  const until = limit?.resets ?? usage.find(u => u.quota.blocks)?.quota.resets;
  return {
    tone: !enabled ? "muted" : ready ? "ok" : waits || problem ? "attention" : "muted",
    icon: !enabled ? "idle" : ready ? "check" : waits || problem ? "alert" : phase === "limited" ? "clock" : "idle",
    words: !enabled ? ui("accounts.disabled") : busy && !step ? ui("accounts.reading")
      : phase === "limited" && until ? ui("accounts.until", { time: short(until) }) : say({ key: "accounts." + phase }),
  } as const;
}

/// The same in one line. In brief a ready one gives the window it will meet first instead, as a ring and a figure.
export function AccountState({ item, brief }: { item: AccountView; brief?: boolean }) {
  // A window that has reset since it was read no longer says how full the account is, and is passed over.
  const now = useClock(), fullest = tightest({ id: item.name, maker: "", windows: limitsOf(item).filter(window => window.used !== undefined) }, now);
  if (item.enabled && brief && item.ready && fullest && !item.busy)
    return <Text tone="muted"><ProgressRing role="meter" size={16} label={fullest.label} value={fullest.used! * 100} valueText={fullest.value} tone={fullest.level === "clear" ? "accent" : "warning"} />{" "}{fullest.value} · {fullest.label}</Text>;
  const { tone, icon, words } = standingOf(item);
  return <Text tone={tone}><Icon name={icon} />{" "}{words}</Text>;
}
