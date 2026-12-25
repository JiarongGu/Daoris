import { RangeInput } from "../foundation/input.tsx";
import { SearchField } from "../forms/inputs/Text.tsx";
import { listening } from "../navigation/overlay/Menu.tsx";
import type { MenuAction } from "../navigation/overlay/Menu.tsx";
import { useRef } from "react";
import type { ReactNode, Ref } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button, IconButton, TextButton } from "../foundation/button.tsx";
import "./base.css";
import "./navigate.css";
import { describeSelection, kindLabel } from "./format.ts";
import { FileGlyph } from "./glyph.tsx";
import { cx, useWidth } from "./hooks.ts";
import type { MenuEntry } from "../navigation/overlay/Menu.tsx";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import { Segments } from "../foundation/segments.tsx";
import type { FileEntry, FileGrouping, FileKind, FileLayout, FileSort, FileSortKey, FileTileSize } from "./types.ts";

const sortNames: Record<FileSortKey, string> = {
  manual: "手动排列",
  name: "名称",
  modified: "修改时间",
  created: "创建时间",
  size: "大小",
  kind: "类型",
  owner: "谁放的",
};

const groupNames: Record<FileGrouping, string> = { none: "不分组", kind: "按类型", modified: "按修改时间", owner: "按谁放的" };

/** 正反两个方向各叫什么，说人话，不说“升序”。 */
function directions(key: FileSortKey): [string, string] {
  if (key === "modified" || key === "created") return ["从旧到新", "从新到旧"];
  if (key === "size") return ["从小到大", "从大到小"];
  return ["从 A 到 Z", "从 Z 到 A"];
}

export interface FileToolbarProps {
  layout?: FileLayout;
  onLayoutChange?: (layout: FileLayout) => void;
  size?: FileTileSize;
  onSizeChange?: (size: FileTileSize) => void;

  sort?: FileSort;
  onSortChange?: (sort: FileSort) => void;
  sortChoices?: readonly FileSortKey[];
  groupBy?: FileGrouping;
  onGroupChange?: (groupBy: FileGrouping) => void;

  /** 只看这些类型。空的表示全都看。 */
  kinds?: readonly FileKind[];
  /** 每种有几个。没有的类型不列。 */
  kindCounts?: Partial<Record<FileKind, number>>;
  onKindsChange?: (kinds: readonly FileKind[]) => void;

  query?: string;
  onQueryChange?: (query: string) => void;
  searching?: boolean;
  searchPlaceholder?: string;
  /** 搜到几项，写在输入框里。 */
  found?: number;
  searchRef?: Ref<HTMLInputElement>;

  leading?: ReactNode;
  trailing?: ReactNode;
  className?: string;
}

