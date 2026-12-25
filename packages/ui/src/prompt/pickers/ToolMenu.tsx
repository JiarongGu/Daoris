import { PickerChip } from "../parts/chip.tsx";
import { EntryMenu, countOn } from "../parts/menu.tsx";
import type { ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/pickers.css";

export interface ToolMenuProps {
  entries: readonly ToolEntry[];
  label?: string;
  disabled?: boolean;
}

/** 加号。里面放什么由应用给：添加文件、截图、连接器、联网、语气。 */
export function ToolMenu({ entries, label, disabled }: ToolMenuProps) {
  const words = usePromptWords();
  const on = countOn(entries);
  const name = label ?? words.tools.title;
  return (
    <PickerChip bare icon="plus" className="du-prompt-plus" title={name} width={296} disabled={disabled} arrow={false} hint={name} aria-label={on ? `${name}，${words.tools.active(on)}` : name}
      panel={close => <EntryMenu label={name} entries={entries} onClose={close} />} />
  );
}
