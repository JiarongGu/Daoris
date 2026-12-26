// 改了几行，按一下就去审阅。
import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Icon } from "../../foundation/Icon.tsx";
import { Pressable } from "../../foundation/Pressable.tsx";
import { Truncate } from "../../foundation/Text.tsx";
import type { OutputChange } from "../types.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";

export interface ReviewableChangesProps extends Pick<RootProps, "className" | "style"> {
  added: number;
  removed: number;
  /** 说的是哪个文件。不给就是整份改动。 */
  path?: string;
  /** 后面写出“审阅”两个字。 */
  named?: boolean;
  /** 给了就能按，按下去看是哪几行。 */
  onReview?: (() => void) | undefined;
}

/** `+48 −12`，按下去审阅。没有增减时不显示。 */
export function ReviewableChanges({ added, removed, path, named, onReview, className, style }: ReviewableChangesProps) {
  const words = useWords();
  if (!added && !removed) return null;
  const stat = <ChangeCount added={added} removed={removed} />;
  return onReview
    ? <Pressable style={style} className={cx("du-outputs-count", className)} aria-label={`${path === undefined ? words.review : words.reviewFile(path)}，${words.changes(added, removed)}`} onPress={onReview}>{stat}{named && <span>{words.review}</span>}</Pressable>
    : <span style={style} className={cx("du-outputs-count", className)}>{stat}</span>;
}

export interface ChangeFilesProps extends RootProps<HTMLUListElement> {
  changes: readonly OutputChange[];
  /** 最多列几个文件。 */
  most?: number;
  /** 正在看的那个。 */
  current?: string | undefined;
  onReview?: ((path: string) => void) | undefined;
  onAll?: (() => void) | undefined;
}

/** 改动的文件一行一个，点哪个就审阅哪个。 */
export function ChangeFiles({ changes, most = 5, current, onReview, onAll, className, style, ref }: ChangeFilesProps) {
  const words = useWords();
  const rest = changes.length - most;
  return (
    <ul style={style} ref={ref} className={cx("du-outputs-files", className)}>
      {changes.slice(0, most).map((change) => {
        const line = <><Icon name="fileEdit" size="sm" /><Truncate at="middle" className="du-outputs-path">{change.path}</Truncate><ChangeCount added={change.added} removed={change.removed} bar /></>;
        return <li key={change.path}>{onReview ? <Pressable aria-label={`${words.reviewFile(change.path)}，${words.changes(change.added, change.removed)}`} aria-current={current === change.path || undefined} onPress={() => onReview(change.path)}>{line}</Pressable> : <div>{line}</div>}</li>;
      })}
      {rest > 0 && <li>{onAll ? <Pressable onPress={onAll}><span className="du-outputs-quiet">{words.moreFiles(rest)}</span></Pressable> : <div className="du-outputs-quiet">{words.moreFiles(rest)}</div>}</li>}
    </ul>
  );
}
