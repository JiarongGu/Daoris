/** 选中几行以后能做的事。浮在末尾，没选时不在。 */
import { Button, CopyButton } from "../../foundation/Button.tsx";
import { PickedBar } from "../../foundation/PickedBar.tsx";
import type { IconSource } from "../../foundation/Icon.tsx";
import type { LineRange } from "../core/ranges.ts";
import { useWords } from "../words.ts";
import "../styles/base.css";

export interface LineAction {
  id: string;
  label: string;
  icon?: IconSource;
  /** 单个字母的，停在行上按它就做；组合键只写在菜单里，由应用自己监听。 */
  shortcut?: string;
  danger?: boolean;
  disabled?: boolean;
  /**
   * 选的可以不止一段。代码给原文；变更里的行带着增减号，不相连的各段前面有自己的 `@@`。
   * 变更的行号是所选那一侧的，两侧都有时按新文件；补丁没写行号时没有。
   */
  onSelect: (lines: readonly LineRange[], text: string) => void;
}

export function PickedLines({ count, missed, copied, actions, onAction, onClear }: {
  count: number; /** 选区跨过、但没有内容可带的行。 */ missed?: { count?: number };
  copied: () => string; actions: readonly LineAction[]; onAction: (action: LineAction) => void; onClear: () => void;
}) {
  const words = useWords();
  return (
    <PickedBar floating className="du-developer-picked" label={words.pickedActions} text={<>{words.pickedCount(count)}{missed && <>{" "}<small>{words.pickedMissed(missed.count)}</small></>}</>} onClear={onClear}>
      <CopyButton size="xs" value={copied} label={words.copySelected} />
      {actions.map((action) => <Button key={action.id} size="xs" variant="ghost" icon={action.icon} disabled={action.disabled} onClick={() => onAction(action)}>{action.label}</Button>)}
    </PickedBar>
  );
}
