import type { CSSProperties, HTMLAttributes, ReactNode } from "react";
import { Hint } from "./hint.tsx";
import { useRoving } from "./hooks.ts";
import { renderIcon, type IconSource } from "./icon.tsx";
import { cx, type Size, type RootProps } from "./utils.ts";
import "./segments.css";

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
  /** 现在不能选的原因。仍停得到，停在上面能看到。 */
  disabledReason?: string | undefined;
}

export interface SegmentsProps<T extends string = string> extends Omit<HTMLAttributes<HTMLDivElement>, "onChange" | "role" | "children" | "style">, Pick<RootProps, "style" | "ref"> {
  /** 这一组选的是什么。放在带标签的字段里时由字段说。 */
  label?: string | undefined;
  /** 现在的值。不在选项里时一项也不选中，仍能用 Tab 走进来。 */
  value: T | null | undefined;
  options: readonly SegmentOption<T>[];
  onChange: (value: T) => void;
  /** 只画图标，名字放进提示。 */
  iconOnly?: boolean | undefined;
  /** tabs 用在切换一块内容，radio 用在选一个值。 */
  as?: "radio" | "tabs" | undefined;
  /** 做成标签页时，对应内容的 id。 */
  panelId?: string | undefined;
  disabled?: boolean | undefined;
  size?: "xs" | Size | undefined;
  /** 占满一行，各段等宽。 */
  block?: boolean | undefined;
  /** 一行放不下时排成对齐的几行，每一段都看得见。 */
  wrap?: boolean | undefined;
}

/** 并排放得下的几个里选一个。整组只占一个 Tab 位，方向键走到哪就选到哪。 */
export function Segments<T extends string>({ label, value, options, onChange, iconOnly, as = "radio", panelId, disabled, size = "md", block, wrap, className, style, ref, ...rest }: SegmentsProps<T>) {
  const role = as === "tabs" ? "tab" : "radio";
  const walk = useRoving({ selector: `[role=${role}]`, orientation: "both", onMove: (element) => element.click() });
  const free = (option: SegmentOption<T>) => !option.disabled && !option.disabledReason;
  const stop = (options.find((option) => option.value === value && !option.disabled) ?? options.find(free))?.value;
  const longest = wrap ? Math.max(...options.map((option) => option.label.length)) : 0;
  const columns = wrap ? Math.min(options.length, longest > 11 ? 2 : longest > 7 || options.length === 5 || options.length === 6 ? 3 : 4) : undefined;
  return (
    <div ref={ref} role={as === "tabs" ? "tablist" : "radiogroup"} aria-label={label} {...rest} className={cx("du-foundation-segments", className)} data-size={size} data-block={block || undefined}
      data-columns={columns} style={{ ...(columns ? { "--_columns": columns } as CSSProperties : undefined), ...style }}
      // 用掉的方向键不再传出去：外面可能拿它翻页、快进。
      onKeyDown={(event) => { walk(event); if (event.defaultPrevented) event.stopPropagation(); }}>
      {options.map((option) => {
        const on = option.value === value, quiet = iconOnly || option.content !== undefined;
        const button = (
          <button key={option.value} type="button" role={role} disabled={disabled || option.disabled} aria-disabled={option.disabledReason ? true : undefined} tabIndex={option.value === stop ? 0 : -1}
            aria-selected={as === "tabs" ? on : undefined} aria-controls={as === "tabs" && on ? panelId : undefined} aria-checked={as === "tabs" ? undefined : on}
            aria-label={quiet ? option.label : undefined} onClick={() => { if (!on && !option.disabledReason) onChange(option.value); }}>
            {renderIcon(option.icon, size === "xs" ? "sm" : "md")}
            {option.content ?? (!iconOnly && <span>{option.label}</span>)}
            {option.count !== undefined && <small>{option.count > 99 ? "99+" : option.count}</small>}
          </button>
        );
        const hint = option.disabledReason ?? option.hint ?? (quiet ? option.label : undefined);
        return hint ? <Hint key={option.value} content={hint} shortcut={option.shortcut}>{button}</Hint> : button;
      })}
    </div>
  );
}
