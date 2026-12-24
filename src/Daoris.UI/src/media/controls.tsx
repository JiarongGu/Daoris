import { useEffect, useId, useRef, type CSSProperties, type KeyboardEvent, type ReactNode, type ToggleEvent } from "react";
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

const forward = ["ArrowRight", "ArrowDown"];
const backward = ["ArrowLeft", "ArrowUp"];

export interface SegmentsProps<T extends string> {
  label: string;
  value: T;
  options: readonly Option<T>[];
  onChange: (value: T) => void;
  disabled?: boolean;
  className?: string;
}

/** 并排放得下的几个选项，选一个。方向键走到哪就选到哪。 */
export function Segments<T extends string>({ label, value, options, onChange, disabled, className }: SegmentsProps<T>) {
  const group = useRef<HTMLDivElement>(null);
  const known = options.some((option) => option.value === value);
  const walk = (event: KeyboardEvent, index: number) => {
    const by = forward.includes(event.key) ? 1 : backward.includes(event.key) ? -1 : 0;
    if (!by) return;
    event.preventDefault();
    event.stopPropagation();
    const next = (index + by + options.length) % options.length;
    onChange(options[next].value);
    group.current?.querySelectorAll<HTMLButtonElement>("[role=radio]")[next]?.focus();
  };
  return (
    <div ref={group} role="radiogroup" aria-label={label} className={cx("du-media-segments", className)}>
      {options.map((option, index) => {
        const checked = option.value === value;
        return (
          <button key={option.value} type="button" role="radio" aria-checked={checked} disabled={disabled}
            tabIndex={checked || (!known && index === 0) ? 0 : -1}
            onClick={() => onChange(option.value)} onKeyDown={(event) => walk(event, index)}>
            {option.icon && <Icon name={option.icon} size={16} />}
            <span>{option.label}</span>
          </button>
        );
      })}
    </div>
  );
}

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

/** 贴着按钮放：哪边宽敞往哪边开。 */
function place(menu: HTMLElement, trigger: HTMLElement) {
  const { clientWidth, clientHeight } = document.documentElement;
  const box = trigger.getBoundingClientRect();
  const above = box.top > clientHeight - box.bottom;
  const endwise = box.left + box.width / 2 > clientWidth / 2;
  Object.assign(menu.style, {
    top: above ? "auto" : `${box.bottom + 6}px`,
    bottom: above ? `${clientHeight - box.top + 6}px` : "auto",
    left: endwise ? "auto" : `${Math.max(8, box.left)}px`,
    right: endwise ? `${Math.max(8, clientWidth - box.right)}px` : "auto",
    maxHeight: `${Math.max(120, (above ? box.top : clientHeight - box.bottom) - 16)}px`,
  });
}

/**
 * 一组或几组单选的菜单。用平台的 popover：浮在最上层，全屏和对话框里也不会被裁掉，
 * 点外面和 Escape 会收起，焦点自己回到按钮。
 */
export function Menu({ label, groups, icon, children, size, pressed, disabled, onOpenChange }: MenuProps) {
  const id = useId();
  const trigger = useRef<HTMLButtonElement>(null);
  const menu = useRef<HTMLDivElement>(null);

  // 页面一滚，菜单就和按钮脱开了，干脆收起
  useEffect(() => {
    const scroll = (event: Event) => {
      const element = menu.current;
      if (!element?.matches(":popover-open") || (event.target instanceof Node && element.contains(event.target))) return;
      element.hidePopover();
    };
    window.addEventListener("scroll", scroll, { capture: true, passive: true });
    return () => window.removeEventListener("scroll", scroll, { capture: true });
  }, []);

  const before = (event: ToggleEvent<HTMLDivElement>) => {
    if (event.newState === "open" && trigger.current) place(event.currentTarget, trigger.current);
  };
  const after = (event: ToggleEvent<HTMLDivElement>) => {
    const open = event.newState === "open";
    onOpenChange?.(open);
    if (!open) return;
    const items = event.currentTarget;
    (items.querySelector<HTMLElement>("[aria-checked=true]") ?? items.querySelector<HTMLElement>("button"))?.focus();
  };
  const walk = (event: KeyboardEvent<HTMLDivElement>) => {
    const items = [...event.currentTarget.querySelectorAll<HTMLButtonElement>("button")];
    const at = items.indexOf(document.activeElement as HTMLButtonElement);
    const next = event.key === "Home" ? 0 : event.key === "End" ? items.length - 1
      : forward.includes(event.key) ? (at + 1) % items.length
        : backward.includes(event.key) ? (at - 1 + items.length) % items.length : -1;
    // 菜单开着时，字母和方向键不该再去控制播放
    event.stopPropagation();
    if (event.key === "Tab") menu.current?.hidePopover();
    if (next < 0) return;
    event.preventDefault();
    items[next]?.focus();
  };

  const open = { ref: trigger, size, disabled, tone: pressed ? "accent" as const : undefined, popoverTarget: id, "aria-haspopup": "menu" as const };
  return (
    <>
      {children
        ? <Button {...open} variant="ghost" icon={icon && <Icon name={icon} />} aria-label={label} aria-pressed={pressed} hint={label}>{children}</Button>
        : <IconButton {...open} icon={<Icon name={icon ?? "more"} size={size === "sm" ? 16 : 18} />} label={label} pressed={pressed} />}
      <div ref={menu} id={id} popover="auto" role="menu" aria-label={label} className="du-media-menu"
        onBeforeToggle={before} onToggle={after} onKeyDown={walk}>
        {groups.map((group) => (
          <div key={group.label} role="group" aria-label={group.label}>
            {groups.length > 1 && <div className="du-media-menu-title" aria-hidden="true">{group.label}</div>}
            {group.options.map((option) => (
              <button key={option.value} type="button" role="menuitemradio" aria-checked={option.value === group.value} tabIndex={-1}
                onClick={() => {
                  group.onChange(option.value);
                  menu.current?.hidePopover();
                }}>
                <span className="du-media-menu-mark"><Icon name="check" size={15} /></span>
                {option.label}
              </button>
            ))}
          </div>
        ))}
      </div>
    </>
  );
}

/** 盖在画面正中的等待。晚一点才出现，快的时候不闪。 */
export function Waiting({ label }: { label: string }) {
  return <span className="du-media-waiting"><Spinner size={32} label={label} /></span>;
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
      <Icon name={icon} size={compact ? 18 : 24} />
      <p>{children}</p>
      {action}
    </div>
  );
}
