import type { RootProps } from "../foundation/utils.ts";
import { useFileWords, type FileWords } from "./words.ts";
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

const sortNames = (w: FileWords): Record<FileSortKey, string> => ({
  manual: w.byHand,
  name: w.name,
  modified: w.modifiedAt,
  created: w.createdAt,
  size: w.size,
  kind: w.kind,
  owner: w.addedBy,
});

const groupNames = (w: FileWords): Record<FileGrouping, string> => ({ none: w.noGroups, kind: w.groupKind, modified: w.groupModified, owner: w.groupOwner });

/** 正反两个方向各叫什么，说人话，不说“升序”。 */
function directions(w: FileWords, key: FileSortKey): [string, string] {
  if (key === "modified" || key === "created") return [w.oldFirst, w.newFirst];
  if (key === "size") return [w.smallFirst, w.bigFirst];
  return [w.aToZ, w.zToA];
}

export interface FileToolbarProps extends RootProps {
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

  start?: ReactNode;
  end?: ReactNode;
}

/** 文件格上方的一条：筛选、排序、分组、换样子。每一块只在给了对应事件时出现。 */
export function FileToolbar(props: FileToolbarProps) {
  const w = useFileWords();
  const { layout = "grid", size = "md", sort, groupBy = "none", kinds = [], kindCounts, sortChoices = ["name", "modified", "size", "kind"] } = props;
  const { onLayoutChange, onSizeChange, onSortChange, onGroupChange, onKindsChange, onQueryChange } = props;

  const sortItems: MenuEntry[] = [];
  if (sort && onSortChange) {
    for (const key of sortChoices) sortItems.push({ id: `sort:${key}`, label: sortNames(w)[key], checked: sort.key === key, keepOpen: true, onSelect: () => onSortChange({ key, direction: key === "modified" || key === "created" || key === "size" ? "desc" : "asc" }) });
    if (sort.key !== "manual") {
      const [up, down] = directions(w, sort.key);
      sortItems.push({ type: "separator" });
      sortItems.push({ id: "asc", label: up, checked: sort.direction === "asc", keepOpen: true, onSelect: () => onSortChange({ ...sort, direction: "asc" }) });
      sortItems.push({ id: "desc", label: down, checked: sort.direction === "desc", keepOpen: true, onSelect: () => onSortChange({ ...sort, direction: "desc" }) });
    }
  }
  if (onGroupChange) {
    sortItems.push({ type: "separator" });
    (Object.keys(groupNames(w)) as FileGrouping[]).forEach((key) =>
      sortItems.push({ id: `group:${key}`, label: groupNames(w)[key], checked: groupBy === key, keepOpen: true, onSelect: () => onGroupChange(key) }),
    );
  }

  const kindItems: MenuEntry[] = (Object.entries(kindCounts ?? {}) as [FileKind, number][]).map(([kind, count]) => ({
    id: kind,
    label: kindLabel(w, kind),
    icon: <FileGlyph kind={kind} size={16} />,
    description: String(count),
    checked: kinds.includes(kind),
    keepOpen: true,
    onSelect: () => onKindsChange?.(kinds.includes(kind) ? kinds.filter((other) => other !== kind) : [...kinds, kind]),
  }));
  if (kinds.length > 0) kindItems.push({ type: "separator" }, { id: "all", label: w.allKinds, icon: <Icon name="close" />, onSelect: () => onKindsChange?.([]) });

  return (
    <div style={props.style} ref={props.ref} role="toolbar" aria-label={w.viewing} className={cx("du-files-root du-files-tools", props.className)}>
      {props.start}
      {onQueryChange && (
        <SearchField size="sm" label={props.searchPlaceholder ?? w.findHere} value={props.query ?? ""} onChange={onQueryChange} loading={props.searching} ref={props.searchRef}
          end={props.query && props.found !== undefined ? <span role="status">{props.found}{" "}{w.items}</span> : undefined} />
      )}
      <span className="du-files-tools-space" />
      {onKindsChange && kindItems.length > 0 && (
        <MenuButton label={w.whichKinds} align="end" entries={kindItems} icon="filter" variant={kinds.length > 0 ? "soft" : "ghost"} tone={kinds.length > 0 ? "accent" : undefined} hint={w.whichKinds}>
          {kinds.length === 0 ? w.kind : kinds.length === 1 && kinds[0] ? kindLabel(w, kinds[0]) : w.kindCount(kinds.length)}
        </MenuButton>
      )}
      {sortItems.length > 0 && (
        <MenuButton label={w.sortAndGroup} align="end" entries={sortItems} icon="sort" variant="ghost" hint={w.sortAndGroup}>
          {sort ? sortNames(w)[sort.key] : groupNames(w)[groupBy]}
        </MenuButton>
      )}
      {onSizeChange && layout === "grid" && (
        <label className="du-files-tools-size">
          <span className="du-foundation-hidden">{w.tileSize}</span>
          <Icon name="grid" size="xs" />
          <RangeInput
            min={0}
            max={2}
            step={1}
            value={["sm", "md", "lg"].indexOf(size)}
            aria-valuetext={{ sm: w.small, md: w.medium, lg: w.large }[size]}
            onChange={(next) => onSizeChange((["sm", "md", "lg"] as const)[next] ?? "md")}
          />
        </label>
      )}
      {onLayoutChange && (
        <Segments size="sm"
          label={w.layout}
          iconOnly
          value={layout}
          onChange={onLayoutChange}
          options={[
            { value: "grid", label: w.tiles, icon: "grid" },
            { value: "list", label: w.list, icon: "list" },
            { value: "details", label: w.facts, icon: "table" },
          ]}
        />
      )}
      {props.end}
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
  const w = useFileWords();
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
    <div role="group" aria-label={w.withSelection} className={cx("du-files-root du-files-picked", className)}>
      <IconButton icon="close" label={w.unselect} size="xs" onClick={onClear} />
      <span className="du-files-picked-text" role="status">
        {w.chosenWhat(describeSelection(w, entries))}
      </span>
      {onSelectAll && total !== undefined && entries.length < total && (
        <TextButton onClick={onSelectAll}>
          {w.selectAllOf(total)}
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
        {rest.length > 0 && <MenuButton size="sm" label={w.moreActions} align="end" entries={listening(rest, (item) => onAction(item.id, entries))} />}
      </div>
    </div>
  );
}
