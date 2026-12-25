import { useRef, useState, type CSSProperties, type ReactNode, type RefObject } from "react";
import { useMenuFloat } from "../foundation/float.ts";
import { Segments as Choices, type SegmentsProps as ChoiceProps } from "../foundation/segments.tsx";
import { Spinner } from "../foundation/spinner.tsx";
import { Button, IconButton, type ButtonSize } from "../foundation/button.tsx";
import { cx } from "./core/hooks.ts";
import { type MediaIconName, Icon } from "./core/icons.tsx";
import "./styles/base.css";

/* 目录内部共用的小控件，不对外导出。 */

export interface RangeProps {
  label: string;
  value: number;
  min?: number;
  max?: number;
  step?: number;
  /** 双击回到的值。 */
  rest?: number;
  /** 读屏念的话，例如“80%”。 */
  text?: string;
  disabled?: boolean;
  className?: string;
  onChange: (value: number) => void;
}

/** 平台自己的滑块，换了样子，键盘和触摸都是现成的。 */
export function Range({ label, value, min = 0, max = 1, step = 0.01, rest, text, disabled, className, onChange }: RangeProps) {
  const share = max > min ? (value - min) / (max - min) * 100 : 0;
  return (
    <input type="range" className={cx("du-media-range", className)} aria-label={label} aria-valuetext={text} title={label}
      min={min} max={max} step={step} value={value} disabled={disabled}
      style={{ "--du-media-share": `${share}%` } as CSSProperties}
      onChange={(event) => onChange(event.currentTarget.valueAsNumber)}
      onDoubleClick={rest === undefined ? undefined : () => onChange(rest)} />
  );
}

export interface Option<T extends string = string> {
  value: T;
  label: string;
  icon?: MediaIconName;
}

export type SegmentsProps<T extends string> = Pick<ChoiceProps<T>, "label" | "value" | "onChange" | "disabled"> & { options: readonly Option<T>[]; className?: string };

/** 并排放得下的几个选项，选一个。 */
export const Segments = <T extends string>({ options, className, ...rest }: SegmentsProps<T>) =>
  <Choices {...rest} className={cx("du-media-segments", className)} options={options.map(({ icon, ...option }) => ({ ...option, icon: icon && <Icon name={icon} size="md" /> }))} />;

export interface MenuGroup {
  label: string;
  value: string;
  options: readonly Option[];
  onChange: (value: string) => void;
}

export interface MenuProps {
  label: string;
  groups: readonly MenuGroup[];
  icon?: MediaIconName;
  /** 按钮上直接写的字，例如当前速度。 */
  children?: ReactNode;
  size?: ButtonSize;
  pressed?: boolean;
  disabled?: boolean;
  onOpenChange?: (open: boolean) => void;
}

/** 一组或几组单选的菜单。默认往上开：按钮多在画面下沿，底下没有地方。 */
export function Menu({ label, groups, icon, children, size, pressed, disabled, onOpenChange }: MenuProps) {
  const trigger = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false);
  const change = (next: boolean) => { setOpen(next); onOpenChange?.(next); };
  const opener = { ref: trigger, size, disabled, tone: pressed ? "accent" as const : undefined, "aria-haspopup": "menu" as const, "aria-expanded": open, onClick: () => change(!open) };
  return (
    <>
      {children
        ? <Button {...opener} variant="ghost" icon={icon && <Icon name={icon} />} aria-label={label} aria-pressed={pressed} hint={label}>{children}</Button>
        : <IconButton {...opener} icon={<Icon name={icon ?? "more"} size={size === "sm" ? "md" : "lg"} />} label={label} pressed={pressed} />}
      {open && <Groups label={label} groups={groups} anchor={trigger} onClose={() => change(false)} />}
    </>
  );
}

function Groups({ label, groups, anchor, onClose }: Pick<MenuProps, "label" | "groups"> & { anchor: RefObject<HTMLElement | null>; onClose: () => void }) {
  const float = useMenuFloat({ anchor: () => anchor.current, side: "top", align: "center", onClose });
  return (
    <div {...float} role="menu" aria-label={label} className="du-media-menu">
      {groups.map((group) => (
        <div key={group.label} role="group" aria-label={group.label}>
          {groups.length > 1 && <div className="du-media-menu-title" aria-hidden="true">{group.label}</div>}
          {group.options.map((option) => (
            <button key={option.value} type="button" role="menuitemradio" aria-checked={option.value === group.value} tabIndex={-1}
              onClick={() => { group.onChange(option.value); onClose(); }}>
              <span className="du-media-menu-mark"><Icon name="check" size="md" /></span>
              {option.label}
            </button>
          ))}
        </div>
      ))}
    </div>
  );
}

/** 盖在画面正中的等待。晚一点才出现，快的时候不闪。 */
export function Waiting({ label }: { label: string }) {
  return <span className="du-media-waiting"><Spinner size="xl" label={label} /></span>;
}

export interface TroubleProps {
  icon?: MediaIconName;
  children: ReactNode;
  /** 出错时会读出来；只是没有内容时不打断人。 */
  urgent?: boolean;
  action?: ReactNode;
  compact?: boolean;
}

/** 没有、没到、坏了：一个图标、一句话、一个出路。 */
export function Trouble({ icon = "warning", children, urgent, action, compact }: TroubleProps) {
  return (
    <div className="du-media-trouble" role={urgent ? "alert" : undefined} data-compact={compact ? "" : undefined}>
      <Icon name={icon} size={compact ? "lg" : "xl"} />
      <p>{children}</p>
      {action}
    </div>
  );
}
