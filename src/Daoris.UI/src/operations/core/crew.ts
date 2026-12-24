// 编队的规矩：谁担什么、谁来顶替、哪里排得不妥。厂家只是一个名字，用来看出“自己审自己”。
import type { Participant } from "../../conversation/types.ts";
import type { LimitLevel } from "./limits.ts";

export interface CrewAgent {
  who: Participant;
  /** 此刻能不能接活。 */
  state: "free" | "busy" | "off";
  limit?: LimitLevel;
  /** 它适合哪些职责，写职责的 id。 */
  suits?: readonly string[];
  /** 一句话：擅长什么，或者为什么用不了。 */
  detail?: string;
}

export interface CrewRole {
  id: string;
  name: string;
  duty?: string;
  required?: boolean;
  /** 可以几个人一起担。默认一个。 */
  many?: boolean;
  /** 担任的人，写 Participant 的 id，按先后。 */
  holders: readonly string[];
  /** 依次顶替的人。 */
  backups?: readonly string[];
  /** 不能和这些职责出自同一厂家。 */
  apartFrom?: readonly string[];
}

export interface CrewIssue {
  role: string;
  kind: "empty" | "same-maker" | "spent" | "off" | "no-backup";
  weight: "must" | "should";
  who?: string;
  /** 和哪个职责撞了。 */
  other?: string;
}

/** 一位成员此刻的处境。free 是有空，off 是用不了。 */
export type CrewTurn = "you" | "busy" | "held" | "free" | "off" | "done";

/** 手上各有几件。waiting 是派给它、还没人接手的。 */
export type CrewLoad = Partial<Record<"you" | "busy" | "held" | "waiting" | "done", number>>;

const usable = (agent: CrewAgent | undefined) => !!agent && agent.state !== "off" && agent.limit !== "spent";

/** 担任的人用不了时，名单上第一个能顶上的。没有就是 undefined。 */
export function standIn(role: CrewRole, agents: readonly CrewAgent[]): CrewAgent | undefined {
  const by = new Map(agents.map((agent) => [agent.who.id, agent]));
  if (role.holders.some((id) => usable(by.get(id)))) return undefined;
  return (role.backups ?? []).map((id) => by.get(id)).find(usable);
}

/** 这一刻真正在担这个职责的人：担任者里能用的，否则是顶替的那个。 */
export function acting(role: CrewRole, agents: readonly CrewAgent[]): CrewAgent[] {
  const by = new Map(agents.map((agent) => [agent.who.id, agent]));
  const own = role.holders.map((id) => by.get(id)).filter((agent): agent is CrewAgent => usable(agent));
  const other = standIn(role, agents);
  return own.length ? own : other ? [other] : [];
}

/** 逐个职责看一遍。must 是跑不起来，should 是能跑但不稳妥。 */
export function checkCrew(roles: readonly CrewRole[], agents: readonly CrewAgent[]): CrewIssue[] {
  const by = new Map(agents.map((agent) => [agent.who.id, agent])), issues: CrewIssue[] = [];
  for (const role of roles) {
    const now = acting(role, agents);
    // 没人担任但有人能顶上，活照样能做，不算跑不起来。
    if (!role.holders.length && !now.length) {
      if (role.required) issues.push({ role: role.id, kind: "empty", weight: "must" });
      continue;
    }
    if (!now.length) {
      const who = role.holders[0]!, spent = by.get(who)?.limit === "spent" && by.get(who)?.state !== "off";
      issues.push({ role: role.id, kind: spent ? "spent" : "off", weight: role.required ? "must" : "should", who });
    } else if (role.required && !role.backups?.length && role.holders.length === 1 && now[0]!.limit === "close") {
      issues.push({ role: role.id, kind: "no-backup", weight: "should", who: now[0]!.who.id });
    }
    for (const other of role.apartFrom ?? []) {
      const against = roles.find((one) => one.id === other);
      const makers = new Set((against ? acting(against, agents) : []).map((agent) => agent.who.maker).filter(Boolean));
      const clash = now.find((agent) => agent.who.maker && makers.has(agent.who.maker));
      if (clash) issues.push({ role: role.id, kind: "same-maker", weight: "should", who: clash.who.id, other });
    }
  }
  return issues.sort((a, b) => Number(b.weight === "must") - Number(a.weight === "must"));
}
