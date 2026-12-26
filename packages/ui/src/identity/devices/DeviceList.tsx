// 登录着的设备。眼前这台排最前，等着进来的先问，很久没用的收起来。
import type { Device, DeviceEvent, DeviceKind, Report } from "../core/types.ts";
import { toTime } from "../core/time.ts";
import { useAccessClock, useAccessWords } from "../settings.tsx";
import { useReport, type Reporting } from "../parts/act.ts";
import { Item, ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { Badge, Button, Disclosure, Icon, IconButton, InlineEdit, Menu, Timestamp, useConfirm, type MenuEntry, extendIcons, type IconSize } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/devices.css";

const DeviceGlyph = extendIcons({
  laptop: "M4.6 4.4h10.8a.9.9 0 0 1 .9.9v7.5H3.7V5.3a.9.9 0 0 1 .9-.9ZM2 15.4h16M8.4 12.9v.3h3.2v-.3",
  server: "M4 3.6h12v5.2H4ZM4 11.2h12v5.2H4ZM6.6 6.2h.01M6.6 13.8h.01M9.4 6.2h4M9.4 13.8h4",
});

export function DeviceMark({ kind, size = "lg" }: { kind: DeviceKind; size?: IconSize }) {
  return <span className="du-identity-glyph"><DeviceGlyph name={kind === "browser" ? "globe" : kind === "desktop" ? "monitor" : kind === "other" ? "plug" : kind} size={size} /></span>;
}

const DAY = 86_400_000;

export interface DeviceListProps {
  devices: readonly Device[];
  onEvent: Report<DeviceEvent>;
  /** 可以添加新设备。 */
  addable?: boolean;
  /** 多少天没用就收起来，默认 30。 */
  quietAfter?: number;
}

export function DeviceList({ devices, onEvent, addable, quietAfter = 30 }: DeviceListProps) {
  const w = useAccessWords().devices, report = useReport(onEvent), now = useAccessClock(), [ask, question] = useConfirm();
  const asking = devices.filter((one) => one.state === "pending"), rest = devices.filter((one) => one.state !== "pending");
  const old = (one: Device) => !one.current && one.state === "offline" && now - (toTime(one.seenAt) ?? now) > quietAfter * DAY;
  const awake = rest.filter((one) => !old(one)).sort((a, b) => Number(!!b.current) - Number(!!a.current)), asleep = rest.filter(old);
  const others = rest.filter((one) => !one.current && !one.managed && one.state !== "blocked" && (one.can?.includes("sign-out") ?? true)), running = others.reduce((sum, one) => sum + (one.running ?? 0), 0);
  const leave = (one: Device) => void ask({ title: w.signOutAsk(one.name), description: one.running ? w.runningThere(one.running) : w.signOutDetail, confirmLabel: w.signOut, tone: "danger", onConfirm: () => report.send({ type: "sign-out", device: one.id }, one.id) });
  const row = (one: Device) => <DeviceRow key={one.id} device={one} report={report} onLeave={() => leave(one)} />;
  return (
    <Panel title={w.title} description={w.detail} actions={<>
      {others.length > 1 && <Button size="sm" variant="ghost" busy={report.busy("others")} onClick={() => void ask({ title: w.signOutOthersAsk(others.length), description: running ? w.runningThere(running) : w.signOutDetail, confirmLabel: w.signOutOthers, tone: "danger", onConfirm: () => report.send({ type: "sign-out-others", devices: others.map((one) => one.id) }, "others") })}>{w.signOutOthers}</Button>}
      {addable && <Button size="sm" icon="plus" busy={report.busy("add")} onClick={() => report.send({ type: "add" }, "add")}>{w.add}</Button>}
    </>}>
      <Trouble of={report} at="others" /><Trouble of={report} at="add" />
      {asking.length > 0 && (
        <ul className="du-identity-list du-identity-knocks" aria-label={w.asking}>
          {asking.map((one) => (
            <Item key={one.id} mark={<DeviceMark kind={one.kind} />} title={<span>{w.wantsIn(one.name)}</span>} description={[one.system, one.place, one.seenAt !== undefined && <Timestamp at={one.seenAt} />]}
              below={<><span className="du-identity-note">{w.onlyIfYou}</span><Trouble of={report} at={one.id} /></>}
              side={<><Button size="sm" disabled={report.busy(one.id)} onClick={() => report.send({ type: "deny", device: one.id }, one.id)}>{w.deny}</Button><Button size="sm" variant="solid" busy={report.busy(one.id)} onClick={() => report.send({ type: "approve", device: one.id }, one.id)}>{w.approve}</Button></>} />
          ))}
        </ul>
      )}
      <ul className="du-identity-list">{awake.map(row)}</ul>
      {asleep.length > 0 && <Disclosure title={w.asleep(asleep.length, quietAfter)}><ul className="du-identity-list">{asleep.map(row)}</ul></Disclosure>}
      {question}
    </Panel>
  );
}

function DeviceRow({ device, report, onLeave }: { device: Device; report: Reporting<DeviceEvent>; onLeave: () => void }) {
  const words = useAccessWords(), w = words.devices, { id, state } = device, may = (type: DeviceEvent["type"]) => device.can?.includes(type) ?? !device.managed;
  const entries: MenuEntry[] = [
    ...(may("trust") && !device.current && state !== "blocked" ? [{ id: "trust", label: w.trust, description: w.trustDetail, checked: !!device.trusted, onSelect: () => report.send({ type: "trust", device: id, on: !device.trusted }, id) }] : []),
    ...(may("sign-out") && !device.current && state !== "blocked" ? [{ type: "separator" as const }, { id: "sign-out", label: w.signOut, icon: <Icon name="logout" />, danger: true, onSelect: onLeave }] : []),
  ];
  return (
    <Item mark={<DeviceMark kind={device.kind} />} quiet={state === "blocked"} aria-current={device.current || undefined}
      title={may("rename") ? <InlineEdit value={device.name} label={w.name} onCommit={(name: string) => (name ? report.send({ type: "rename", device: id, name }, id) : false)} /> : <span>{device.name}</span>}
      tags={<>{device.current && <Badge size="sm" tone="accent">{w.here}</Badge>}{device.trusted && !device.current && <Badge size="sm" icon="shieldCheck">{w.trusted}</Badge>}{device.managed && <ManagedMark managed={device.managed} />}</>}
      description={[device.system, device.place, state === "online" || device.current ? w.online : state === "blocked" ? w.blocked : device.seenAt !== undefined && <>{w.seen} <Timestamp at={device.seenAt} /></>, !!device.running && w.running(device.running), !!device.abilities?.length && words.common.list(device.abilities)]}
      below={<Trouble of={report} at={id} />}
      side={state === "blocked" ? may("unblock") && <Button size="sm" busy={report.busy(id)} onClick={() => report.send({ type: "unblock", device: id }, id)}>{w.unblock}</Button>
        : entries.length > 0 && <Menu label={w.more(device.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(device.name)} busy={report.busy(id)} />} />} />
  );
}
