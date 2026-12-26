// 从别的设备接着看、接着说。谁连着、各自能做到哪一步、断了怎么办，都摆在明处。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState, type ReactNode } from "react";
import { useClock, useWords } from "../Settings.tsx";
import type { Handled, LinkState, Pairing, RemoteDevice, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Card, CountdownText, Elapsed, Problem, When } from "../parts/Bits.tsx";
import { Button, CopyButton, Icon, Menu, Switch, Badge, extendIcons } from "../parts/shared.ts";
import "../base.css";
import "./remote.css";

const DeviceGlyph = extendIcons({
  watch: "M7 5.6h6a1.4 1.4 0 0 1 1.4 1.4v6a1.4 1.4 0 0 1-1.4 1.4H7A1.4 1.4 0 0 1 5.6 13V7A1.4 1.4 0 0 1 7 5.6ZM7.6 5.4l.5-2.6h3.8l.5 2.6M7.6 14.6l.5 2.6h3.8l.5-2.6M10 8.2V10l1.2.9",
});

const DeviceIcon = ({ kind }: { kind: RemoteDevice["kind"] }) => <DeviceGlyph name={kind === "desktop" ? "monitor" : kind === "web" ? "globe" : kind} size="md" />;

const reaches = ["view", "steer", "full"] as const;

export interface LinkBannerProps extends RootProps {
  link: LinkState;
  onRetry?: () => Handled;
  /** 连不上时改在这里继续。 */
  onLocal?: () => Handled;
}

/** 和远处断开时才出现的一条。说清楚话有没有丢、什么时候再试。连着的时候什么都不画。 */
export function LinkBanner({ link, onRetry, onLocal, className, style, ref }: LinkBannerProps) {
  const words = useWords(), w = words.remote, act = useAct(), now = useClock();
  if (link.state === "online") return null;
  const tone: Tone = link.state === "offline" ? "danger" : link.state === "retrying" ? "warning" : "neutral";
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-link", className)} data-tone={tone} role="status">
      <Icon name={link.state === "offline" ? "alert" : "refresh"} size="md" spin={link.state !== "offline"} />
      <span>
        <strong>{w.links[link.state]}</strong>
        {link.error ? <span>{link.error}</span> : link.attempt ? <span>{w.attempt(link.attempt)}</span> : null}
        {link.nextAt !== undefined && <span><CountdownText to={link.nextAt} prefix={w.again} /></span>}
        {link.state === "offline" && link.since !== undefined && <span>{w.since} <Elapsed from={link.since} to={now} /></span>}
        {!!link.queued && <span>{w.queued(link.queued)}</span>}
      </span>
      <div className="du-operations-acts">
        {onLocal && link.state === "offline" && <Button size="sm" busy={act.busy === "local"} onClick={() => act.run("local", onLocal)}>{w.local}</Button>}
        {onRetry && link.state !== "connecting" && <Button size="sm" busy={act.busy === "retry"} onClick={() => act.run("retry", onRetry)}>{w.retryNow}</Button>}
      </div>
      <Problem onClose={act.clear}>{act.error}</Problem>
    </div>
  );
}

export interface PairingCardProps extends RootProps {
  pairing: Pairing;
  /** 二维码。这里不生成，由宿主画好放进来。 */
  picture?: ReactNode;
  onRenew?: () => Handled;
}

