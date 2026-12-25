/** 审阅的数据：评论落在哪一行、一串评论、审阅的结论。 */
import type { DiffSide } from "./diff.ts";

/** 评论落在哪里：哪一侧，第几行；`startLine` 给出时是一段。 */
export interface DiffAnchor { side: DiffSide; line: number; startLine?: number }

export interface ReviewAuthor {
  id: string;
  name: string;
  avatar?: string;
  /** 是 AI 成员。 */
  agent?: boolean;
}

export interface ReviewComment {
  id: string;
  author: ReviewAuthor;
  /** 支持段落、列表、行内代码、围栏代码；```suggestion 围栏是可直接采用的改法。 */
  body: string;
  time: number;
  edited?: boolean;
  /** `draft` 只有自己看得见，等提交审阅时一起发出。 */
  state?: "sent" | "sending" | "failed" | "draft";
  problem?: string;
  /** 是自己写的，可以改和删。 */
  own?: boolean;
}

export interface ReviewThread {
  id: string;
  /** 在 `ChangeReview` 里要给，对应 `FileChange.id`。 */
  file?: string;
  anchor: DiffAnchor;
  comments: readonly ReviewComment[];
  resolved?: boolean;
  resolvedBy?: string;
  /** 代码后来又变了，锚点是旧的。 */
  outdated?: boolean;
}

export type ReviewVerdict = "approve" | "request-changes" | "comment";

type Later = void | Promise<unknown>;

/** 审阅里能做的事。没给的就不显示对应的按钮。返回 Promise 时，完成前显示进行中，失败会留住已写的内容。 */
export interface ReviewHandlers {
  onComment?: (anchor: DiffAnchor, body: string, options: { draft: boolean }) => Later;
  onReply?: (thread: ReviewThread, body: string) => Later;
  onResolve?: (thread: ReviewThread, resolved: boolean) => Later;
  onEdit?: (thread: ReviewThread, comment: ReviewComment, body: string) => Later;
  onDelete?: (thread: ReviewThread, comment: ReviewComment) => Later;
  onResend?: (thread: ReviewThread, comment: ReviewComment) => Later;
  onApplySuggestion?: (thread: ReviewThread, comment: ReviewComment, lines: readonly string[]) => Later;
  /** 写评论时能选「先攒着，提交审阅时一起发」。 */
  drafts?: boolean;
}

export type BodyPart = { kind: "text"; text: string } | { kind: "code"; language: string; text: string } | { kind: "suggestion"; lines: string[] };

/** 把评论正文拆成文字、代码与建议。没收尾的围栏当作一直到末尾。 */
export function bodyParts(body: string): BodyPart[] {
  const parts: BodyPart[] = [];
  let text: string[] = [];
  const flush = () => {
    const joined = text.join("\n").trim();
    if (joined) parts.push({ kind: "text", text: joined });
    text = [];
  };
  const lines = body.split(/\r?\n/);
  for (let index = 0; index < lines.length; index++) {
    const open = /^\s*(`{3,}|~{3,})\s*([\w+#.-]*)\s*$/.exec(lines[index]);
    if (!open) { text.push(lines[index]); continue; }
    flush();
    const inside: string[] = [];
    const close = new RegExp(`^\\s*${open[1][0]}{${open[1].length},}\\s*$`);
    while (++index < lines.length && !close.test(lines[index])) inside.push(lines[index]);
    if (open[2].toLowerCase() === "suggestion") parts.push({ kind: "suggestion", lines: inside });
    else parts.push({ kind: "code", language: open[2], text: inside.join("\n") });
  }
  flush();
  return parts;
}
