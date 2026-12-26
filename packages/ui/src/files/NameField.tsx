import type { RootProps } from "../foundation/utils.ts";
import { useFileWords } from "./words.ts";
import { InlineField } from "../forms/inputs/Inline.tsx";
import { checkName, splitName } from "./format.ts";

export interface NameFieldProps extends RootProps<HTMLSpanElement> {
  value: string;
  /** 同一层已有的名字，不含自己。 */
  taken?: readonly string[];
  /** 文件夹没有扩展名，整个名字一起选中。 */
  folder?: boolean;
  /** 正在起第一个名字：不改也算确定。 */
  fresh?: boolean;
  label?: string;
  placeholder?: string;
  /** 替换内置的名字检查。返回 null 表示可以用。 */
  validate?: (name: string) => string | null;
  onCommit: (name: string) => void;
  onCancel: () => void;
}

/** 文件的名字，就地改。重名、不能用的字符当场说，扩展名变了提醒一声。 */
export function NameField({ value, taken = [], folder, fresh, label: ownLabel, placeholder, validate, onCommit, onCancel, className, style, ref }: NameFieldProps) {
  const w = useFileWords();
  const label = ownLabel ?? w.newName;
  return <InlineField style={style} ref={ref} value={value} label={label} placeholder={placeholder} fresh={fresh} stem={!folder} className={className}
    check={(name) => validate ? validate(name) : checkName(w, name, taken)}
    warn={(name) => !folder && value !== "" && splitName(name).extension.toLowerCase() !== splitName(value).extension.toLowerCase() ? w.extensionChanged : undefined}
    onCommit={onCommit} onClose={(_, saved) => { if (!saved) onCancel(); }} />;
}
