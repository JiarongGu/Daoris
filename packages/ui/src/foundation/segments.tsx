import type { CSSProperties, ReactNode } from "react";
import { Hint } from "./hint.tsx";
import { useRoving } from "./hooks.ts";
import { renderIcon, type IconSize, type IconSource } from "./icon.tsx";

export interface SegmentOption<T extends string = string> {
  value: T;
  label: string;
  icon?: IconSource | undefined;
  /** 代替文字显示的内容，名字仍用 label。 */
  content?: ReactNode;
  /** 写在后面的数量。 */
  count?: number | undefined;
  /** 停一下能看到的补充。只画图标时默认是名字。 */
  hint?: string | undefined;
  shortcut?: string | undefined;
  disabled?: boolean | undefined;
  /** 现在不能选的原因，停在上面能看到。 */
  blocked?: string | undefined;
}

export interface SegmentsProps<T extends string = string> {
  label: string;
  /** 现在的值。不在选项里时一项也不选中，仍能用 Tab 走进来。 */
  value: T | null | undefined;
  options: readonly SegmentOption<T>[];
  onChange: (value: T) => void;
  /** 只画图标，名字放进提示。 */
  iconOnly?: boolean | undefined;
  iconSize?: IconSize;
  /** tabs 用在切换一块内容，radio 用在选一个值。 */
  as?: "radio" | "tabs" | undefined;
  /** 做成标签页时，对应内容的 id。 */
  panelId?: string | undefined;
  disabled?: boolean | undefined;
  /** 样子由各组给，这里只有结构和行为。 */
  className: string;
  size?: string | undefined;
  style?: CSSProperties | undefined;
}

/** 并排放得下的几个里选一个。整组只占一个 Tab 位，方向键走到哪就选到哪。 */
export function Segments<T extends string>({ label, value, options, onChange, iconOnly, iconSize = "sm", as = "radio", panelId, disabled, className, size, style }: SegmentsProps<T>) {
  const role = as === "tabs" ? "tab" : "radio";
  const walk = useRoving({ selector: `[role=${role}]`, orientation: "both", onMove: (element) => element.click() });
  const free = (option: SegmentOption<T>) => !option.disabled && !option.blocked;
  const stop = (options.find((option) => option.value === value && !option.disabled) ?? options.find(free))?.value;
  return (
    <div role={as === "tabs" ? "tablist" : "radiogroup"} aria-label={label} className={className} data-size={size} style={style}
      // 用掉的方向键不再传出去：外面可能拿它翻页、快进。
      onKeyDown={(event) => { walk(event); if (event.defaultPrevented) event.stopPropagation(); }}>
      {options.map((option) => {
        const on = option.value === value, quiet = iconOnly || option.content !== undefined;
        const button = (
          <button key={option.value} type="button" role={role} disabled={disabled || option.disabled} aria-disabled={option.blocked ? true : undefined} tabIndex={option.value === stop ? 0 : -1}
            aria-selected={as === "tabs" ? on : undefined} aria-controls={as === "tabs" && on ? panelId : undefined} aria-checked={as === "tabs" ? undefined : on}
            aria-label={quiet ? option.label : undefined} onClick={() => { if (!on && !option.blocked) onChange(option.value); }}>
            {renderIcon(option.icon, iconSize)}
            {option.content ?? (!iconOnly && <span>{option.label}</span>)}
            {option.count !== undefined && <small>{option.count > 99 ? "99+" : option.count}</small>}
          </button>
        );
        const hint = option.blocked ?? option.hint ?? (quiet ? option.label : undefined);
        return hint ? <Hint key={option.value} content={hint} shortcut={option.shortcut}>{button}</Hint> : button;
      })}
    </div>
  );
}
