// 正在读的东西上面那一行：回哪里去、它是什么、能拿它做什么。只占一行，结果说在下一行。
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useRef, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { useLatestRef, useWidth, useMergedRef } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Breadcrumbs, type Crumb } from "../../navigation/nav/Paths";
import { fileIcon } from "../parts/Mark.tsx";
import { FileName } from "../parts/FileName.tsx";
import { useWords } from "../words.ts";
import { ShelfActs, ShelfTold, useShelfActs, type ShelfActList } from "./Acts.tsx";
import { useBesideShelf } from "./ShelfSplit.tsx";
import "../styles/parts.css";
import "../styles/shelf.css";

export interface ReadingHeadProps extends RootProps<HTMLElement> {
  name: string;
  /** 看的是一个文件夹时，从外到里的每一层，代替名字和图标。 */
  crumbs?: readonly Crumb[] | undefined;
  /** 不给就按名字的扩展名认。 */
  icon?: IconName;
  /** 悬停看到的全文，一般是完整路径。 */
  title?: string | undefined;
  /** 回哪里去。清单就在旁边时不显示。 */
  back?: { label: string; onBack: () => void } | undefined;
  /** 名字后面的小字：时间、大小、第几稿。 */
  description?: ReactNode;
  /** 在一串里前后翻。放在 ShelfSplit 里时，Alt+↑ 和 Alt+↓ 也能翻。 */
  steps?: { at: number; total: number; onStep: (by: 1 | -1) => void } | false | undefined;
  actions?: ShelfActList;
}

export function ReadingHead({ name, crumbs, icon, title = name, back, description, steps, actions = [], className, style, ref }: ReadingHeadProps) {
  const words = useWords(), acting = useShelfActs(), beside = useBesideShelf();
  const root = useRef<HTMLElement>(null), turning = useLatestRef(steps), width = useWidth(root);
  const outer = useMergedRef(root, ref);
  // 翻页和能做的事要排得进一行，放不下的几件收进“更多”，正文上面最多两行。
  const turns = steps && steps.total > 1, most = !turns || width === 0 || width >= 300 ? undefined : width >= 262 ? 4 : 3;
  useEffect(() => {
    const pane = root.current?.closest<HTMLElement>(".du-outputs-split-pane");
    const turn = (event: KeyboardEvent) => {
      const steps = turning.current, by = event.key === "ArrowUp" ? -1 : event.key === "ArrowDown" ? 1 : 0;
      if (!steps || !by || !event.altKey || event.ctrlKey || event.metaKey || event.shiftKey || event.defaultPrevented) return;
      event.preventDefault();
      if (steps.at + by >= 1 && steps.at + by <= steps.total) steps.onStep(by);
    };
    pane?.addEventListener("keydown", turn);
    return () => pane?.removeEventListener("keydown", turn);
  }, [turning]);
  return (
    <header style={style} ref={outer} className={cx("du-outputs-head", className)}>
      {back && !beside && <IconButton size="sm" icon="arrowLeft" label={back.label} onClick={back.onBack} />}
      {crumbs ? <div className="du-outputs-head-words"><Breadcrumbs size="sm" items={crumbs} /></div> : <>
        <span className="du-outputs-head-icon"><Icon name={icon ?? fileIcon(name)} size="md" /></span>
        <div className="du-outputs-head-words"><h2 title={title}><FileName>{name}</FileName></h2>{description && <span className="du-outputs-head-detail">{description}</span>}</div>
      </>}
      {turns && <span className="du-outputs-step">
        <IconButton size="sm" icon="chevronUp" label={words.previous} disabled={steps.at <= 1} onClick={() => steps.onStep(-1)} />
        <span className="du-outputs-quiet">{words.position(steps.at, steps.total)}</span>
        <IconButton size="sm" icon="chevronDown" label={words.next} disabled={steps.at >= steps.total} onClick={() => steps.onStep(1)} />
      </span>}
      <ShelfActs actions={actions} acting={acting} size="sm" most={most} />
      <ShelfTold acting={acting} className="du-outputs-head-said" />
    </header>
  );
}
