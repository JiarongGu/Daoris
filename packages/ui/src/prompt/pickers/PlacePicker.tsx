/* 在哪里做：文件夹、分支、本机还是别处。一样样单独给，不用的不出现。 */
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { TextButton } from "../../foundation/button.tsx";
import type { IconName } from "../../foundation/icon.tsx";
import { OptionList, filterOptions, type OptionItem } from "../core/options.tsx";
import { PickerChip } from "../parts/chip.tsx";
import type { PlaceOption } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/options.css";
import "../styles/pickers.css";

export interface OptionPickerProps extends RootProps<HTMLButtonElement> {
  label: string;
  icon?: IconName;
  options: readonly PlaceOption[];
  value: string | null;
  onChange: (id: string) => void;
  /** 没选时显示的字。 */
  empty?: string;
  search?: string;
  /** 搜不到时可以照输入的名字新建。 */
  onCreate?: ((name: string) => void) | undefined;
  createLabel?: (name: string) => string;
  createIcon?: IconName;
  /** 哪些输入可以照着新建，不给就都可以。 */
  creates?: (name: string) => boolean;
  /** 列表里有同名的也可以新建：名字相同，去处可以不同。能不能建由 `creates` 说。 */
  repeats?: boolean;
  /** 列表下面多一个入口：选择文件夹。 */
  more?: { label: string; icon?: IconName; onSelect: () => void } | undefined;
  width?: number;
  /** 列表先往哪边开。下面还空着时往下，正在写的字不会被盖住。 */
  side?: "top" | "bottom";
  disabled?: boolean;
  folds?: boolean;
}

/** 名字已经写在左边，右边只写它在哪个文件夹里。放不下时留住末尾，那一头才分得出彼此。 */
function PathNote({ name, path }: { name: string; path: string }) {
  const parts = path.replace(/[\\/]+$/, "").split(/(?=[\\/])/), above = parts.length > 1 && parts.at(-1)!.slice(1) === name ? parts.slice(0, -1).join("") : path;
  return <span className="du-prompt-path" title={path}><bdi dir="ltr">{above}</bdi></span>;
}

/** 一枚对应一个列表。任务的字段、语气、项目都能用它。 */
export function OptionPicker({ label, icon, options, value, onChange, empty, search, onCreate, createLabel, createIcon = "plus", creates, repeats, more, width = 300, side, disabled, folds, className, style, ref }: OptionPickerProps) {
  const [query, setQuery] = useState("");
  const current = options.find(option => option.id === value);
  const name = query.trim();
  const making = "\u0000create";
  const items: OptionItem[] = filterOptions(options.map(option => ({ id: option.id, label: option.name, detail: option.description, icon: option.icon, unavailable: option.unavailable, group: option.group,
    ...(option.path ? { trailing: <PathNote name={option.name} path={option.path} />, keywords: [option.path] } : {}) })), query);
  if (onCreate && name && (creates?.(name) ?? true) && (repeats || !options.some(option => option.name === name))) items.push({ id: making, label: createLabel?.(name) ?? name, icon: createIcon });
  const now = current?.name ?? value ?? empty ?? label;
  return (
    <PickerChip className={className} style={style} ref={ref} icon={icon ?? current?.icon} folds={folds} title={label} width={width} {...(side ? { side } : {})} disabled={disabled} hint={`${label}：${now}`} aria-label={`${label}：${now}`} data-chosen={current && !current.ask ? "" : undefined} onOpenChange={() => setQuery("")}
      panel={close => <OptionList label={label} items={items} filter={false} value={value} {...(search || onCreate ? { search: search ?? label, query, onQueryChange: setQuery } : {})}
        onSelect={id => { if (id === making) onCreate?.(name); else onChange(id); close(); }}
        footer={more ? <TextButton tone="neutral" icon={more.icon ?? "folderOpen"} onClick={() => { close(); more.onSelect(); }} className="du-prompt-link">{more.label}</TextButton> : undefined} />}>
      {current?.ask ?? now}
    </PickerChip>
  );
}

export interface PlacePickerProps extends RootProps {
  /** 文件夹这一枚的名字。列表里不只有文件夹时换一个。 */
  label?: string;
  folders?: readonly PlaceOption[];
  folder?: string | null;
  onFolder?: (id: string) => void;
  onOtherFolder?: () => void;
  /** 可以直接输入路径或新项目名。用列表原有的新建行，文案由调用方给。 */
  entry?: Pick<OptionPickerProps, "search" | "creates" | "onCreate" | "createLabel" | "createIcon">;
  branches?: readonly PlaceOption[];
  branch?: string | null;
  onBranch?: (id: string) => void;
  onCreateBranch?: (name: string) => void;
  /** 本机、独立副本、云端。 */
  wheres?: readonly PlaceOption[];
  where?: string | null;
  onWhere?: (id: string) => void;
  /** 列表先往哪边开。 */
  side?: "top" | "bottom";
  /** 已经开始的工作不能搬家，只显示。 */
  disabled?: boolean;
}

export function PlacePicker({ label, folders, folder = null, onFolder, onOtherFolder, entry, branches, branch = null, onBranch, onCreateBranch, wheres, where = null, onWhere, side, disabled, className, style, ref }: PlacePickerProps) {
  const words = usePromptWords();
  const place = words.place, at = folders?.find(option => option.id === folder), open = side ? { side } : {};
  return (
    <div style={style} ref={ref} className={cx("du-prompt-places", className)} role="group" aria-label={place.title}>
      {folders && onFolder && <OptionPicker label={label ?? place.folder} {...open} icon={at?.ask ? "folderPlus" : at?.icon ?? "folder"} options={folders} value={folder} onChange={onFolder} empty={place.none} disabled={disabled}
        {...(entry ? { search: place.typeFolder, width: 400, ...entry } : folders.length > 6 ? { search: place.searchFolder } : {})} more={onOtherFolder ? { label: place.other, onSelect: onOtherFolder } : undefined} />}
      {wheres && onWhere && <OptionPicker {...open} label={place.where} options={wheres} value={where} onChange={onWhere} disabled={disabled} />}
      {branches && onBranch && <OptionPicker {...open} label={place.branch} icon="branch" options={branches} value={branch} onChange={onBranch} search={place.search} onCreate={onCreateBranch} createLabel={place.create} disabled={disabled} />}
    </div>
  );
}
