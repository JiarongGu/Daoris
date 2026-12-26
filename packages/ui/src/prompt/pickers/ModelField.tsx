/* 表单里的一格：看着是一格下拉，打开的是模型目录。放进 Field 就有它的名字和说明。 */
import { useId, useRef, useState } from "react";
import { useWords } from "../../forms/core/words.tsx";
import { useControl, type ControlProps } from "../../forms/field/Field.tsx";
import { IconButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { cx, isComposing, type RootProps } from "../../foundation/utils.ts";
import type { ModelOption, RunChoice } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { ModelCatalogue, type ModelCatalogueProps } from "./ModelCatalogue.tsx";

export interface ModelFieldProps extends ControlProps, Pick<ModelCatalogueProps, "models" | "makers" | "recent" | "onName" | "efforts">, RootProps {
  value: string | undefined;
  /** 眼下的强度。给了 `efforts`，目录里就能一起调。 */
  effort?: string | undefined;
  /** 定下来的模型，和已经按它理顺的强度。 */
  onSelect: (model: ModelOption, choice: RunChoice) => void;
  /** 给了就能清空。 */
  onClear?: (() => void) | undefined;
  /** 没有选时格子里的字。 */
  placeholder?: string | undefined;
}

export function ModelField({ models, makers, recent, onName, efforts, value, effort, onSelect, onClear, placeholder, className, style, ref, ...rest }: ModelFieldProps) {
  const words = usePromptWords(), forms = useWords(), control = useControl(rest), text = useId(), anchor = useRef<HTMLButtonElement>(null);
  const [open, setOpen] = useState(false), [start, setStart] = useState("");
  const name = value === undefined ? undefined : models.find(({ id }) => id === value)?.name ?? value, still = control.disabled || control.readOnly;
  const show = (from = "") => { if (still) return; setStart(from); setOpen(true); };
  const clear = () => { onClear?.(); anchor.current?.focus(); };
  const label = control.region["aria-labelledby"];
  return (
    <div style={style} ref={ref} className={cx("du-forms-select", className)}>
      <div className={cx("du-foundation-field du-forms-frame", open && "is-active", control.disabled && "is-disabled", control.readOnly && "is-readonly")} data-size={control.size} data-tone={control.tone}>
        <button {...control.native} {...(label ? { "aria-labelledby": `${label} ${text}` } : {})} ref={anchor} type="button" className="du-forms-input du-forms-select-face" disabled={control.disabled}
          aria-haspopup="dialog" aria-expanded={open} title={name} onClick={() => show()}
          onKeyDown={event => {
            if (still || isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
            if (event.key === "ArrowDown" || event.key === "ArrowUp") { event.preventDefault(); show(); }
            else if (onClear && value !== undefined && (event.key === "Backspace" || event.key === "Delete")) { event.preventDefault(); clear(); }
            // 直接打字就是在找：第一个字已经在搜索框里。
            else if (event.key.length === 1 && event.key !== " ") { event.preventDefault(); show(event.key); }
          }}>
          <span id={text} className={cx("du-forms-select-label", name === undefined && "du-forms-hintish")}>{name ?? placeholder ?? words.model.choose}</span>
        </button>
        {onClear && value !== undefined && !still && <IconButton size="xs" icon="close" label={forms.clear} tabIndex={-1} onClick={clear} className="du-forms-clear" />}
        <span className="du-forms-select-arrow" aria-hidden="true"><Icon name="chevronUpDown" size="sm" /></span>
      </div>
      <ModelCatalogue open={open} onOpenChange={setOpen} start={start} models={models} makers={makers} recent={recent} onName={onName} efforts={efforts} value={{ model: value ?? "", ...(effort === undefined ? {} : { effort }) }}
        onChange={choice => { const model = models.find(item => item.id === choice.model); if (model) onSelect(model, choice); }} />
    </div>
  );
}
