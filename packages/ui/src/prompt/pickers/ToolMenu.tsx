import type { RootProps } from "../../foundation/utils.ts";
import { cx } from "../../foundation/utils.ts";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { PromptChip } from "../parts/Chip.tsx";
import { usePromptWords } from "../words.tsx";
import "../styles/pickers.css";

export interface ToolMenuProps extends RootProps<HTMLButtonElement> {
  entries: MenuEntryList;
  label?: string;
  disabled?: boolean;
}

/** 开着几项，含下一级里的。 */
const countOn = (entries: MenuEntryList): number => entries.reduce<number>((sum, entry) => sum + (entry && "checked" in entry && entry.checked ? 1 : 0) + (entry && "entries" in entry && entry.entries ? countOn(entry.entries) : 0), 0);

/** 加号。里面放什么由应用给：添加文件、截图、连接器、联网、语气。只有一件能做时，按下就做，不用先开单子。 */
export function ToolMenu({ entries, label, disabled, className, style, ref }: ToolMenuProps) {
  const words = usePromptWords(), on = countOn(entries), name = label ?? words.tools.title, [one, ...more] = entries.filter(entry => !!entry && entry.type !== "separator");
  if (one && !more.length && (!one.type || one.type === "item") && !one.entries && one.checked === undefined)
    return <PromptChip style={style} ref={ref} bare icon="plus" className={cx("du-prompt-plus", className)} disabled={disabled || one.disabled} hint={one.disabledReason ?? one.label} aria-label={one.label} onClick={one.onSelect} />;
  return (
    <Menu label={name} side="top" entries={entries}
      trigger={<PromptChip style={style} ref={ref} bare icon="plus" className={cx("du-prompt-plus", className)} disabled={disabled} hint={name} aria-label={on ? `${name}，${words.tools.active(on)}` : name} />} />
  );
}
