/* 输入栏上的一枚：现在是哪个模型。按下去打开模型目录，几个还是几百个都一样。 */
import { useRef, useState, type ReactNode } from "react";
import type { IconSource } from "../../foundation/icon.tsx";
import { PromptChip } from "../parts/chip.tsx";
import type { ModelOption } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { ModelCatalogue, type ModelCatalogueProps } from "./ModelCatalogue.tsx";
import { effortName } from "./EffortPicker.tsx";
import { effortsOf, modelOn } from "./run.ts";

type Listed = Omit<ModelCatalogueProps, "open" | "onOpenChange" | "start">;

function CatalogueChip({ catalogue, disabled, spoken, icon, extra }: { catalogue: Listed; disabled?: boolean | undefined; spoken?: string; icon?: IconSource | undefined; extra?: ReactNode }) {
  const words = usePromptWords(), [open, setOpen] = useState(false), anchor = useRef<HTMLButtonElement>(null);
  const { models, value: { model: id } } = catalogue, name = models.find(model => model.id === id)?.name, missing = !!id && name === undefined;
  return (
    <>
      <PromptChip ref={anchor} opens disabled={disabled} tone={name === undefined ? "warning" : "neutral"} hint={missing ? words.model.missing : words.model.title} icon={icon} extra={extra}
        aria-haspopup="dialog" aria-expanded={open} aria-label={spoken ?? (id ? words.model.current(name ?? id) : words.model.choose)} onClick={() => setOpen(true)}
        onKeyDown={event => { if (event.key === "ArrowUp" || event.key === "ArrowDown") { event.preventDefault(); setOpen(true); } }}>
        {name ?? (id || words.model.choose)}
      </PromptChip>
      <ModelCatalogue {...catalogue} open={open} onOpenChange={setOpen} />
    </>
  );
}

export interface ModelPickerProps extends Pick<ModelCatalogueProps, "makers" | "recent" | "onName"> {
  models: readonly ModelOption[];
  value: string | undefined;
  onChange: (id: string) => void;
  disabled?: boolean;
}

/** 只选模型。 */
export function ModelPicker({ value, onChange, disabled, ...listed }: ModelPickerProps) {
  return <CatalogueChip disabled={disabled} catalogue={{ ...listed, value: { model: value ?? "" }, onChange: ({ model }) => onChange(model) }} />;
}

export interface RunPickerProps extends Listed {
  disabled?: boolean;
}

/** 一枚里选齐：模型、推理强度、速度、账号。给了哪些就有哪些，定下来一起生效。 */
export function RunPicker({ disabled, ...catalogue }: RunPickerProps) {
  const words = usePromptWords(), { models, value, efforts, tiers, accounts } = catalogue;
  const model = models.find(item => item.id === value.model), account = accounts?.find(item => item.id === value.account);
  const fixed = model && effortsOf(modelOn(model, value.account), efforts ?? [])?.length === 0;
  const effort = efforts && value.effort !== undefined && !fixed ? effortName(words, efforts, value.effort) : undefined;
  const spoken = [words.model.current(model?.name ?? (value.model || words.none)), effort && words.effort.current(effort), account && words.account.current(account.name)].filter((word): word is string => !!word);
  return <CatalogueChip disabled={disabled} catalogue={catalogue} spoken={words.list(spoken)} icon={tiers?.find(item => item.id === value.tier)?.icon} extra={[effort, account?.name].filter(Boolean).join(" · ")} />;
}
