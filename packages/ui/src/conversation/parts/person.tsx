// Who. A person is a circle and an agent a rounded square, so the two are told apart before a name is read. Someone with a face of their own keeps it everywhere.
import { Person } from "../../foundation/person.tsx";
import { Avatar, AvatarGroup, type AvatarSize } from "../../foundation/avatar.tsx";
import { hueOf, type RootProps, cx } from "../../foundation/utils.ts";
import { useConversationSettings } from "../provider";
import type { Participant, RunState } from "../types";
import { StateMark } from "./mark";
import "../base.css";
import "../conversation-list.css";

/** 协作者的六种颜色，各是哪一号分类色。 */
const hues = [1, 4, 5, 2, 7, 6] as const;

export interface ParticipantMarkProps extends RootProps<HTMLSpanElement> { who: Participant; size?: AvatarSize; state?: RunState; /** 旁边没有名字时打开，朗读这个名字。 */ label?: boolean }

export function ParticipantMark({ who, size = "sm", state, label, className, style, ref }: ParticipantMarkProps) {
  const { words, faces } = useConversationSettings(), { kind = "agent", name, tone, avatar } = who, spoken = label && state ? words.list([name, words.states[state]]) : name;
  const badge = state && state !== "idle" && <StateMark state={state} size="xs" />, own = who.face !== undefined && faces?.(who, size);
  if (own) return <span ref={ref} style={style} className={cx("du-foundation-avatar du-conversation-own", className)} data-size={size} {...(label ? { role: "img", "aria-label": spoken } : { "aria-hidden": true })}>
    {own}{badge && <span className="du-foundation-avatar-badge">{badge}</span>}</span>;
  return <Avatar ref={ref} style={style} className={cx("du-conversation-face", className)} name={name} size={size} kind={kind === "system" ? "team" : kind} hue={kind === "person" ? "ink" : kind === "agent" ? tone ? hues[tone - 1] : hueOf(who.id) : undefined}
    icon={avatar === undefined || avatar === null ? undefined : <>{avatar}</>} decorative={!label} {...(label && state ? { "aria-label": spoken } : {})} badge={badge} />;
}

/** 几个人叠在一起，放不下的写成数字。 */
export function ParticipantStack({ people, most = 4, size = "sm", states, className, style, ref }: { people: Participant[]; most?: number; size?: AvatarSize; states?: Record<string, RunState> } & RootProps<HTMLSpanElement>) {
  const { words } = useConversationSettings(), max = people.length > most ? most - 1 : most, names = people.map(person => person.name);
  return <AvatarGroup ref={ref} style={style} className={cx("du-conversation-stack", className)} label={words.list([words.team.people(people.length), ...names])} max={max} size={size} hiddenNames={names.slice(max)}>
    {people.map(person => <ParticipantMark key={person.id} who={person} size={size} state={states?.[person.id]} />)}
  </AvatarGroup>;
}

/** 名字，后面用浅色写分工和模型。 */
export const ParticipantName = ({ who, model = true, onOpen }: { who: Participant; model?: boolean; onOpen?: (who: Participant) => void }) =>
  <Person className="du-conversation-name" name={who.name} details={[who.role, model && [who.maker, who.model].filter(part => part && part !== who.name).join(" ")]} onOpen={onOpen && (() => onOpen(who))} />;
