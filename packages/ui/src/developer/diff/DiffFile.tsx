/** 一份文件的变更卡片：页眉、已看过、收起，以及没有可比内容时的各种情形。 */
import { useMemo, type CSSProperties, type ReactNode } from "react";
import { Button, IconButton } from "../../foundation/button.tsx";
import { useCopy } from "../../foundation/hooks.ts";
import { cx } from "../../foundation/utils.ts";
import { splitHunk, type FileChange } from "../core/diff.ts";
import { formatPatch } from "../core/patch.ts";
import { splitPath } from "../core/text.ts";
import { useControlled } from "../hooks/basics.ts";
import { CodeSkeleton } from "../parts/controls.tsx";
import { Icon } from "../parts/icons.tsx";
import { useWords } from "../words.ts";
import { DiffStat, StatusMark } from "./DiffStat.tsx";
import { DiffView, type DiffViewProps } from "./DiffView.tsx";
import { ThreadCard } from "./Thread.tsx";
import "../styles/base.css";
import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { MenuButton } from "../../navigation/overlay/MenuButton.tsx";
import { Segments } from "../../foundation/segments.tsx";
import { Checkbox } from "../../forms/choice/Choice.tsx";
import { Empty } from "../../foundation/empty.tsx";
import "../styles/diff.css";

export interface DiffFileProps extends Omit<DiffViewProps, "className" | "label"> {
  status?: "ready" | "loading" | "failed";
  problem?: string;
  onRetry?: () => void;
  collapsed?: boolean;
  defaultCollapsed?: boolean;
  onCollapsedChange?: (collapsed: boolean) => void;
  viewed?: boolean;
  onViewedChange?: (viewed: boolean) => void;
  /** 给了就在页眉上显示两种排法的切换。 */
  onModeChange?: (mode: "unified" | "split") => void;
  /** 改动超过这么多行先不画，点一下再看，默认 3000。 */
  heavyAfter?: number;
  opened?: boolean;
  onOpenHeavy?: () => void;
  /** 在编辑器或旁边打开。 */
  onOpenFile?: () => void;
  menu?: MenuEntryList;
  /** 页眉右侧自己的内容，例如是谁改的。 */
  extras?: ReactNode;
  /** 外面已经写了是哪份文件，不再画自己的页眉和边框。 */
  bare?: boolean;
  /** 正在看的那一份。 */
  current?: boolean;
  /** 页眉粘在外层滚动区的顶上，默认在有外层时开。 */
  stickyHeader?: boolean;
  style?: CSSProperties;
  className?: string;
}

export const FILE_HEADER = 44;

