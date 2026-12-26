import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useState } from "react";
import type { FieldSpec, Identity, IdentityEvent, Invitation, Report } from "../core/types.ts";
import { toTime } from "../core/time.ts";
import { useAccessClock, useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Emblem, Handle, Item, ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { FormDialog } from "../parts/fields.tsx";
import { Badge, Button, Icon, IconButton, Menu, Timestamp, useConfirm, type MenuEntry } from "../parts/shared.ts";
import { IdentityMark } from "./IdentitySwitcher.tsx";
import "../styles/base.css";
import "../styles/people.css";

export interface IdentityListProps {
  identities: readonly Identity[];
  current: string;
  onEvent: Report<IdentityEvent>;
  invitations?: readonly Invitation[];
  /** 新建组织时要填的。给了才有“新建组织”。 */
  createFields?: readonly FieldSpec[];
  /** 可以用邀请码加入。 */
  joinable?: boolean;
}

/** 自己的身份与参加的组织。切换、设为默认、离开、接受邀请都在这里。 */
export function IdentityList({ identities, current, onEvent, invitations = [], createFields, joinable }: IdentityListProps) {
  const words = useAccessWords(), w = words.identity, report = useReport(onEvent), now = useAccessClock();
  const [open, setOpen] = useState<"create" | "join">(), [ask, question] = useConfirm();
  const joinFields = useMemo<readonly FieldSpec[]>(() => [{ id: "code", label: w.joinCode, required: true, hint: w.joinHint }], [w]);
  const may = (one: Identity, type: IdentityEvent["type"]) => one.can?.includes(type) ?? true;
  const menu = (one: Identity): MenuEntryList => {
    const { id } = one, send = (event: IdentityEvent) => () => report.send(event, id);
    const list: (MenuEntry | false)[] = [
      may(one, "manage") && { id: "manage", label: one.kind === "personal" ? w.manage : w.manageOrganization, icon: <Icon name="settings" />, onSelect: send({ type: "manage", identity: id }) },
      !one.preferred && may(one, "prefer") && { id: "prefer", label: w.prefer, icon: <Icon name="star" />, onSelect: send({ type: "prefer", identity: id }) },
      { type: "separator" },
      one.kind === "personal"
        ? may(one, "sign-out") && { id: "sign-out", label: w.signOut, icon: <Icon name="logout" />, onSelect: send({ type: "sign-out", identity: id }) }
        : may(one, "leave") && {
          id: "leave", label: w.leave, icon: <Icon name="logout" />, danger: true, disabled: one.soleOwner, description: one.soleOwner ? w.soleOwner : undefined,
          onSelect: () => void ask({ title: w.leaveAsk(one.name), description: w.leaveDetail, confirmLabel: w.leave, tone: "danger", onConfirm: () => report.send({ type: "leave", identity: id }, id) }),
        },
    ];
    return list.filter((entry): entry is MenuEntry => !!entry);
  };
  return (
    <Panel title={w.title} description={w.detail} actions={<>
      {joinable && <Button size="sm" variant="ghost" icon="key" onClick={() => setOpen("join")}>{w.join}</Button>}
      {createFields && <Button size="sm" icon="plus" onClick={() => setOpen("create")}>{w.create}</Button>}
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
                  <Button size="sm" variant="ghost" disabled={report.busy(one.id)} onClick={() => report.send({ type: "decline", invitation: one.id }, one.id)}>{gone ? w.clear : w.decline}</Button>
                  {!gone && <Button size="sm" variant="solid" busy={report.busy(one.id)} onClick={() => report.send({ type: "accept", invitation: one.id }, one.id)}>{w.acceptShort}</Button>}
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
                      {!here && (one.blocked ? <Button size="sm" variant="solid" busy={report.busy(one.id)} onClick={() => report.send({ type: "verify", identity: one.id }, one.id)}>{w.verify}</Button>
                        : <Button size="sm" busy={report.busy(one.id)} onClick={() => report.send({ type: "switch", identity: one.id }, one.id)}>{w.switchTo}</Button>)}
                      {entries.length > 0 && <Menu label={w.more(one.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(one.name)} />} />}
                    </>} />
                );
              })}
            </ul>
          </section>
        );
      })}
      {createFields && <FormDialog open={open === "create"} onOpenChange={(next) => setOpen(next ? "create" : undefined)} title={w.create} description={w.createDetail} fields={createFields} submitLabel={w.createSubmit} onSubmit={(values) => onEvent({ type: "create", values })} />}
      {joinable && <FormDialog open={open === "join"} onOpenChange={(next) => setOpen(next ? "join" : undefined)} title={w.join} fields={joinFields} submitLabel={w.joinSubmit} onSubmit={({ code }) => onEvent({ type: "join", code: String(code) })} />}
      {question}
    </Panel>
  );
}