/** 文件格上方的一条：筛选、排序、分组、换样子。每一块只在给了对应事件时出现。 */
export function FileToolbar(props: FileToolbarProps) {
  const { layout = "grid", size = "md", sort, groupBy = "none", kinds = [], kindCounts, sortChoices = ["name", "modified", "size", "kind"] } = props;
  const { onLayoutChange, onSizeChange, onSortChange, onGroupChange, onKindsChange, onQueryChange } = props;

  const sortItems: MenuEntry[] = [];
  if (sort && onSortChange) {
    for (const key of sortChoices) sortItems.push({ id: `sort:${key}`, label: sortNames[key], checked: sort.key === key, keepOpen: true, onSelect: () => onSortChange({ key, direction: key === "modified" || key === "created" || key === "size" ? "desc" : "asc" }) });
    if (sort.key !== "manual") {
      const [up, down] = directions(sort.key);
      sortItems.push({ type: "separator" });
      sortItems.push({ id: "asc", label: up, checked: sort.direction === "asc", keepOpen: true, onSelect: () => onSortChange({ ...sort, direction: "asc" }) });
      sortItems.push({ id: "desc", label: down, checked: sort.direction === "desc", keepOpen: true, onSelect: () => onSortChange({ ...sort, direction: "desc" }) });
    }
  }
  if (onGroupChange) {
    sortItems.push({ type: "separator" });
    (Object.keys(groupNames) as FileGrouping[]).forEach((key) =>
      sortItems.push({ id: `group:${key}`, label: groupNames[key], checked: groupBy === key, keepOpen: true, onSelect: () => onGroupChange(key) }),
    );
  }

  const kindItems: MenuEntry[] = (Object.entries(kindCounts ?? {}) as [FileKind, number][]).map(([kind, count]) => ({
    id: kind,
    label: kindLabel(kind),
    icon: <FileGlyph kind={kind} size={16} />,
    description: String(count),
    checked: kinds.includes(kind),
    keepOpen: true,
    onSelect: () => onKindsChange?.(kinds.includes(kind) ? kinds.filter((other) => other !== kind) : [...kinds, kind]),
  }));
  if (kinds.length > 0) kindItems.push({ type: "separator" }, { id: "all", label: "全部类型", icon: <Icon name="close" />, onSelect: () => onKindsChange?.([]) });

  return (
    <div role="toolbar" aria-label="查看方式" className={cx("du-files-root du-files-tools", props.className)}>
      {props.leading}
      {onQueryChange && (
        <SearchField size="sm" label={props.searchPlaceholder ?? "在这里找"} value={props.query ?? ""} onChange={onQueryChange} loading={props.searching} ref={props.searchRef}
          end={props.query && props.found !== undefined ? <span role="status">{props.found} 项</span> : undefined} />
      )}
      <span className="du-files-tools-space" />
      {onKindsChange && kindItems.length > 0 && (
        <MenuButton label="只看哪些类型" align="end" entries={kindItems} icon="filter" variant={kinds.length > 0 ? "soft" : "ghost"} tone={kinds.length > 0 ? "accent" : undefined} hint="只看哪些类型">
          {kinds.length === 0 ? "类型" : kinds.length === 1 && kinds[0] ? kindLabel(kinds[0]) : `${kinds.length} 种类型`}
        </MenuButton>
      )}
      {sortItems.length > 0 && (
        <MenuButton label="排序和分组" align="end" entries={sortItems} icon="sort" variant="ghost" hint="排序和分组">
          {sort ? sortNames[sort.key] : groupNames[groupBy]}
        </MenuButton>
      )}
      {onSizeChange && layout === "grid" && (
        <label className="du-files-tools-size">
          <span className="du-foundation-hidden">缩略图大小</span>
          <Icon name="grid" size="xs" />
          <RangeInput
            min={0}
            max={2}
            step={1}
            value={["sm", "md", "lg"].indexOf(size)}
            aria-valuetext={{ sm: "小", md: "中", lg: "大" }[size]}
            onChange={(next) => onSizeChange((["sm", "md", "lg"] as const)[next] ?? "md")}
          />
        </label>
      )}
      {onLayoutChange && (
        <Segments size="sm"
          label="布局"
          iconOnly
          value={layout}
          onChange={onLayoutChange}
          options={[
            { value: "grid", label: "缩略图", icon: "grid" },
            { value: "list", label: "清单", icon: "list" },
            { value: "details", label: "明细", icon: "table" },
          ]}
        />
      )}
      {props.trailing}
    </div>
  );
}

export interface SelectionBarProps {
  /** 选中的项目。空的时候整条不画。 */
  entries: readonly FileEntry[];
  /** 一共有几项，用于“全选”。 */
  total?: number;
  actions: readonly MenuAction[];
  onAction: (action: string, entries: readonly FileEntry[]) => void;
  onSelectAll?: () => void;
  onClear: () => void;
  className?: string;
}

/* 汉字约 13 像素一个，其他约 7.5。只用来估计放得下几个。 */
const span = (text: string) => [...text].reduce((sum, letter) => sum + ((letter.codePointAt(0) ?? 0) > 0x2e7f ? 13 : 7.5), 46);

/** 选了东西之后出现的一条。放不下的操作收进“更多”。 */
export function SelectionBar(props: SelectionBarProps) {
  return props.entries.length === 0 ? null : <Picked {...props} />;
}

function Picked({ entries, total, actions, onAction, onSelectAll, onClear, className }: SelectionBarProps) {
  const row = useRef<HTMLDivElement>(null);
  const width = useWidth(row);

  const all = actions.reduce((sum, action) => sum + span(action.label), 0);
  let room = all <= width ? width : width - 40;
  const shown: MenuAction[] = [];
  const rest: MenuAction[] = [];
  for (const action of actions) {
    room -= span(action.label);
    if (rest.length === 0 && room >= 0 && !action.entries) shown.push(action);
    else rest.push(action);
  }

  return (
    <div role="group" aria-label="对选中的项目" className={cx("du-files-root du-files-picked", className)}>
      <IconButton icon="close" label="取消选择" size="xs" onClick={onClear} />
      <span className="du-files-picked-text" role="status">
        已选 {describeSelection(entries)}
      </span>
      {onSelectAll && total !== undefined && entries.length < total && (
        <TextButton onClick={onSelectAll}>
          全选 {total} 项
        </TextButton>
      )}
      <div ref={row} className="du-files-picked-actions">
        {shown.map((action) => (
          <Button key={action.id} size="sm" variant="ghost" tone={action.danger ? "danger" : undefined} icon={action.icon || undefined} disabledReason={action.disabledReason} disabled={action.disabled} hint={action.description} onClick={() => {
              action.onSelect?.();
              onAction(action.id, entries);
            }}>
            {action.label}
          </Button>
        ))}
        {rest.length > 0 && <MenuButton size="sm" label="更多操作" align="end" entries={listening(rest, (item) => onAction(item.id, entries))} />}
      </div>
    </div>
  );
}
