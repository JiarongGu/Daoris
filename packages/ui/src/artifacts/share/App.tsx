import type { RootProps } from "../../foundation/utils.ts";
import { CheckInput } from "../../foundation/Check.tsx";
import { useState, type ReactNode } from "react";
import { useAct } from "../core/act.ts";
import { formatBytes, hostOf } from "../core/format.ts";
import { Button, ConfirmButton, CopyButton, cx, Icon, IconButton, renderIcon, useSharedWords, type IconName, type IconSource, Badge } from "../core/foundation.ts";
import { Popover } from "../../navigation/overlay/Popover.tsx";
import type { When } from "../types.ts";
import { useArtifactWords } from "../words.tsx";
import "../core/parts.css";
import "./app.css";
import { Menu } from "../../navigation/overlay/Menu.tsx";
import { Segments } from "../../foundation/Segments.tsx";
import { Switch } from "../../forms/choice/Choice.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { NativeSelect } from "../../foundation/Input.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { Callout } from "../../foundation/Feedback.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import "./share.css";

export type CapabilityKind = "model" | "storage" | "connector" | "network" | "files" | "clipboard" | "camera" | "microphone" | "location";

/** 应用型产物想用到的一样本事。 */
export interface Capability {
  id: string;
  kind: CapabilityKind;
  label: string;
  /** 用来做什么，说给用户听。 */
  description?: string;
  state: "ask" | "allowed" | "denied";
  /** 没有它就跑不起来。 */
  required?: boolean;
  lastUsed?: When;
}

const capabilityIcons: Record<CapabilityKind, IconName> = {
  model: "sparkle", storage: "database", connector: "plug", network: "globe", files: "folder", clipboard: "clipboard", camera: "image", microphone: "microphone", location: "target",
};

export interface CapabilityGateProps extends RootProps<HTMLElement> {
  title: string;
  icon?: IconSource | undefined;
  capabilities: readonly Capability[];
  /** decisions 里 true 是允许。 */
  onDecide: (decisions: Record<string, boolean>, remember: boolean) => unknown;
  onCancel?: (() => void) | undefined;
  description?: ReactNode;
}

/** 应用第一次打开前的一页：它想用什么、为什么，由人逐项给。以前给过的才先开着。 */
export function CapabilityGate({ title, icon = "box", capabilities, onDecide, onCancel, description, className, style, ref }: CapabilityGateProps) {
  const t = useArtifactWords();
  const [given, setGiven] = useState<Record<string, boolean>>(() => Object.fromEntries(capabilities.map((item) => [item.id, item.state === "allowed"])));
  const [remember, setRemember] = useState(false);
  const act = useAct(onDecide);
  const lacking = capabilities.some((item) => item.required && !given[item.id]);
  return (
    <section style={style} ref={ref} aria-label={t.app.gate(title)} className={cx("du-artifacts-gate", className)}>
      <span className="du-artifacts-empty-icon">{renderIcon(icon, "xl")}</span>
      <h3>{t.app.gate(title)}</h3>
      <ul>
        {capabilities.map((item) => (
          <li key={item.id}>
            <Icon name={capabilityIcons[item.kind]} size="md" />
            <div><span>{item.label}{item.required && <Badge size="sm">{t.app.required}</Badge>}</span>{item.description && <small>{item.description}</small>}</div>
            <Switch label={item.label} checked={given[item.id] ?? false} disabled={act.busy} onChange={(on) => setGiven((old) => ({ ...old, [item.id]: on }))} />
          </li>
        ))}
      </ul>
      <label className="du-artifacts-gate-remember"><CheckInput checked={remember} onChange={setRemember} />{t.app.remember}</label>
      {(act.error ?? description) && <p role={act.error ? "alert" : undefined} data-problem={Boolean(act.error) || undefined}>{act.error ?? description}</p>}
      {lacking && <p role="status">{t.app.lacking}</p>}
      <div>
        {onCancel && <Button variant="ghost" disabled={act.busy} onClick={onCancel}>{t.app.later}</Button>}
        <Button variant="solid" busy={act.busy} disabled={lacking} onClick={() => void act.run(given, remember)}>{t.app.open}</Button>
      </div>
    </section>
  );
}

export interface CapabilityListProps extends RootProps {
  capabilities: readonly Capability[];
  onChange: (capability: Capability, allowed: boolean) => unknown;
  onReset?: (() => unknown) | undefined;
}