export function DiffFile(props: DiffFileProps) {
  const {
    status = "ready", problem, onRetry, viewed, onViewedChange, onModeChange, heavyAfter = 3000, opened, onOpenHeavy, onOpenFile,
    menu, extras, bare, current, stickyHeader, style, className, collapsed: givenCollapsed, defaultCollapsed, onCollapsedChange, ...diff
  } = props;
  const { file, mode = "unified" } = diff;
  const words = useWords();
  const { copy } = useCopy();
  const [collapsed, setCollapsed] = useControlled(givenCollapsed, defaultCollapsed ?? false, onCollapsedChange);
  const [shown, setShown] = useControlled(opened, false, () => onOpenHeavy?.());
  const heavy = file.additions + file.deletions > heavyAfter && !shown;
  const sticky = !bare && (stickyHeader ?? diff.scroller !== undefined);
  const comments = diff.threads?.reduce((sum, thread) => sum + (thread.resolved ? 0 : thread.comments.length), 0) ?? 0;

  // 找不到位置的评论列在下面，不让它们悄悄消失。
  const stray = useMemo(() => {
    if (!diff.threads?.length) return [];
    if (!file.hunks.length) return [...diff.threads];
    const last = file.after?.length ?? Infinity;
    const lastOld = file.before?.length ?? Infinity;
    return diff.threads.filter((thread) => thread.outdated || thread.anchor.line > (thread.anchor.side === "old" ? lastOld : last));
  }, [diff.threads, file]);
  const placed = useMemo(() => stray.length ? diff.threads?.filter((thread) => !stray.includes(thread)) : diff.threads, [diff.threads, stray]);

  const moved = file.oldPath && file.oldPath !== file.path;
  const { folder, name } = splitPath(file.path);
  const items: MenuEntryList = [
    ...(onOpenFile ? [{ id: "open", label: words.openFile, icon: "external" as const, onSelect: onOpenFile }] : []),
    { id: "path", label: words.copyPath, icon: "copy", onSelect: () => void copy(file.path) },
    { id: "patch", label: words.copyPatch, icon: "diff", disabled: !file.hunks.length, onSelect: () => void copy(formatPatch(file)) },
    ...(menu?.length ? [{ type: "separator" as const }, ...menu] : []),
  ];

  const body = () => {
    if (status === "loading") return <CodeSkeleton rows={6} />;
    if (status === "failed") return <Empty icon="failure" tone="danger" title={words.diffFailed} actions={onRetry && <Button size="sm" icon="refresh" onClick={onRetry}>{words.retry}</Button>} description={problem} />;
    if (file.binary) return <Empty icon="file" title={words.binaryFile} actions={onOpenFile && <Button size="sm" icon="external" onClick={onOpenFile}>{words.openFile}</Button>} />;
    if (!file.hunks.length) {
      return (
        <Empty icon={moved ? "arrowRight" : "file"} title={moved ? words.onlyMoved : file.oldMode && file.newMode ? words.onlyMode(file.oldMode, file.newMode) : words.noTextChange} description={moved && <code>{file.oldPath} → {file.path}</code>} />
      );
    }
    if (heavy) return <Empty icon="diff" title={words.heavyChange(file.additions + file.deletions)} actions={<Button size="sm" onClick={() => setShown(true)}>{words.showAnyway}</Button>} />;
    return <DiffView {...diff} threads={placed} inset={diff.inset ?? (sticky ? FILE_HEADER : 0)} />;
  };

  return (
    <article
      className={cx("du-developer-file", className)} data-file={file.id} data-collapsed={collapsed || undefined} data-current={current || undefined}
      data-bare={bare || undefined} data-sticky={sticky || undefined} data-fill={diff.scroller === undefined || undefined} style={style} aria-label={words.changesOf(file.path)}
    >
      {!bare && <header className="du-developer-file-header">
        <IconButton size="xs" icon={collapsed ? "chevronRight" : "chevronDown"} label={collapsed ? words.expandFile : words.collapseFile} aria-expanded={!collapsed} onClick={() => setCollapsed(!collapsed)} />
        <StatusMark status={file.status} />
        <button type="button" className="du-developer-file-name" title={moved ? `${file.oldPath} → ${file.path}` : file.path} onClick={() => setCollapsed(!collapsed)}>
          <span className="du-developer-path">
            {moved && <><s>{file.oldPath}</s><Icon name="arrowRight" size="xs" /></>}
            <span>{folder}</span><strong>{name}</strong>
          </span>
        </button>
        <DiffStat additions={file.additions} deletions={file.deletions} bar />
        {comments > 0 && <span className="du-developer-count" title={words.openComments(comments)}><Icon name="chat" size="sm" />{comments}</span>}
        <span className="du-developer-tools">
          {extras}
          {onModeChange && (
            <Segments size="sm"
              iconOnly label={words.diffMode} value={mode} onChange={onModeChange}
              options={[{ value: "unified", label: words.unified, icon: <Icon name="unified" size="sm" /> }, { value: "split", label: words.split, icon: "columns" }]}
            />
          )}
          {onViewedChange && <Checkbox size="sm" checked={!!viewed} onChange={onViewedChange} label={words.viewed} />}
          <MenuButton label={words.fileActions(name)} entries={items} />
        </span>
      </header>}
      {(bare || !collapsed) && (
        <div className="du-developer-file-body">
          {body()}
          {stray.length > 0 && (
            <section className="du-developer-stray" aria-label={words.strayComments}>
              <h4>{words.strayComments}</h4>
              {stray.map((thread) => (
                <ThreadCard
                  key={thread.id} thread={thread} active={thread.id === diff.activeThread} place={words.commentPlace(thread.anchor.side === "old", thread.anchor.startLine ?? thread.anchor.line, thread.anchor.line)}
                  onReply={diff.onReply} onResolve={diff.onResolve} onEdit={diff.onEdit} onDelete={diff.onDelete} onResend={diff.onResend}
                />
              ))}
            </section>
          )}
        </div>
      )}
    </article>
  );
}

/** 把一份变更里的大块都拆小，便于逐处取舍。 */
export function splitChange(file: FileChange): FileChange {
  return { ...file, hunks: file.hunks.flatMap(splitHunk) };
}