/** 配对码。过期就变灰，按一下换新的；不会自己换，免得正照着输时突然变了。 */
export function PairingCard({ pairing, picture, onRenew, className, style, ref }: PairingCardProps) {
  const words = useWords(), w = words.remote, act = useAct(), code = [...pairing.code];
  const [old, setOld] = useState<string>(), expired = old === pairing.code;
  const half = code.length > 5 ? Math.ceil(code.length / 2) : code.length;
  return (
    <div style={style} ref={ref} className={cx("du-operations du-operations-pairing", className)}>
      {picture && <div className="du-operations-pairing-picture">{picture}</div>}
      <div>
        <p className="du-operations-quiet">{w.pairDetail}</p>
        <div className="du-operations-code" data-old={expired || undefined} role="img" aria-label={w.codeIs(code.join(" "))}>{code.map((one, at) => <span key={at} data-gap={at === half || undefined}>{one}</span>)}</div>
        <div className="du-operations-acts">
          {!expired && <CopyButton value={pairing.code} variant="outline">{w.copyCode}</CopyButton>}
          {!expired && pairing.link && <CopyButton value={pairing.link} variant="ghost">{w.copyLink}</CopyButton>}
          {pairing.expiresAt !== undefined && <span className="du-operations-quiet">{expired ? w.expired : <CountdownText key={pairing.code} to={pairing.expiresAt} prefix={w.expires} onDone={() => setOld(pairing.code)} />}</span>}
          {onRenew && <Button size="sm" variant={expired ? "solid" : "ghost"} icon="refresh" busy={act.busy === "renew"} onClick={() => act.run("renew", onRenew)}>{w.renew}</Button>}
        </div>
        <Problem onClose={act.clear}>{act.error}</Problem>
      </div>
    </div>
  );
}

export interface RemotePanelProps extends RootProps<HTMLElement> {
  on: boolean;
  onToggle?: (on: boolean) => Handled;
  devices: readonly RemoteDevice[];
  pairing?: Pairing;
  picture?: ReactNode;
  onRenew?: () => Handled;
  /** 要一个新的配对码。 */
  onPair?: () => Handled;
  onReach?: (device: string, reach: RemoteDevice["reach"]) => Handled;
  onRemove?: (device: string) => Handled;
}

export function RemotePanel({ on, onToggle, devices, pairing, picture, onRenew, onPair, onReach, onRemove, className, style, ref }: RemotePanelProps) {
  const words = useWords(), w = words.remote, act = useAct();
  return (
    <Card className={className} style={style} ref={ref} title={w.title} description={on ? w.on(devices.filter((one) => !one.own && one.state !== "offline").length) : w.off} icon="link"
      actions={onToggle && <Switch aria-label={w.title} checked={on} onChange={(next: boolean) => {
        const answer = onToggle(next);
        if (!(answer instanceof Promise)) return undefined;
        act.run("toggle", () => answer);
        return answer;
      }} />}>
      <div className="du-operations-stack">
        {on && pairing && <PairingCard pairing={pairing} picture={picture} {...(onRenew ? { onRenew } : {})} />}
        {on && devices.length > 0 && (
          <ul className="du-operations-devices" aria-label={w.devices}>
            {devices.map((device) => (
              <li key={device.id} data-state={device.state}>
                <span className="du-operations-device-mark"><DeviceIcon kind={device.kind} /><i title={w.states[device.state]} /></span>
                <span className="du-operations-device-words">
                  <span>{device.name}{device.own && <Badge>{w.own}</Badge>}</span>
                  <small>{w.kinds[device.kind]} · {device.state === "active" ? w.states.active : device.seenAt !== undefined ? <>{w.seen} <When at={device.seenAt} /></> : w.states[device.state]}{device.description && ` · ${device.description}`}</small>
                </span>
                {device.own ? null : onReach || onRemove ? (
                  <Menu label={w.reachOf(device.name)} align="end" trigger={<Button size="sm" variant="ghost" end="chevronDown" busy={act.busy === device.id}>{w.reaches[device.reach]}</Button>} entries={[
                    ...(onReach ? reaches.map((reach) => ({ id: reach, label: w.reaches[reach], description: w.reachDetails[reach], checked: device.reach === reach, onSelect: () => { if (reach !== device.reach) act.run(device.id, () => onReach(device.id, reach)); } })) : []),
                    { type: "separator" as const },
                    ...(onRemove ? [{ id: "remove", label: w.remove, icon: <Icon name="logout" />, danger: true, onSelect: () => act.run(device.id, () => onRemove(device.id)) }] : []),
                  ]} />
                ) : <span className="du-operations-quiet">{w.reaches[device.reach]}</span>}
              </li>
            ))}
          </ul>
        )}
        {on && !pairing && onPair && <div><Button size="sm" icon="plus" busy={act.busy === "pair"} onClick={() => act.run("pair", onPair)}>{w.pair}</Button></div>}
        {!on && <p className="du-operations-quiet">{w.offDetail}</p>}
        <Problem onClose={act.clear}>{act.error}</Problem>
      </div>
    </Card>
  );
}
