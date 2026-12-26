import type { RootProps } from "../../foundation/utils.ts";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useState } from "react";
import type { FieldSpec, Identity, IdentityAct, IdentityHandlers, Invitation } from "../core/types.ts";
import { toTime } from "../core/time.ts";
import { useAccessClock, useAccessWords } from "../settings.tsx";
import { handlerOf, useReport, type HandlerArgs } from "../parts/act.ts";
import { Emblem, Handle, Item, ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { FormDialog } from "../parts/fields.tsx";
import { Badge, Button, Icon, IconButton, Menu, Timestamp, useConfirm, type MenuEntry } from "../parts/shared.ts";
import { IdentityMark } from "./IdentitySwitcher.tsx";
import "../styles/base.css";
import "../styles/people.css";

export interface IdentityListProps extends Omit<IdentityHandlers, "onAdd">, RootProps<HTMLElement> {
  identities: readonly Identity[];
  current: string;
  invitations?: readonly Invitation[];
  /** 新建组织时要填的。和 onCreate 一起给才有“新建组织”。 */
  createFields?: readonly FieldSpec[];
}

/** 自己的身份与参加的组织。切换、设为默认、离开、接受邀请都在这里。 */
export function IdentityList({ identities, current, invitations = [], createFields, className, style, ref, ...acts }: IdentityListProps) {
  const words = useAccessWords(), w = words.identity, report = useReport<IdentityHandlers>(acts), now = useAccessClock();
  const [open, setOpen] = useState<"create" | "join">(), [ask, question] = useConfirm();
  const joinFields = useMemo<readonly FieldSpec[]>(() => [{ id: "code", label: w.joinCode, required: true, hint: w.joinHint }], [w]);
  const may = (one: Identity, act: IdentityAct) => report.takes(handlerOf(act)) && (one.can?.includes(act) ?? true), creates = createFields && report.takes("onCreate"), joins = report.takes("onJoin");
  const menu = (one: Identity): MenuEntryList => {
    const { id } = one, send = <K extends keyof IdentityHandlers>(name: K, args: HandlerArgs<IdentityHandlers[K]>) => () => report.send(name, args, id);
    const list: (MenuEntry | false)[] = [
      may(one, "manage") && { id: "manage", label: one.kind === "personal" ? w.manage : w.manageOrganization, icon: <Icon name="settings" />, onSelect: send("onManage", [id]) },
      !one.preferred && may(one, "prefer") && { id: "prefer", label: w.prefer, icon: <Icon name="star" />, onSelect: send("onPrefer", [id]) },
      { type: "separator" },
      one.kind === "personal"
        ? may(one, "sign-out") && { id: "sign-out", label: w.signOut, icon: <Icon name="logout" />, onSelect: send("onSignOut", [id]) }
        : may(one, "leave") && {
          id: "leave", label: w.leave, icon: <Icon name="logout" />, danger: true, disabled: one.soleOwner, description: one.soleOwner ? w.soleOwner : undefined,
          onSelect: () => void ask({ title: w.leaveAsk(one.name), description: w.leaveDetail, confirmLabel: w.leave, tone: "danger", onConfirm: () => report.send("onLeave", [id], id) }),
        },
    ];
    return list.filter((entry): entry is MenuEntry => !!entry);
  };
  return (
    <Panel className={className} style={style} ref={ref} title={w.title} description={w.detail} actions={<>
      {joins && <Button size="sm" variant="ghost" icon="key" onClick={() => setOpen("join")}>{w.join}</Button>}
      {creates && <Button size="sm" icon="plus" onClick={() => setOpen("create")}>{w.create}</Button>}
    </>}>
      {invitations.length > 0 && (
        <ul className="du-identity-list du-identity-invites" aria-label={w.invitations}>
          {invitations.map((one) => {
            const gone = one.expiresAt !== undefined && (toTime(one.expiresAt) ?? Infinity) <= now;
            return (
              <Item key={one.id} mark={<Emblem name={one.organization} icon={one.icon} />} title={<span>{w.invitedTo(one.organization)}</span>} quiet={gone}
                description={[one.from && w.from(one.from), one.role, one.members !== undefined && w.members(one.members), one.expiresAt !== undefined && (gone ? w.inviteGone : <>{w.inviteUntil} <Timestamp at={one.expiresAt} /></>)]}
                below={<Trouble of={report} at={one.id} />}
                side={<>
                  {report.takes("onDecline") && <Button size="sm" variant="ghost" disabled={report.busy(one.id)} onClick={() => report.send("onDecline", [one.id], one.id)}>{gone ? w.clear : w.decline}</Button>}
                  {!gone && report.takes("onAccept") && <Button size="sm" variant="solid" busy={report.busy(one.id)} onClick={() => report.send("onAccept", [one.id], one.id)}>{w.acceptShort}</Button>}
                </>} />
            );
          })}
        </ul>
      )}
      {(["personal", "organization"] as const).map((kind) => {
        const list = identities.filter((one) => one.kind === kind);
        return list.length > 0 && (
          <section key={kind} className="du-identity-group" aria-label={w[kind]}>
            <header><h4>{w[kind]}</h4></header>
            <ul className="du-identity-list">
              {list.map((one) => {
                const here = one.id === current, entries = menu(one);
                return (
                  <Item key={one.id} aria-current={here || undefined} mark={<IdentityMark identity={one} size="md" />} title={<span>{one.name}</span>}
                    tags={<>{here && <Badge size="sm" tone="accent">{w.here}</Badge>}{one.preferred && <Badge size="sm" icon="star">{w.preferred}</Badge>}{one.managed && <ManagedMark managed={one.managed} />}</>}
                    description={[one.handle && <Handle>{one.handle}</Handle>, one.role, one.plan, one.members !== undefined && w.members(one.members)]}
                    below={<>{one.blocked && <span className="du-identity-note" data-tone="warning">{one.blocked}</span>}<Trouble of={report} at={one.id} /></>}
                    side={<>
                      {!here && may(one, one.blocked ? "verify" : "switch") && (one.blocked ? <Button size="sm" variant="solid" busy={report.busy(one.id)} onClick={() => report.send("onVerify", [one.id], one.id)}>{w.verify}</Button>
                        : <Button size="sm" busy={report.busy(one.id)} onClick={() => report.send("onSwitch", [one.id], one.id)}>{w.switchTo}</Button>)}
                      {entries.length > 0 && <Menu label={w.more(one.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(one.name)} />} />}
                    </>} />
                );
              })}
            </ul>
          </section>
        );
      })}
      {creates && <FormDialog open={open === "create"} onOpenChange={(next) => setOpen(next ? "create" : undefined)} title={w.create} description={w.createDetail} fields={createFields} submitLabel={w.createSubmit} onSubmit={(values) => acts.onCreate?.(values)} />}
      {joins && <FormDialog open={open === "join"} onOpenChange={(next) => setOpen(next ? "join" : undefined)} title={w.join} fields={joinFields} submitLabel={w.joinSubmit} onSubmit={({ code }) => acts.onJoin?.(String(code))} />}
      {question}
    </Panel>
  );
}
