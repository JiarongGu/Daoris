import type { RootProps } from "../foundation/utils.ts";
import { useImperativeHandle, useLayoutEffect, useRef, type HTMLAttributes, type ReactNode, type Ref } from "react";
import { type IconSource } from "../foundation/icon.tsx";
import { IconButton } from "../foundation/button.tsx";
import { cx, useRoving } from "./base.ts";
import "./canvas.css";

export interface ToolButtonProps extends RootProps<HTMLButtonElement> {
  icon: IconSource;
  label: string;
  shortcut?: string;
  /** 开关或当前项。不给就是普通按钮。 */
  pressed?: boolean;
  open?: boolean;
  /** 不能用时仍占着焦点，提示照样看得到。 */
  disabled?: boolean;
  danger?: boolean;
  /** 工具正在连续使用。 */
  stays?: boolean;
  onClick: () => void;
  onDoublePress?: () => void;
}

/** 一枚只有图标的按钮，名字和快捷键在提示里。 */
export function ToolButton({ icon, label, shortcut, pressed, open, disabled, danger, stays, onClick, onDoublePress, className, style, ref }: ToolButtonProps) {
  return (
    <IconButton style={style} ref={ref} className={cx("du-canvas-button", className)} icon={icon} label={label} shortcut={shortcut} pressed={pressed} tone={danger ? "danger" : pressed ? "accent" : undefined}
      aria-expanded={open} aria-disabled={disabled || undefined} data-stays={stays ? "" : undefined}
      onClick={onClick} onDoubleClick={disabled ? undefined : onDoublePress} />
  );
}

export interface ToolStripProps extends Omit<HTMLAttributes<HTMLDivElement>, "children"> {
  label: string;
  orientation?: "horizontal" | "vertical";
  children: ReactNode;
  ref?: Ref<HTMLDivElement>;
}

/** 一排按钮只占一个 Tab 位，方向键在里面走。 */
export function ToolStrip({ label, orientation = "horizontal", className, children, ref, ...rest }: ToolStripProps) {
  const strip = useRef<HTMLDivElement>(null);
  useImperativeHandle(ref, () => strip.current!, []);
  const onKeyDown = useRoving({ selector: "button", orientation: "both" });
  const settle = (active: Element | null) => {
    const buttons = [...strip.current?.querySelectorAll<HTMLButtonElement>("button") ?? []];
    const usable = (button: HTMLButtonElement) => button.getAttribute("aria-disabled") !== "true";
    const stop = buttons.find((button) => button === active)
      ?? buttons.find((button) => button.dataset.stop !== undefined && usable(button)) ?? buttons.find(usable) ?? buttons[0];
    for (const button of buttons) {
      button.tabIndex = button === stop ? 0 : -1;
      if (button === stop) button.dataset.stop = "";
      else delete button.dataset.stop;
    }
  };
  useLayoutEffect(() => settle(strip.current?.contains(document.activeElement) ? document.activeElement : null));
  return (
    <div {...rest} ref={strip} role="toolbar" aria-label={label} aria-orientation={orientation} data-orientation={orientation}
      className={cx("du-canvas-toolbar", className)} onKeyDown={onKeyDown} onFocus={(event) => settle(event.target.closest("button"))}>
      {children}
    </div>
  );
}

export const StripRule = () => <span className="du-canvas-rule" aria-hidden="true" />;