/** 侧栏里的权限清单，随时能改主意。 */
export function CapabilityList({ capabilities, onChange, onReset, className, style, ref }: CapabilityListProps) {
  const t = useArtifactWords();
  const act = useAct((work: () => unknown) => work());
  const [moving, setMoving] = useState<string>();
  if (capabilities.length === 0) return <Empty ref={ref} style={style} icon="shieldCheck" title={t.app.nothing} description={<p>{t.app.nothingText}</p>} />;
  return (
    <div ref={ref} style={style} className={cx("du-artifacts-capabilities", className)}>
      {act.error && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.error}</Callout>}
      <ul>
        {capabilities.map((item) => (
          <li key={item.id} data-off={item.state === "denied" || undefined}>
            <Icon name={capabilityIcons[item.kind]} size="md" />
            <div>
              <span>{item.label}</span>
              <small>{item.state === "ask" ? t.app.willAsk : item.state === "denied" ? t.app.denied : item.lastUsed !== undefined ? <>{t.app.used} <Timestamp at={item.lastUsed} /></> : item.description ?? t.app.allowed}</small>
            </div>
            <Switch label={item.label} checked={item.state === "allowed"} disabled={act.busy && moving === item.id} onChange={(on) => { setMoving(item.id); void act.run(() => onChange(item, on)); }} />
          </li>
        ))}
      </ul>
      {onReset && <Button size="sm" variant="ghost" icon="undo" onClick={() => void act.run(onReset)}>{t.app.reset}</Button>}
    </div>
  );
}

export interface StoredEntry {
  id: string;
  label: string;
  /** mine 只有自己看得到；shared 所有用这个应用的人共用。 */
  scope: "mine" | "shared";
  bytes: number;
  updatedAt?: When;
  /** 内容的前一小段。 */
  preview?: string;
}

export interface StoragePanelProps extends RootProps {
  entries: readonly StoredEntry[];
  /** 最多能存多少字节。 */
  quota?: number | undefined;
  onOpen?: ((entry: StoredEntry) => void) | undefined;
  onDelete?: ((entry: StoredEntry) => unknown) | undefined;
  onClear?: ((scope: "mine" | "shared") => unknown) | undefined;
  onExport?: (() => unknown) | undefined;
}

/** 应用存下的东西：自己的和大家共用的分开看，各清各的。 */
export function StoragePanel({ entries, quota, onOpen, onDelete, onClear, onExport, className, style, ref }: StoragePanelProps) {
  const t = useArtifactWords();
  const { locale } = useSharedWords();
  const [scope, setScope] = useState<"mine" | "shared">(entries.some((entry) => entry.scope === "mine") ? "mine" : "shared");
  const act = useAct((work: () => unknown) => work());
  const used = entries.reduce((sum, entry) => sum + entry.bytes, 0);
  const shown = entries.filter((entry) => entry.scope === scope);
  return (
    <div style={style} ref={ref} className={cx("du-artifacts-storage", className)}>
      {quota !== undefined && (
        <div className="du-artifacts-storage-used">
          <span>{t.app.usedOf(formatBytes(used, locale), formatBytes(quota, locale))}</span>
          <ProgressBar size="sm" max={1} label={t.app.space} value={used / quota} tone={used / quota > 0.9 ? "danger" : "accent"} />
        </div>
      )}
      <Segments size="sm" block label={t.app.whose} value={scope} onChange={setScope} options={[{ value: "mine", label: t.app.mine }, { value: "shared", label: t.app.shared }]} />
      {act.error && <Callout size="sm" tone="danger" onDismiss={act.clear}>{act.error}</Callout>}
      {shown.length === 0 ? <p className="du-artifacts-quiet">{t.app.noData}</p> : (
        <ul>
          {shown.map((entry) => (
            <li key={entry.id}>
              <div>
                {onOpen ? <button type="button" onClick={() => onOpen(entry)}>{entry.label}</button> : <span>{entry.label}</span>}
                {entry.preview && <code>{entry.preview}</code>}
                <small>{formatBytes(entry.bytes, locale)}{entry.updatedAt !== undefined && <> · <Timestamp at={entry.updatedAt} /></>}</small>
              </div>
              {onDelete && <IconButton icon="trash" label={t.app.deleteEntry(entry.label)} size="xs" onClick={() => void act.run(() => onDelete(entry))} />}
            </li>
          ))}
        </ul>
      )}
      <footer>
        {onExport && <Button size="sm" variant="ghost" icon="download" onClick={() => void act.run(onExport)}>{t.app.exportData}</Button>}
        {onClear && shown.length > 0 && <ConfirmButton size="sm" variant="ghost" icon="trash" confirmLabel={scope === "shared" ? t.app.clearShared : t.app.clearMine} onConfirm={() => void act.run(() => onClear(scope))}>{t.app.clear}</ConfirmButton>}
      </footer>
    </div>
  );
}

export interface LiveSource {
  id: string;
  label: string;
  icon?: IconSource;
  at?: When;
  error?: string;
}

