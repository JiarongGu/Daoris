import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { PickerChip } from "../parts/Chip.tsx";
import { EntryMenu, countOn } from "../parts/EntryMenu.tsx";
import type { ToolEntry } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/pickers.css";

export interface ToolMenuProps extends RootProps<HTMLButtonElement> {
  entries: readonly ToolEntry[];
  label?: string;
  disabled?: boolean;
}

/** 加号。里面放什么由应用给：添加文件、截图、连接器、联网、语气。 */
export function ToolMenu({ entries, label, disabled, className, style, ref }: ToolMenuProps) {
  const words = usePromptWords();
  const on = countOn(entries);
  const name = label ?? words.tools.title;
  return (
    <PickerChip style={style} ref={ref} bare icon="plus" className={cx("du-prompt-plus", className)} title={name} width={296} disabled={disabled} arrow={false} hint={name} aria-label={on ? `${name}，${words.tools.active(on)}` : name}
      panel={close => <EntryMenu label={name} entries={entries} onClose={close} />} />
  );
}
