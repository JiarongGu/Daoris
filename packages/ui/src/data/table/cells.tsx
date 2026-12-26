import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useWords } from "../../foundation/words.tsx";
import type { ReactNode } from "react";
import { StatusDot, Tag } from "../../foundation/status.tsx";
import type { Tone } from "../../foundation/utils.ts";
import { colorOf, toneColor, type DataColor } from "../core/palette.ts";
import "../styles/base.css";
import "../styles/table.css";

export interface StatusCellProps extends RootProps<HTMLSpanElement> { tone?: Tone; children: ReactNode; /** 还在进行。 */ live?: boolean }

/** 状态：一个点加一个词。颜色只是辅助，词本身就说清楚。 */
export function StatusCell({ tone, live, children, className, style, ref }: StatusCellProps) {
  return <span style={style} ref={ref} className={cx("du-data-status", className)}><StatusDot tone={tone} live={live} size="sm" /><span>{children}</span></span>;
}

export interface TitleCellProps extends RootProps<HTMLSpanElement> { title: ReactNode; description?: ReactNode; icon?: ReactNode }

/** 主列常见的样子：标题在前，次要说明跟在后面或下面，看行高而定。 */
export function TitleCell({ title, description, icon, className, style, ref }: TitleCellProps) {
  return <span style={style} ref={ref} className={cx("du-data-title-cell", className)}>{icon}<span className="du-data-title-words"><span className="du-data-cell-text du-data-title-main">{title}</span>{description && <span className="du-data-cell-text du-data-title-note">{description}</span>}</span></span>;
}

export interface BarCellProps extends RootProps<HTMLSpanElement> { value: number | null; max: number; children: ReactNode; color?: DataColor; tone?: Tone }

/** 数字前面衬一条长度，扫一眼就能比。 */
export function BarCell({ value, max, children, color, tone, className, style, ref }: BarCellProps) {
  const share = value && max > 0 ? Math.min(1, Math.max(0, value / max)) : 0;
  return <span style={style} ref={ref} className={cx("du-data-bar-cell", className)}><span className="du-data-bar-cell-track" aria-hidden="true"><i style={{ width: `${share * 100}%`, background: tone ? toneColor(tone) : color ? colorOf(color) : undefined }} /></span><span className="du-data-bar-cell-text">{children}</span></span>;
}

export interface TagsCellProps extends RootProps<HTMLSpanElement> { tags: readonly { label: string; hue?: number }[]; /** 最多画几个，其余写成 +2，停上去看全。 */ limit?: number }

export function TagsCell({ tags, limit = 3, className, style, ref }: TagsCellProps) {
  const { list: listed } = useWords();
  const rest = tags.slice(limit);
  return <span style={style} ref={ref} className={cx("du-data-tags", className)}>{tags.slice(0, limit).map((tag) => <Tag key={tag.label} size="sm" hue={tag.hue}>{tag.label}</Tag>)}{rest.length > 0 && <Tag size="sm" title={listed(rest.map((tag) => tag.label))}>+{rest.length}</Tag>}</span>;
}
