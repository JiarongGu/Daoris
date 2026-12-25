/* 输入栏下沿的一枚：图标、名字、小箭头。窄了收起文字，名字仍读得到。 */
import { useCallback, useRef, useState, type ComponentPropsWithRef, type ReactNode } from "react";
import { Hint } from "../../foundation/hint.tsx";
import { Icon, renderIcon, type IconSource } from "../../foundation/icon.tsx";
import { cx } from "../../foundation/utils.ts";
import { Layer } from "../core/layer.tsx";
import "../styles/chip.css";
import "../styles/composer.css";

export type ChipTone = "neutral" | "accent" | "warning" | "danger";

export interface PromptChipProps extends Omit<ComponentPropsWithRef<"button">, "children"> {
  icon?: IconSource | undefined;
  children?: ReactNode;
  /** 名字后面的浅字，例如推理强度。 */
  extra?: ReactNode;
  tone?: ChipTone | undefined;
  /** 只画图标。 */
  bare?: boolean | undefined;
  /** 输入栏或下面那一行变窄时先收起文字，名字仍读得出来。 */
  folds?: boolean | undefined;
  /** 画向下的小箭头。 */
  opens?: boolean | undefined;
  hint?: ReactNode;
  shortcut?: string | undefined;
}

export function PromptChip({ icon, children, extra, tone = "neutral", bare, folds, opens, hint, shortcut, className, type = "button", ...rest }: PromptChipProps) {
  const button = (
    <button {...rest} type={type} data-tone={tone} className={cx("du-prompt-chip", bare && "du-prompt-chip-bare", folds && "du-prompt-chip-folds", className)}>
      {renderIcon(icon, "md")}
      {!bare && children !== undefined && <span className="du-prompt-chip-label">{children}</span>}
      {!bare && extra !== undefined && extra !== "" && <span className="du-prompt-chip-extra">{extra}</span>}
      {opens && !bare && <Icon name="chevronDown" size="xs" className="du-prompt-chip-arrow" />}
    </button>
  );
  return hint ? <Hint content={hint} shortcut={shortcut} disabled={rest["aria-expanded"] === true}>{button}</Hint> : button;
}

export interface PickerChipProps extends Omit<PromptChipProps, "onClick" | "opens"> {
  /** 弹出面板的名字。 */
  title: string;
  /** 面板内容。close 关掉面板，焦点回到这一枚。 */
  panel: (close: () => void) => ReactNode;
  width?: number;
  maxHeight?: number;
  align?: "start" | "center" | "end";
  side?: "top" | "bottom";
  open?: boolean;
  onOpenChange?: (open: boolean) => void;
  arrow?: boolean;
}

export function PickerChip({ title, panel, width = 320, maxHeight, align = "start", side = "top", open, onOpenChange, arrow = true, hint, ...rest }: PickerChipProps) {
  const anchor = useRef<HTMLButtonElement>(null);
  const [own, setOwn] = useState(false);
  const shown = open ?? own;
  const shut = rest["aria-disabled"] === true;
  const set = useCallback((next: boolean) => { if (next && shut) return; setOwn(next); onOpenChange?.(next); }, [onOpenChange, shut]);
  return (
    <>
      <PromptChip {...rest} ref={anchor} opens={arrow} hint={hint} aria-haspopup="dialog" aria-expanded={shown} onClick={() => set(!shown)}
        onKeyDown={event => { if ((event.key === "ArrowUp" || event.key === "ArrowDown") && !shown) { event.preventDefault(); set(true); } }} />
      <Layer open={shown} onClose={() => set(false)} anchor={anchor} label={title} width={width} align={align} side={side} {...(maxHeight ? { maxHeight } : {})}>
        {panel(() => set(false))}
      </Layer>
    </>
  );
}
