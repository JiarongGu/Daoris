import type { Actor, Origin, TimeInput } from "../core/types.ts";

export type KnowledgeKind = "file" | "note" | "link" | "repository" | "folder" | "conversation";
export type KnowledgeStatus = "ready" | "queued" | "reading" | "failed" | "stale" | "syncing";
/** 每次都带全文、需要时查找，还是先不用。 */
export type KnowledgeUse = "always" | "search" | "off";

export interface KnowledgeItem {
  id: string;
  kind: KnowledgeKind;
  title: string;
  /** 路径、网址或来自哪个连接器。 */
  source?: string;
  status?: KnowledgeStatus;
  /** 0 到 1。读取或同步时用；不知道就不给。 */
  progress?: number;
  /** 失败或过期的原因，写给人看。 */
  problem?: string;
  use?: KnowledgeUse;
  tokens?: number;
  bytes?: number;
  /** 文件夹或仓库里的文件数。 */
  children?: number;
  cited?: number;
  updatedAt?: TimeInput;
  by?: Actor;
  /** 只读，例如组织统一放进来的。 */
  locked?: boolean;
}

export interface KnowledgePassage {
  id: string;
  itemId: string;
  title: string;
  text: string;
  locator?: string;
  /** 0 到 1。 */
  score?: number;
  /** 智能体会不会用到这一段。 */
  taken?: boolean;
}

export interface KnowledgeDetails {
  /** 读出来的文字，分段。 */
  passages: readonly { id: string; text: string; locator?: string }[];
  usedIn?: readonly Origin[];
}
