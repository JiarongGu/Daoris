import type { ReactNode, Ref } from "react";
import { IconButton } from "./button.tsx";
import { cx, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./picked.css";

export interface PickedBarProps extends RootProps {
  /** 选了什么，例如“已选 3 项”。 */
  text: ReactNode;
  /** 读屏用的名字，不写就用 text。 */
  label?: string;
  onClear: () => void;
  /** 清空的快捷键，只负责显示。 */
  shortcut?: string;
  /** 字的后面，例如“全选”。 */
  start?: ReactNode;
  /** 浮在内容上面。位置由外面定。 */
  floating?: boolean;
  /** 要量放操作的那一段有多宽时用。 */
  actionsRef?: Ref<HTMLDivElement>;
  /** 能对选中的做什么。 */
  children?: ReactNode;
}

/** 选中几项之后出现的一条：取消、选了几项、能做的事。 */
export function PickedBar({ text, label, onClear, shortcut, start, floating, actionsRef, children, className, style, ref }: PickedBarProps) {
  const words = useWords();
  return (
    <div role="toolbar" aria-label={label ?? (typeof text === "string" ? text : words.clearSelection)} data-floating={floating || undefined} className={cx("du-foundation-picked", className)} style={style} ref={ref}>
      <IconButton size="xs" icon="close" label={words.clearSelection} shortcut={shortcut} onClick={onClear} />
      <strong role="status">{text}</strong>
      {start}
      <div ref={actionsRef} className="du-foundation-picked-actions">{children}</div>
    </div>
  );
}
