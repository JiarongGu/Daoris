// 不同厂家的帮手各担什么、谁来顶替、活现在在谁手上。
import type { RootProps } from "../../foundation/utils.ts";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useState } from "react";
import type { CrewAgent, CrewIssue, CrewRole } from "../core/crew.ts";
import { useWords } from "../Settings.tsx";
import type { BatonLeg, Handled, Participant, Tone } from "../types.ts";
import { useAct } from "../parts/act.ts";
import { Card, Elapsed, Problem } from "../parts/Bits.tsx";
import { Button, cx, Icon, IconButton, Menu, ParticipantMark, type MenuEntry, Badge, Empty } from "../parts/shared.ts";
import "../base.css";
import "./crew.css";

export interface CrewWork {
  /** 职责的 id。 */
  role: string;
  /** 这个职责此刻在做什么。 */
  text: string;
  live?: boolean;
}

export interface CrewBoardProps extends RootProps<HTMLElement> {
  title?: string;
  description?: string;
  roles: readonly CrewRole[];
  agents: readonly CrewAgent[];
  /** 排得不妥的地方，写在对应的职责旁边。 */
  issues?: readonly CrewIssue[];
  /** 正在进行的部分，按职责对上。 */
  work?: readonly CrewWork[];
  /**
   * 改了编队。整份交出来：担任的人、顶替的次序都在里面。
   * 不给就只能看。返回 Promise 时，改动先显示，没存成就退回去。
   */
  onChange?: (roles: CrewRole[]) => Handled;
  onOpenAgent?: (who: Participant) => void;
}

const replace = (list: readonly string[] | undefined, at: number, id: string) => (list ?? []).map((one, own) => (own === at ? id : one));

/** 一个职责一行：担任者、依次的顶替者、此刻实际在做的人。排得不妥的地方就写在那一行。 */
export function CrewBoard({ title, description, roles, agents, issues = [], work = [], onChange, onOpenAgent, className, style, ref }: CrewBoardProps) {
  const words = useWords(), w = words.crew, act = useAct();
  const [ahead, setAhead] = useState<readonly CrewRole[]>(), shown = act.busy && ahead ? ahead : roles;
  const by = useMemo(() => new Map(agents.map((agent) => [agent.who.id, agent])), [agents]);
  const change = (id: string, patch: Partial<CrewRole>) => {
    if (!onChange) return;
    const next = roles.map((role) => (role.id === id ? { ...role, ...patch } : role));
    setAhead(next);
    act.run("change", () => onChange(next));
  };
  const nameOf = (id: string | undefined) => (id ? by.get(id)?.who.name ?? id : "");
  const roleName = (id: string | undefined) => roles.find((role) => role.id === id)?.name ?? "";
  const say = (issue: CrewIssue) => w.issues[issue.kind](nameOf(issue.who), roleName(issue.other));
  const tone: Record<CrewAgent["state"], Tone> = { free: "success", busy: "accent", off: "neutral" };

  // 选人的菜单：适合这个职责的在前，用不了的也列出来并说明。
  const choose = (role: CrewRole, taken: readonly string[], pick: (id: string) => void): MenuEntryList => {
    const line = (agent: CrewAgent): MenuEntry => ({
      id: agent.who.id, label: agent.who.name, disabled: taken.includes(agent.who.id), icon: <ParticipantMark who={agent.who} size="xs" />,
      description: [agent.who.maker, agent.who.model, agent.limit === "spent" ? words.limits.spent : agent.state === "off" ? w.states.off : agent.description].filter(Boolean).join(" · "), onSelect: () => pick(agent.who.id),
    });
    const suited = agents.filter((agent) => agent.suits?.includes(role.id)), others = agents.filter((agent) => !suited.includes(agent));
    return [...(suited.length ? [{ type: "label" as const, label: w.suited }, ...suited.map(line)] : []), ...(others.length ? [{ type: "label" as const, label: suited.length ? w.others : w.everyone }, ...others.map(line)] : [])];
  };

  return (
    <Card className={className} style={style} ref={ref} title={title ?? w.title} description={description} icon="people" flush actions={issues.some((issue) => issue.weight === "must") ? <Badge tone="danger" icon="alert">{w.notReady}</Badge> : <Badge tone="success" icon="check">{w.ready}</Badge>}>
      {!roles.length ? <Empty art={<Icon name="people" size="xl" />} title={w.none} description={w.noneDetail} /> : (
        <ul className="du-operations-crew">
          {shown.map((role) => {
            const now = role.now ?? role.holders, other = by.get(now.find((id) => !role.holders.includes(id)) ?? ""), doing = work.find((one) => one.role === role.id), own = issues.filter((issue) => issue.role === role.id);
            const taken = [...role.holders, ...(role.backups ?? [])];
            const seat = (id: string, at: number, kind: "holders" | "backups") => {
              const agent = by.get(id), who = agent?.who ?? { id, name: id }, unable = !agent || agent.state === "off" || agent.limit === "spent", list = role[kind] ?? [];
              const active = now.includes(id);
              const chip = <><ParticipantMark who={who} size={kind === "holders" ? "sm" : "xs"} /><span><span>{who.name}</span>{kind === "holders" && <small>{[who.maker, who.model].filter(Boolean).join(" ")}</small>}</span>{agent && active && <i data-tone={tone[agent.state]} role="img" aria-label={w.states[agent.state]} title={w.states[agent.state]} />}</>;
              const props = { className: cx("du-operations-seat", kind === "backups" && "is-backup"), "data-unable": unable || undefined, "data-active": active || undefined };
              if (!onChange) return <li key={id}>{onOpenAgent ? <button type="button" {...props} onClick={() => onOpenAgent(who)}>{chip}</button> : <span {...props}>{chip}</span>}</li>;
              return (
                <li key={id}>
                  <Menu label={w.seat(role.name, who.name)} trigger={<button type="button" {...props} disabled={!!act.busy}>{chip}</button>} entries={[
                    { id: "swap", label: w.swap, icon: <Icon name="sort" />, entries: choose(role, taken, (next) => change(role.id, { [kind]: replace(list, at, next) })) },
                    ...(kind === "backups" && at > 0 ? [{ id: "up", label: w.earlier, icon: <Icon name="arrowUp" />, onSelect: () => { const next = [...list]; [next[at - 1], next[at]] = [next[at]!, next[at - 1]!]; change(role.id, { backups: next }); } }] : []),
                    ...(kind === "backups" ? [{ id: "lead", label: w.promote, icon: <Icon name="star" />, onSelect: () => change(role.id, { holders: [id, ...(role.many ? role.holders : [])], backups: [...(role.many ? [] : role.holders), ...list.filter((one) => one !== id)] }) }] : []),
                    ...(onOpenAgent ? [{ id: "open", label: w.about, icon: <Icon name="info" />, onSelect: () => onOpenAgent(who) }] : []),
                    { type: "separator" },
                    { id: "remove", label: w.remove, icon: <Icon name="close" />, danger: true, onSelect: () => change(role.id, { [kind]: list.filter((one) => one !== id) }) },
                  ]} />
                </li>
              );
            };
            return (
              <li key={role.id} data-bad={own.some((issue) => issue.weight === "must") || undefined}>
                <div className="du-operations-crew-role"><strong>{role.name}{!role.required && <small>{words.optional}</small>}</strong>{role.duty && <p>{role.duty}</p>}</div>
                <div className="du-operations-crew-seats">
                  <ul aria-label={w.holders(role.name)}>
                    {role.holders.map((id, at) => seat(id, at, "holders"))}
                    {onChange && (!role.holders.length || role.many) && <li><Menu label={w.assign(role.name)} entries={choose(role, taken, (id) => change(role.id, { holders: [...role.holders, id] }))} trigger={<Button size="sm" variant={role.holders.length ? "ghost" : "outline"} icon="plus" disabled={!!act.busy}>{role.holders.length ? w.addMore : w.choose}</Button>} /></li>}
                    {!onChange && !role.holders.length && <li className="du-operations-quiet">{w.empty}</li>}
                  </ul>
                  {(!!role.backups?.length || onChange && role.holders.length > 0) && (
                    <div className="du-operations-crew-backups"><small>{w.backups}</small>
                      <ol aria-label={w.backupsOf(role.name)}>{role.backups?.map((id, at) => seat(id, at, "backups"))}
                        {onChange && <li><Menu label={w.addBackup(role.name)} entries={choose(role, taken, (id) => change(role.id, { backups: [...(role.backups ?? []), id] }))} trigger={<IconButton size="xs" icon="plus" label={w.addBackup(role.name)} disabled={!!act.busy} />} /></li>}
                      </ol>
                    </div>
                  )}
                </div>
                <div className="du-operations-crew-now">
                  {other && <span data-tone="warning"><Icon name="swap" size="sm" />{role.holders.length ? w.standing(other.who.name, nameOf(role.holders[0])) : w.covering(other.who.name)}</span>}
                  {own.map((issue) => <span key={issue.kind + (issue.other ?? "")} data-tone={issue.weight === "must" ? "danger" : "warning"}><Icon name="alert" size="sm" />{say(issue)}</span>)}
                  {doing && <span data-tone={doing.live ? "accent" : "neutral"}>{doing.live && <i className="du-operations-pulse" />}{doing.text}</span>}
                </div>
              </li>
            );
          })}
        </ul>
      )}
      {act.error && <div className="du-operations-crew-problem"><Problem onClose={act.clear}>{act.error}</Problem></div>}
    </Card>
  );
}

