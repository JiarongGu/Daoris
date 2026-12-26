/*
  对话下面的一组：正在用哪个模型，推理到哪一档。对话已经在进行，换哪一样都真的会有人接手，所以两枚都是选定才算，翻一翻不算。
  模型那一枚只说要换，打开什么由应用决定，通常是 ModelCatalogue；强度就地选一档。
  已经选定、还没换上的那一样改写成将要用的，等着时带一个时钟，正在换时转着；读屏时先说现在的，再说之后的。
  实际用的和所选的不同时，强度那一枚标出来，原因停在上面看得到。几位都在时，前面放 RunRoster。
*/
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import type { ReactNode } from "react";
import { Spinner } from "../../foundation/Spinner.tsx";
import { PromptChip } from "../parts/Chip.tsx";
import { usePromptWords } from "../words.tsx";
import { EffortPicker, effortName, type EffortChipProps, type EffortPickerProps } from "./EffortPicker.tsx";
import "../styles/pickers.css";

export interface RunSwitchProps extends RootProps<HTMLSpanElement> {
  /** 整组的名字，给读屏。 */
  label: string;
  /** 正在用的模型叫什么。 */
  name: string;
  /** 已经选定、还没换上的模型。只换强度时名字和现在的一样。 */
  next?: { name: string; /** 已经在换，不再是等着。 */ arriving?: boolean | undefined } | undefined;
  /** 停在模型那一枚上时说明它能做什么。 */
  hint?: ReactNode;
  /** 应用的目录正开着。 */
  open?: boolean | undefined;
  onOpen: () => void;
  /** 不给就没有强度那一枚。`value` 有 next 时是将要用的那一档，`now` 是正在用的那一档。 */
  effort?: EffortPickerProps & Pick<EffortChipProps, "busy" | "description" | "resettable" | "onOpenChange"> & { now?: string | undefined; /** 上一次实际用的不是所选的这一档时，说明这件事的一句。等着换的时候不说。 */ strayed?: string | undefined } | undefined;
  /** 放在最前面的一枚，例如几位里说的是谁。 */
  start?: ReactNode;
}

export function RunSwitch({ label, name, next, hint, open = false, onOpen, effort, start, className, style, ref }: RunSwitchProps) {
  const words = usePromptWords(), moving = !!next && next.name !== name;
  const { now, strayed, ...level } = effort ?? {}, waits = !!next && !!effort && (moving || now !== effort.value), off = waits || now !== undefined && now !== effort?.value ? undefined : strayed;
  const mark = next?.arriving ? <Spinner size="sm" /> : "clock" as const;
  const named = (id: string | undefined) => effortName(words, effort?.efforts ?? [], id);
  return (
    <span style={style} ref={ref} role="group" aria-label={label} className={cx("du-prompt-run-switch", className)}>
      {start}
      <PromptChip data-part="model" opens icon={moving ? mark : undefined} tone={moving ? "accent" : "neutral"} hint={hint ?? words.model.title} aria-haspopup="dialog" aria-expanded={open}
        aria-label={words.list([words.model.current(name), ...moving ? [words.model.next(next.name)] : []])} onClick={onOpen}
        onKeyDown={event => { if (event.key === "ArrowUp" || event.key === "ArrowDown") { event.preventDefault(); onOpen(); } }}>
        {moving ? next.name : name}
      </PromptChip>
      {effort && <EffortPicker {...level as typeof effort} icon={waits ? mark : off ? "warning" : undefined} tone={waits ? "accent" : off ? "warning" : "neutral"} hint={off}
        {...waits ? { "aria-label": words.list([words.effort.current(named(now)), words.model.next(named(effort.value))]) } : off ? { "aria-label": words.list([words.effort.current(named(effort.value)), off]) } : {}} />}
    </span>
  );
}
