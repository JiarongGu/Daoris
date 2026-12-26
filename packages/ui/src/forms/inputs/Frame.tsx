import type { ReactNode } from "react";
import type { RootProps } from "../../foundation/utils.ts";
import { Spinner } from "../../foundation/Spinner.tsx";
import { IconButton } from "../../foundation/Button.tsx";
import { cx } from "../core/base.ts";
import type { Size } from "../core/base.ts";
import { useWords } from "../core/words.tsx";
import type { Control } from "../field/Field.tsx";
import "../../foundation/input.css";
import "../styles/base.css";
import "../styles/field.css";

export interface FrameProps extends RootProps {
  control: Control;
  start?: ReactNode;
  end?: ReactNode;
  /** 前后的固定文字，例如 https:// 与 .com：贴边，有底色 */
  prefix?: ReactNode;
  suffix?: ReactNode;
  loading?: boolean;
  onClear?: (() => void) | false;
  multiline?: boolean;
  children: ReactNode;
}

/** 所有打字的框共用的外壳：边线、焦点、错误色、前后缀、清空与加载，只在这里画一次。 */
export function Frame({ control, start, end, prefix, suffix, loading, onClear, multiline, className, style, ref, children }: FrameProps) {
  const words = useWords();
  return (
    <div
      ref={ref}
      style={style}
      className={cx("du-foundation-field du-forms-frame", multiline && "is-multiline", control.disabled && "is-disabled", control.readOnly && "is-readonly", className)}
      data-size={control.size satisfies Size}
      data-tone={control.tone}
      // 点到框里的空白处也算点到输入框，且不打断正在进行的选字
      onMouseDown={(event) => {
        const target = event.target as HTMLElement;
        if (control.disabled || target.closest("input,textarea,button,a,[contenteditable],[role=option],[popover]")) return;
        event.preventDefault();
        event.currentTarget.querySelector<HTMLElement>("input,textarea,[contenteditable=true]")?.focus();
      }}
    >
      {prefix ? <span className="du-forms-affix is-start">{prefix}</span> : null}
      {start ? <span className="du-forms-slot">{start}</span> : null}
      {children}
      {loading || control.busy ? <span className="du-forms-slot du-forms-busy"><Spinner size="sm" /></span> : null}
      {onClear && !control.disabled && !control.readOnly ? (
        <IconButton size="xs" icon="close" label={words.clear} tabIndex={-1} onMouseDown={(event) => event.preventDefault()} onClick={onClear} className="du-forms-clear" />
      ) : null}
      {end ? <span className="du-forms-slot">{end}</span> : null}
      {suffix ? <span className="du-forms-affix is-end">{suffix}</span> : null}
    </div>
  );
}
