import { useMemo, useState } from "react";
import type { Member, MemberEvent, Report, Role } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport } from "../parts/act.ts";
import { Handle, Item, ManagedMark, Panel, Trouble } from "../parts/bits.tsx";
import { Avatar, Badge, Button, Dialog, DialogClose, Empty, Field, Icon, IconButton, InlineMessage, Menu, SearchField, Select, Timestamp, TokenField, useConfirm, type MenuEntry } from "../parts/shared.ts";
import "../styles/base.css";
import "../styles/people.css";

export interface MemberListProps {
  members: readonly Member[];
  roles: readonly Role[];
  onEvent: Report<MemberEvent>;
  /** 自己能不能改别人。不能就只看。 */
  editable?: boolean;
  seats?: { used: number; total: number };
  /** 检查邀请的地址，返回说明就标红。 */
  checkHandle?: (handle: string) => string | undefined;
}

/** 组织里有谁、各是什么角色。至少留一位所有者：最后一位降不了级，也移不走。 */
export function MemberList({ members, roles, onEvent, editable, seats, checkHandle }: MemberListProps) {
  const words = useAccessWords(), w = words.members, report = useReport(onEvent), [query, setQuery] = useState(""), [inviting, setInviting] = useState(false), [ask, question] = useConfirm();
  const owners = useMemo(() => new Set(roles.filter((role) => role.owner).map((role) => role.id)), [roles]);
  const active = members.filter((one) => one.state === undefined || one.state === "active");
  const lastOwner = (one: Member) => owners.has(one.role) && active.filter((other) => owners.has(other.role)).length <= 1;
  const text = query.trim().toLocaleLowerCase(), shown = members.filter((one) => !text || `${one.name} ${one.handle ?? ""}`.toLocaleLowerCase().includes(text));
  return (
    <Panel title={w.title} detail={[w.count(active.length), seats && w.seats(seats.used, seats.total)].filter(Boolean).join(" · ")} aside={editable && <Button size="sm" icon="plus" onClick={() => setInviting(true)}>{w.invite}</Button>}>
      {members.length > 8 && <SearchField aria-label={w.search} placeholder={w.search} value={query} onValueChange={setQuery} />}
      {shown.length === 0 && <Empty size="line" title={w.none} />}
      <ul className="du-identity-list">
        {shown.map((one) => {
          const { id, state = "active" } = one, role = roles.find((entry) => entry.id === one.role), last = lastOwner(one), fixed = !editable || !!one.managed;
          const entries: MenuEntry[] = fixed ? [] : [
            ...(state === "invited" ? [{ id: "resend", label: w.resend, icon: <Icon name="mail" />, onSelect: () => report.send({ type: "resend", member: id }, id) }] : []),
            ...(state !== "invited" && !one.self && !last ? [{ id: "suspend", label: state === "suspended" ? w.resume : w.suspend, icon: <Icon name={state === "suspended" ? "unlock" : "lock"} />, onSelect: () => report.send({ type: "suspend", member: id, on: state !== "suspended" }, id) }] : []),
            { type: "separator" as const },
            ...(!one.self ? [{
              id: "remove", label: state === "invited" ? w.withdraw : w.remove, icon: <Icon name="trash" />, danger: true, disabled: last, description: last ? w.lastOwner : undefined,
              onSelect: () => (state === "invited" ? report.send({ type: "remove", member: id }, id) : void ask({ title: w.removeAsk(one.name), description: w.removeDetail, confirmLabel: w.remove, tone: "danger", onConfirm: () => report.send({ type: "remove", member: id }, id) })),
            }] : []),
          ];
          return (
            <Item key={id} quiet={state !== "active"} mark={<Avatar name={one.name} src={one.picture} size="md" decorative />} title={<span>{one.name}</span>}
              tags={<>{one.self && <Badge size="sm" tone="accent">{w.you}</Badge>}{state !== "active" && <Badge size="sm" tone="warning" icon={state === "invited" ? "mail" : "lock"}>{w[state]}</Badge>}{one.managed && <ManagedMark managed={one.managed} />}</>}
              detail={[one.handle && one.handle !== one.name && <Handle>{one.handle}</Handle>, state === "invited" ? one.invitedAt !== undefined && <>{w.sent} <Timestamp at={one.invitedAt} /></> : one.seenAt !== undefined && <>{w.seen} <Timestamp at={one.seenAt} /></>]}
              below={<Trouble of={report} at={id} />}
              side={<>
                {fixed || last ? <span className="du-identity-role" title={last && !fixed ? w.lastOwner : undefined}>{role?.title ?? one.role}{last && !fixed && <Icon name="lock" size="xs" />}</span> : (
                  <Select look="quiet" size="sm" aria-label={w.roleOf(one.name)} value={one.role} disabled={report.busy(id)} listWidth={260} placement="bottom-end" options={roles.map((entry) => ({ value: entry.id, label: entry.title, description: entry.description }))}
                    onValueChange={(next: string | null) => { if (next && next !== one.role) report.send({ type: "role", member: id, role: next }, id); }} />
                )}
                {entries.some((entry) => entry.type !== "separator") && <Menu label={w.more(one.name)} align="end" entries={entries} trigger={<IconButton icon="more" size="sm" label={w.more(one.name)} busy={report.busy(id)} />} />}
              </>} />
          );
        })}
      </ul>
      {editable && inviting && <InviteDialog roles={roles} members={members} left={seats && Math.max(0, seats.total - seats.used)} check={checkHandle} onClose={() => setInviting(false)} onSend={(handles, role) => onEvent({ type: "invite", handles, role })} />}
      {question}
    </Panel>
  );
}