export interface BatonTrackProps extends RootProps<HTMLOListElement> {
  legs: readonly BatonLeg[];
  label?: string;
  current?: string;
  /** 从上往下排，放在窄栏里用。 */
  column?: boolean;
  onOpen?: (leg: string) => void;
}

/** 活从谁手上到了谁手上。交回重做的画一道回头线，不藏起来。 */
export function BatonTrack({ legs, label, current, column, onOpen, className, style, ref }: BatonTrackProps) {
  const words = useWords(), w = words.crew;
  return (
    <ol style={style} ref={ref} className={cx("du-operations du-operations-baton", className)} data-column={column || undefined} aria-label={label ?? w.baton}>
      {legs.map((leg) => {
        const body = (
          <>
            <ParticipantMark who={leg.who} size="sm" />
            <span className="du-operations-baton-words">
              <span><strong>{leg.role}</strong>{leg.who.name !== leg.role && <small>{leg.who.name}</small>}</span>
              {leg.text && <span>{leg.text}</span>}
              <small>{leg.said ?? w.legs[leg.state]}{leg.startedAt !== undefined && <> · <Elapsed from={leg.startedAt} to={leg.endedAt} live={leg.state === "now"} /></>}</small>
            </span>
          </>
        );
        return (
          <li key={leg.id} data-state={leg.state} data-current={leg.id === current || undefined} aria-current={leg.state === "now" ? "step" : undefined}>
            {onOpen ? <button type="button" onClick={() => onOpen(leg.id)}>{body}</button> : <div>{body}</div>}
            <span className="du-operations-baton-link" aria-hidden="true"><Icon name={leg.state === "returned" ? "undo" : "chevronRight"} size="sm" /></span>
          </li>
        );
      })}
    </ol>
  );
}
