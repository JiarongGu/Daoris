import type { Actor, Hue, TimeInput } from "../core/types.ts";

export type ProjectRole = "owner" | "editor" | "viewer";

export interface Project {
  id: string;
  name: string;
  /** 想做成什么。智能体据此判断什么算做好。 */
  description?: string;
  hue?: Hue;
  pinned?: boolean;
  archived?: boolean;
  /** 与别人共享。 */
  shared?: boolean;
  createdAt?: TimeInput;
  updatedAt?: TimeInput;
  members?: readonly Actor[];
  /** 正在进行的工作数。 */
  running?: number;
  counts?: { conversations?: number; knowledge?: number; memories?: number; repositories?: number };
  /** 我在这个项目里能做什么；viewer 看不到修改入口。默认 owner。 */
  role?: ProjectRole;
}

export interface ProjectConversation {
  id: string;
  title: string;
  /** 最后一句话。 */
  preview?: string;
  updatedAt: TimeInput;
  state?: "working" | "waiting" | "failed" | "done";
  pinned?: boolean;
  unread?: boolean;
  by?: Actor;
}

export interface Repository {
  id: string;
  name: string;
  path?: string;
  branch?: string;
  /** 这个仓库是做什么的。 */
  description?: string;
  /** 依赖的仓库 id。 */
  uses?: readonly string[];
  included?: boolean;
  state?: "clean" | "changed" | "ahead" | "behind" | "missing" | "syncing";
}
