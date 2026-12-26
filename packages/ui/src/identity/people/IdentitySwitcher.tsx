import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import type { Identity, IdentityHandlers, Invitation } from "../core/types.ts";
import { concealHandle } from "../core/secret.ts";
import { useAccessSettings } from "../Settings.tsx";
import { useReport } from "../parts/act.ts";
import { Trouble } from "../parts/Bits.tsx";
import { Avatar, type AvatarSize, Counter, Icon, Menu, MenuItem, MenuRadioGroup, MenuRadioItem, MenuSection, MenuSeparator, Spinner, cx } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/people.css";

/** 人是圆的，组织是方的。 */
export function IdentityMark({ identity, size = "sm", className, style, ref }: { identity: Pick<Identity, "name" | "kind" | "picture" | "icon">; size?: AvatarSize } & RootProps<HTMLSpanElement>) {
  return <Avatar ref={ref} className={className} style={style} name={identity.name} src={identity.picture} icon={identity.icon} size={size} shape={identity.kind === "personal" ? "circle" : "square"} decorative />;
}

export interface IdentitySwitcherProps extends Pick<IdentityHandlers, "onSwitch" | "onVerify" | "onAccept" | "onManage" | "onAdd" | "onSignOut">, RootProps<HTMLSpanElement> {
  identities: readonly Identity[];
  current: string;
  invitations?: readonly Invitation[];
  /** 只有头像，用在收窄的侧栏。 */
  compact?: boolean;
  /** 添在菜单里的其他项，例如外观、帮助。用 Navigation 的菜单项写。 */
  children?: ReactNode;
  side?: "top" | "bottom";
}

/** 窗口角上的那一个：现在是谁，换成谁，还有退出。待接受的邀请也在这里提醒。 */
export function IdentitySwitcher({ identities, current, invitations = [], compact, children, side = "top", className, style, ref, ...acts }: IdentitySwitcherProps) {
  const { words, conceal } = useAccessSettings(), w = words.identity, report = useReport<IdentityHandlers>(acts), now = identities.find((one) => one.id === current);
  const handle = (text: string | undefined) => (text && conceal ? concealHandle(text) : text);
  const say = (one: Identity) => [one.kind === "personal" ? handle(one.handle) : one.role, one.plan].filter(Boolean).join(" · ");
  const others = invitations.length + identities.filter((one) => one.id !== current).reduce((sum, one) => sum + (one.unread ?? 0), 0);
  const switching = report.busy("switch");
  return (
    <span style={style} ref={ref} className={cx("du-identity-switcher", className)}>
      <Menu side={side} align="start" label={w.menu} trigger={(
        <button type="button" className="du-identity-switch" data-compact={compact || undefined} aria-label={now ? w.current(now.name) : w.menu} aria-busy={switching || undefined}>
          {now ? <IdentityMark identity={now} /> : <Icon name="person" size="lg" />}
          {!compact && <><span className="du-identity-switch-words"><strong>{now?.name ?? w.signedOut}</strong>{now && <small>{say(now)}</small>}</span>{switching ? <Spinner size="sm" /> : <Icon name="chevronUpDown" size="sm" />}</>}
          {others > 0 && <Counter value={others} strong tone="accent" label={w.elsewhere(others)} />}
        </button>
      )}>
        {(["personal", "organization"] as const).map((kind) => {
          const list = identities.filter((one) => one.kind === kind);
          return list.length > 0 && (
            <MenuRadioGroup key={kind} label={w[kind]} value={current} onChange={(identity) => {
              const target = identities.find((one) => one.id === identity);
              report.send(target?.blocked ? "onVerify" : "onSwitch", [identity], "switch");
            }}>
              {list.map((one) => <MenuRadioItem key={one.id} value={one.id} icon={<IdentityMark identity={one} size="xs" />} description={one.blocked ?? say(one)}
                end={one.blocked ? <Icon name="lock" /> : one.unread ? <Counter value={one.unread} label={w.unread(one.unread)} /> : undefined}>{one.name}</MenuRadioItem>)}
            </MenuRadioGroup>
          );
        })}
        {invitations.length > 0 && report.takes("onAccept") && (
          <MenuSection label={w.invitations}>
            {invitations.map((one) => <MenuItem key={one.id} icon={<Icon name="mail" />} description={one.from && w.from(one.from)} onSelect={() => report.send("onAccept", [one.id], "switch")}>{w.accept(one.organization)}</MenuItem>)}
          </MenuSection>
        )}
        {(report.takes("onManage") || report.takes("onAdd")) && <MenuSeparator />}
        {now && report.takes("onManage") && <MenuItem icon={<Icon name="settings" />} onSelect={() => report.send("onManage", [now.id], "switch")}>{w.manage}</MenuItem>}
        {report.takes("onAdd") && <MenuItem icon={<Icon name="plus" />} onSelect={() => report.send("onAdd", [], "switch")}>{w.add}</MenuItem>}
        {children}
        {now && report.takes("onSignOut") && <><MenuSeparator /><MenuItem icon={<Icon name="logout" />} onSelect={() => report.send("onSignOut", [now.id], "switch")}>{w.signOut}</MenuItem></>}
      </Menu>
      <Trouble of={report} at="switch" />
    </span>
  );
}
