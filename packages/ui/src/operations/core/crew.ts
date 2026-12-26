// 谁担什么、此刻是谁在做、哪里排得不妥。都由宿主说。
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
  description?: string;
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
  /** 此刻真正在做的人。担任的人用不了时，写顶替的那个。不给就是担任的人。 */
  now?: readonly string[];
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
