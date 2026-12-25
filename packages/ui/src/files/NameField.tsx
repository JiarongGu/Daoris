import { InlineField } from "../forms/inputs/Inline.tsx";
import { checkName, splitName } from "./format.ts";

export interface NameFieldProps {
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
  className?: string;
}

/** 文件的名字，就地改。重名、不能用的字符当场说，扩展名变了提醒一声。 */
export function NameField({ value, taken = [], folder, fresh, label = "新名字", placeholder, validate, onCommit, onCancel, className }: NameFieldProps) {
  return <InlineField value={value} label={label} placeholder={placeholder} fresh={fresh} stem={!folder} className={className}
    check={(name) => validate ? validate(name) : checkName(name, taken)}
    warn={(name) => !folder && value !== "" && splitName(name).extension.toLowerCase() !== splitName(value).extension.toLowerCase() ? "扩展名变了，可能打不开" : undefined}
    onCommit={onCommit} onClose={(_, saved) => { if (!saved) onCancel(); }} />;
}
