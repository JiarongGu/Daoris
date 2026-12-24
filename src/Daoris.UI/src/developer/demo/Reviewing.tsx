import { useMemo, useState } from "react";
import { diffText, type FileChange } from "../core/diff.ts";
import type { DiffAnchor, ReviewComment, ReviewThread } from "../core/review.ts";
import { ChangeReview } from "../diff/ChangeReview.tsx";
import type { ReviewSubmission } from "../diff/ReviewSubmit.tsx";
import type { Decisions } from "../diff/DiffView.tsx";
import { manyFiles, me, reviewFiles, reviewThreads, syncChange } from "./changes.ts";
import { later, Stage, Toggle, useReport, useSize } from "./kit.tsx";

const scenes = [["review", "一次审阅"], ["many", "一百二十份文件"], ["partly", "有的还没到"], ["none", "没有改动"], ["loading", "载入中"], ["failed", "读不出来"]] as const;
type Scene = (typeof scenes)[number][0];

const verdicts = { approve: "通过", "request-changes": "要求修改", comment: "只留意见" };
const NONE: ReadonlySet<string> = new Set();
let serial = 0;
const nextId = () => `new-${++serial}`;

export function Reviewing() {
  const size = useSize();
  const report = useReport();
  const [scene, setScene] = useState<Scene>("review");
  const [offline, setOffline] = useState(false);
  const [deciding, setDeciding] = useState(false);
  const [files, setFiles] = useState<readonly FileChange[]>(reviewFiles);
  const [threads, setThreads] = useState<readonly ReviewThread[]>(() => reviewThreads(Date.now()));
  const [decisions, setDecisions] = useState<Readonly<Record<string, Decisions | undefined>>>({});
  const [arrived, setArrived] = useState(false);
  const many = useMemo(() => scene === "many" ? manyFiles(120) : [], [scene]);

  /** 装作发给服务器：断网时会说清没成。 */
  const send = async (wait = 500) => {
    await later(wait);
    if (offline) throw new Error("网络断开了，稍后再试");
  };
  const change = (id: string, edit: (thread: ReviewThread) => ReviewThread | null) =>
    setThreads((before) => before.flatMap((thread) => thread.id === id ? edit(thread) ?? [] : thread));
  const changeComment = (id: string, comment: string, part: Partial<ReviewComment>) =>
    change(id, (thread) => ({ ...thread, comments: thread.comments.map((item) => item.id === comment ? { ...item, ...part } : item) }));

  const deliver = async (thread: ReviewThread, comment: string) => {
    changeComment(thread.id, comment, { state: "sending", problem: undefined });
    try {
      await send(800);
      changeComment(thread.id, comment, { state: "sent", time: Date.now() });
    } catch (error) {
      changeComment(thread.id, comment, { state: "failed", problem: (error as Error).message });
    }
  };

  const addComment = async (file: FileChange, anchor: DiffAnchor, body: string, { draft }: { draft: boolean }) => {
    if (!draft) await send();
    setThreads((before) => [...before, {
      id: nextId(), file: file.id, anchor,
      comments: [{ id: nextId(), author: me, own: true, body, time: Date.now(), state: draft ? "draft" : "sent" }],
    }]);
    report(draft ? "先攒着一条评论" : "发出一条评论");
  };

  /** 采用建议真的会改文件：重算差异，下面的评论跟着挪。 */
  const applySuggestion = async (thread: ReviewThread, _comment: ReviewComment, lines: readonly string[]) => {
    await send(600);
    const file = files.find((item) => item.id === thread.file);
    if (!file?.after || !file.before) throw new Error("这份文件没有全文，改不了");
    const { line, startLine = line } = thread.anchor;
    const after = [...file.after.slice(0, startLine - 1), ...lines, ...file.after.slice(line)];
    const moved = lines.length - (line - startLine + 1);
    setFiles((before) => before.map((item) => item.id === file.id ? diffText(file.before!.join("\n"), after.join("\n"), { path: file.path }) : item));
    setThreads((before) => before.map((item) => {
      if (item.id === thread.id) return { ...item, resolved: true, resolvedBy: me.name, anchor: { side: "new", line: Math.max(1, startLine + lines.length - 1) } };
      if (item.file !== file.id || item.anchor.side === "old" || item.anchor.line <= line) return item;
      return { ...item, anchor: { ...item.anchor, line: item.anchor.line + moved, startLine: item.anchor.startLine && item.anchor.startLine + moved } };
    }));
    report("采用了建议，文件已改");
  };

  const submit = async (review: ReviewSubmission) => {
    await send(900);
    setThreads((before) => before.map((thread) => ({
      ...thread, comments: thread.comments.map((comment) => comment.state === "draft" ? { ...comment, state: "sent", time: Date.now() } : comment),
    })));
    report(`提交审阅：${verdicts[review.verdict]}${review.summary && `，“${review.summary}”`}`);
  };

  const shared = { size };
  const view = () => {
    switch (scene) {
      case "many": return <ChangeReview key={scene} {...shared} files={many} title="把词条索引换成共用的写法" subtitle="小满 · 自动改写" onSubmit={submit} onOpenFile={(file) => report(`打开 ${file.path}`)} />;
      case "partly": return (
        <ChangeReview
          key={scene} {...shared} files={reviewFiles.slice(0, 4)} title="写失败时重试" subtitle="文件一份份到"
          fileProps={(file) => file.path.endsWith("store.ts") ? { status: "loading" }
            : file.path.endsWith("progress.ts") && !arrived ? { status: "failed", problem: "连接超时", onRetry: () => { setArrived(true); report("重新取到了 progress.ts"); } }
              : undefined}
        />
      );
      case "none": return <ChangeReview key={scene} {...shared} files={[]} title="没有要看的" />;
      case "loading": return <ChangeReview key={scene} {...shared} files={[]} title="写失败时重试" status="loading" />;
      case "failed": return (
        <ChangeReview
          key={scene} {...shared} files={[]} title="写失败时重试" status="failed" problem="找不到这次改动所在的分支，可能已经合并后删掉了"
          onRetry={() => { setScene("loading"); void later(900).then(() => setScene("review")); }}
        />
      );
      default: return (
        <ChangeReview
          key={scene} {...shared} files={files} title="写失败时重试，切到后台前先存" subtitle="小满 · feature/keep-progress → main"
          defaultViewed={NONE} threads={threads} drafts
          decisions={deciding ? decisions : undefined}
          onDecide={deciding ? (file, hunk, decision) => {
            setDecisions((before) => ({ ...before, [file.id]: { ...before[file.id], [hunk.id]: decision ?? undefined } }));
            report(`${file.path} 的一处改动：${decision === "accepted" ? "采用" : decision === "rejected" ? "退回" : "撤回取舍"}`);
          } : undefined}
          onComment={addComment}
          onReply={(thread, body) => {
            const comment: ReviewComment = { id: nextId(), author: me, own: true, body, time: Date.now(), state: "sending" };
            change(thread.id, (now) => ({ ...now, comments: [...now.comments, comment] }));
            void deliver(thread, comment.id);
          }}
          onResolve={async (thread, resolved) => { await send(300); change(thread.id, (now) => ({ ...now, resolved, resolvedBy: resolved ? me.name : undefined })); report(resolved ? "标为已解决" : "重新打开讨论"); }}
          onEdit={async (thread, comment, body) => { await send(400); changeComment(thread.id, comment.id, { body, edited: comment.state !== "draft" }); }}
          onDelete={async (thread, comment) => {
            await send(300);
            change(thread.id, (now) => now.comments.length > 1 ? { ...now, comments: now.comments.filter((item) => item.id !== comment.id) } : null);
            report("删掉一条评论");
          }}
          onResend={(thread, comment) => deliver(thread, comment.id)}
          onApplySuggestion={applySuggestion}
          onRequestContext={async (file) => { await send(700); setFiles((before) => before.map((item) => item.id === file.id ? syncChange : item)); }}
          onOpenFile={(file) => report(`打开 ${file.path}`)} onSubmit={submit}
        />
      );
    }
  };

  return (
    <Stage
      scenes={scenes} scene={scene} onScene={setScene}
      note={scene === "review" ? "点行号旁的加号，或选中几行按 C 写评论。N、P 走改动，[ ] 换文件，V 标记看过，? 看全部按键。没写完的评论滚走再回来还在。" : undefined}
      tools={scene === "review" && <><Toggle on={deciding} onChange={setDeciding}>逐块取舍</Toggle><Toggle on={offline} onChange={setOffline}>断网</Toggle></>}
    >
      {view()}
    </Stage>
  );
}