export interface LiveStatusProps {
  /** fresh 是新的   refreshing 正在取   stale 旧了   failed 没取来，显示的是上次的   paused 停着 */
  state: "fresh" | "refreshing" | "stale" | "failed" | "paused";
  /** 上次取来的时间。 */
  at?: When | undefined;
  sources?: readonly LiveSource[] | undefined;
  onRefresh?: (() => unknown) | undefined;
  /** 多久自动取一次。 */
  interval?: string | undefined;
  intervals?: readonly { value: string; label: string }[] | undefined;
  onIntervalChange?: ((interval: string) => void) | undefined;
}

/** 接着真实数据的产物，数据新不新鲜。点开能看每个来源、手动刷新、改频率。 */
export function LiveStatus({ state, at, sources = [], onRefresh, interval, intervals, onIntervalChange }: LiveStatusProps) {
  const t = useArtifactWords();
  const act = useAct(onRefresh);
  const shown = act.busy ? "refreshing" : act.error ? "failed" : state;
  return (
    <Popover label={t.live.title} align="end" trigger={
      <button type="button" className="du-artifacts-live" data-state={shown}><i aria-hidden="true" /><span>{t.live[shown]}</span>{at !== undefined && shown !== "refreshing" && <Timestamp at={at} />}</button>
    }>
      <div className="du-artifacts-live-panel">
        {act.error && <Callout size="sm" tone="danger">{act.error}</Callout>}
        {sources.length > 0 && (
          <ul>
            {sources.map((source) => (
              <li key={source.id} data-problem={Boolean(source.error) || undefined}>
                {renderIcon(source.icon ?? "plug", "md")}<span>{source.label}{source.error && <small>{source.error}</small>}</span>{source.at !== undefined && <Timestamp at={source.at} />}
              </li>
            ))}
          </ul>
        )}
        <div>
          {intervals && interval !== undefined && onIntervalChange && <NativeSelect size="sm" label={t.live.every} value={interval} options={intervals} onChange={onIntervalChange} />}
          {onRefresh && <Button size="md" icon="refresh" busy={shown === "refreshing"} onClick={() => void act.run()}>{t.live.refresh}</Button>}
        </div>
      </div>
    </Popover>
  );
}

export interface LeaveDialogProps {
  /** 要去的地址。undefined 就是关着。 */
  address: string | undefined;
  onClose: () => void;
  onOpen: (address: string) => unknown;
  /** 以后去这个网站不再问。 */
  onTrust?: ((host: string) => void) | undefined;
}

/** 产物里点了对外的链接：先让人看清完整地址，再决定去不去。 */
export function LeaveDialog({ address, onClose, onOpen, onTrust }: LeaveDialogProps) {
  const t = useArtifactWords();
  const [trust, setTrust] = useState(false);
  const act = useAct(onOpen);
  const host = address ? hostOf(address) : "";
  const at = address?.indexOf(host) ?? -1;
  const go = async () => {
    if (!address) return;
    if (trust) onTrust?.(host);
    if (await act.run(address)) onClose();
  };
  return (
    <Dialog open={address !== undefined} onOpenChange={onClose} width="sm" title={t.leave.title} description={t.leave.text}
      footer={<><Button variant="ghost" onClick={onClose}>{t.leave.stay}</Button><Button variant="solid" end="external" busy={act.busy} onClick={() => void go()}>{t.leave.go}</Button></>}>
      <div className="du-artifacts-leave">
        <code>{address && at >= 0 ? <>{address.slice(0, at)}<b>{host}</b>{address.slice(at + host.length)}</> : address}</code>
        <CopyButton value={address ?? ""} />
      </div>
      {act.error && <Callout size="sm" tone="danger">{act.error}</Callout>}
      {onTrust && <label className="du-artifacts-gate-remember"><CheckInput checked={trust} onChange={setTrust} />{t.leave.trust(host)}</label>}
    </Dialog>
  );
}

export interface QuickExportProps {
  label?: string | undefined;
  formats: readonly { id: string; label: string; icon?: IconSource; description?: string; disabledReason?: string }[];
  onExport: (format: string) => unknown;
  /** 更多选项，打开完整的导出对话框。 */
  onMore?: (() => void) | undefined;
}

/** 一按就导出的下拉按钮，不需要选项时用它。 */
export function QuickExport({ label, formats, onExport, onMore }: QuickExportProps) {
  const t = useArtifactWords();
  const act = useAct(onExport);
  return (
    <Menu label={label ?? t.export.title} align="end" trigger={<Button size="sm" icon="download" end="chevronDown" busy={act.busy} hint={act.error}>{label ?? t.export.title}</Button>}
      entries={[...formats.map((format) => ({ ...format, onSelect: () => act.run(format.id) })), { type: "separator" }, onMore && { id: "more-options", label: t.export.more, icon: "sliders" as const, onSelect: onMore }]} />
  );
}
