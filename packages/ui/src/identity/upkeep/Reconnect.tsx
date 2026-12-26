// 连接断了、过期了、缺权限了。先说影响了什么，再给一个最该做的操作，等一等会自己好的不催人。
import { byUrgency, linkLook, needsPerson, nextStep } from "../core/state.ts";
import type { BrokenLink, ReconnectEvent, Report } from "../core/types.ts";
import { useAccessWords } from "../settings.tsx";
import { useReport, type Reporting } from "../parts/act.ts";
import { Emblem, Item, LinkStatus, Panel, ProblemText, Trouble, gap, problemTone } from "../parts/bits.tsx";
import { Banner, Button, Callout, Empty, Icon, Menu, Timestamp } from "../parts/shared.ts";
import type { ReactNode } from "react";
import "../styles/base.css";

function useSay() {
  const words = useAccessWords(), w = words.reconnect;
  return {
    words, w,
    title: (link: BrokenLink) => (link.error ? words.common.about(link.name, link.error.title) : w.titles[link.state]?.(link.name) ?? words.common.about(link.name, words.states[link.state])),
    detail: (link: BrokenLink): ReactNode => (
      <>
        {link.error?.description && link.error.description + (link.waiting ? gap(link.error.description) : "")}
        {link.state === "limited" && link.freeAt !== undefined && <>{words.accounts.freeAt} <Timestamp at={link.freeAt} />{w.stop}</>}
        {link.state === "expiring" && link.expiresAt !== undefined && <>{words.accounts.expiresAt} <Timestamp at={link.expiresAt} />{w.stop}</>}
        {link.waiting ? w.resumes(link.waiting) : null}
      </>
    ),
  };
}

function Acts({ link, report, solid, onLater }: { link: BrokenLink; report: Reporting<ReconnectEvent>; solid?: boolean; onLater?: boolean }) {
  const { words, w } = useSay(), step = nextStep(link.state), busy = report.busy(link.id), others = link.instead ?? [];
  const main = step && (step === "check" ? { type: "check", link: link.id } as const : { type: "reconnect", link: link.id } as const);
  return (
    <>
      {main && <Button size="sm" variant={solid ? "solid" : "outline"} busy={busy} onClick={() => report.send(main, link.id)}>{words.next[step]}</Button>}
      {others.length === 1 && <Button size="sm" variant={main ? "ghost" : "outline"} disabled={busy} onClick={() => report.send({ type: "switch", link: link.id, to: others[0]!.id }, link.id)}>{w.useInstead(others[0]!.name)}</Button>}
      {others.length > 1 && <Menu label={w.instead} align="end" trigger={<Button size="sm" variant={main ? "ghost" : "outline"} end="chevronDown" disabled={busy}>{w.instead}</Button>}
        entries={others.map((one) => ({ id: one.id, label: one.name, description: one.description, onSelect: () => report.send({ type: "switch", link: link.id, to: one.id }, link.id) }))} />}
      {onLater && <Button size="sm" variant="ghost" disabled={busy} onClick={() => report.send({ type: "later", link: link.id }, link.id)}>{w.later}</Button>}
    </>
  );
}

export interface ReconnectNoticeProps {
  link: BrokenLink;
  onEvent: Report<ReconnectEvent>;
  /** banner 横在窗口顶上，callout 放在对话或任务里，line 只有一行。 */
  variant?: "banner" | "callout" | "line";
  /** 可以先放着。 */
  deferrable?: boolean;
}

/** 就地提醒一条断开的连接。连好之后什么都不画，不用宿主自己收。 */
export function ReconnectNotice({ link, onEvent, variant = "callout", deferrable }: ReconnectNoticeProps) {
  const { title, detail } = useSay(), report = useReport(onEvent), { state } = link;
  if (state === "ready" || state === "off" || state === "unchecked") return null;
  const { tone, icon, moving } = linkLook[state], acts = <Acts link={link} report={report} solid={variant !== "line"} onLater={deferrable} />;
  if (moving) return <div className="du-identity-waiting"><LinkStatus state={state} size="sm" /><span>{link.name}</span></div>;
  if (variant === "banner") return <Banner className="du-identity-banner" tone={tone} icon={icon} actions={<>{acts}<Trouble of={report} at={link.id} /></>}><strong>{title(link)}</strong>{gap(title(link))}{detail(link)}</Banner>;
  if (variant === "line") return <div className="du-identity-line" data-tone={tone}><Icon name={icon} size="md" /><span>{title(link)}</span>{acts}<Trouble of={report} at={link.id} /></div>;
  return <Callout tone={tone} icon={icon} title={title(link)} live actions={<>{acts}<Trouble of={report} at={link.id} /></>}>{detail(link)}</Callout>;
}

export interface ReconnectListProps {
  links: readonly BrokenLink[];
  onEvent: Report<ReconnectEvent>;
}

/** 几条一起断时放在一处处理。等它的工作多的排前面；自己会恢复的放在后面，写明什么时候。 */
export function ReconnectList({ links, onEvent }: ReconnectListProps) {
  const { words, w, detail } = useSay(), report = useReport(onEvent), list = byUrgency(links.filter((link) => link.state !== "ready" && link.state !== "off"));
  const mine = list.filter((link) => needsPerson(link.state) || link.state === "signed-out" || link.state === "unchecked"), waiting = mine.reduce((sum, link) => sum + (link.waiting ?? 0), 0);
  return (
    <Panel title={w.title} description={list.length ? [mine.length ? w.needYou(mine.length) : w.noneNeedYou, waiting ? w.waiting(waiting) : ""].filter(Boolean).join("，") : undefined}>
      {list.length === 0 ? <Empty layout="line" title={w.allGood} /> : (
        <ul className="du-identity-list">
          {list.map((link) => (
            <Item key={link.id} mark={<Emblem name={link.name} icon={link.icon} hue={link.hue} />} title={<span>{link.name}</span>} tags={<LinkStatus state={link.state} size="sm" />}
              description={[link.kind, link.since !== undefined && <>{w.since} <Timestamp at={link.since} /></>]}
              below={<>{link.error && <ProblemText error={{ ...link.error, description: undefined }} tone={problemTone(link.state)} />}<span className="du-identity-note">{detail(link)}</span><Trouble of={report} at={link.id} /></>}
              side={linkLook[link.state].moving ? <span className="du-identity-note">{words.states[link.state]}</span> : <Acts link={link} report={report} solid={mine[0] === link} />} />
          ))}
        </ul>
      )}
    </Panel>
  );
}