function InviteDialog({ roles, members, left, check, onClose, onSend }: {
  roles: readonly Role[]; members: readonly Member[]; left?: number; check?: (handle: string) => string | undefined; onClose: () => void; onSend: (handles: readonly string[], role: string) => unknown;
}) {
  const words = useAccessWords(), w = words.members, [handles, setHandles] = useState<readonly string[]>([]), [role, setRole] = useState<string | null>((roles.find((one) => !one.owner) ?? roles[0])?.id ?? null);
  const [busy, setBusy] = useState(false), [problem, setProblem] = useState<string>();
  const known = new Set(members.map((one) => one.handle?.toLowerCase())), wrong = (handle: string) => (known.has(handle.toLowerCase()) ? w.already : check?.(handle));
  const over = left !== undefined && handles.length > left, blocked = !handles.length ? w.needHandle : handles.some(wrong) ? w.fixHandle : over ? w.noSeats(left) : undefined;
  const send = () => {
    if (blocked || !role) return setProblem(blocked);
    setProblem(undefined);
    setBusy(true);
    void (async () => onSend(handles, role))().then(onClose, (error: unknown) => { setBusy(false); setProblem(error instanceof Error && error.message ? error.message : words.failed); });
  };
  return (
    <Dialog open onOpenChange={(open) => { if (!open) onClose(); }} title={w.inviteTitle} width="sm" busy={busy} onSubmit={send}
      footer={<><DialogClose><Button disabled={busy}>{words.common.cancel}</Button></DialogClose><Button type="submit" variant="solid" busy={busy} disabled={!handles.length}>{w.send(handles.length)}</Button></>}>
      <div className="du-identity-fields">
        <Field label={w.handles} hint={w.handlesHint}><TokenField value={handles} onValueChange={setHandles} check={wrong} disabled={busy} /></Field>
        <Field label={w.role}><Select value={role} onValueChange={setRole} disabled={busy} options={roles.map((entry) => ({ value: entry.id, label: entry.title, description: entry.description }))} /></Field>
        {(problem || over) && <InlineMessage tone="danger">{problem ?? blocked}</InlineMessage>}
      </div>
    </Dialog>
  );
}
