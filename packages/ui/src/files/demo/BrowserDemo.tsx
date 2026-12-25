import type { MenuEntryList } from "../../navigation/overlay/Menu.tsx";
import { useMemo, useRef, useState } from "react";
import { IconButton } from "../../foundation/button.tsx";
import {
  describeOperation, FileDetails, FileShell, FileToolbar, FileView, FolderTree, kindLabel, kindOf, matchesQuery, OperationHistory, PathBar, SelectionBar, StorageMeter, UndoNotice, VersionHistory,
} from "../index.ts";
import type { FileColumnId, FileDrag, FileEntry, FileGrouping, FileKind, FileLayout, FileMoveEvent, FileOperation, FileSort, FileTag, FileTileSize, FileViewHandle, FolderNode, OutsideFiles } from "../index.ts";
import { Icon } from "../icons.tsx";
import { root, tagChoices, versions } from "./sample.ts";
import { Segments } from "../../foundation/segments.tsx";
import type { Shelf } from "./store.ts";

type Scene = "normal" | "loading" | "empty" | "failed" | "many";

/* 三千项用来看滚动、框选和筛选跟不跟手。 */
const crowd: readonly FileEntry[] = Array.from({ length: 3000 }, (_, index) => {
  const kinds = ["jpg", "pdf", "xlsx", "docx", "mp3", "ts", "zip"];
  return { id: `crowd-${index}`, name: `归档 ${index + 1}.${kinds[index % kinds.length]}`, size: 2048 + ((index * 7919) % 9_000_000), modifiedAt: Date.now() - index * 5_400_000 };
});

export function BrowserDemo({ shelf }: { shelf: Shelf }) {
  const [here, setHere] = useState("market");
  const [trail, setTrail] = useState<{ list: readonly string[]; at: number }>({ list: ["market"], at: 0 });
  const [scene, setScene] = useState<Scene>("normal");
  const [layout, setLayout] = useState<FileLayout>("grid");
  const [size, setSize] = useState<FileTileSize>("md");
  const [sort, setSort] = useState<FileSort>({ key: "modified", direction: "desc" });
  const [groupBy, setGroupBy] = useState<FileGrouping>("none");
  const [kinds, setKinds] = useState<readonly FileKind[]>([]);
  const [query, setQuery] = useState("");
  const [selected, setSelected] = useState<readonly string[]>(["plan"]);
  const [expanded, setExpanded] = useState<readonly string[]>(["market"]);
  const [creatingIn, setCreatingIn] = useState<string | null | undefined>(undefined);
  const [clipboard, setClipboard] = useState<{ ids: readonly string[]; cut: boolean } | null>(null);
  const [columns, setColumns] = useState<readonly FileColumnId[]>(["name", "modified", "size", "owner", "status"]);
  const [side, setSide] = useState(true);
  const [info, setInfo] = useState(true);
  const [tab, setTab] = useState<"info" | "versions" | "history">("info");
  const [notice, setNotice] = useState<{ id: string; text: string; undo?: FileOperation } | null>(null);
  const [extraTags, setExtraTags] = useState<readonly FileTag[]>([]);
  const view = useRef<FileViewHandle>(null);
  const choices = [...tagChoices, ...extraTags];

  const path = shelf.pathTo(here);
  const inside = useMemo(() => (scene === "many" ? crowd : scene === "empty" || scene === "failed" || scene === "loading" ? [] : shelf.childrenOf(here)), [scene, shelf, here]);
  const listed = useMemo(() => inside.filter((entry) => (kinds.length === 0 || kinds.includes(kindOf(entry))) && matchesQuery(entry, query)), [inside, kinds, query]);
  const counts = useMemo(() => {
    const result: Partial<Record<FileKind, number>> = {};
    for (const entry of inside) result[kindOf(entry)] = (result[kindOf(entry)] ?? 0) + 1;
    return result;
  }, [inside]);
  const chosen = listed.filter((entry) => selected.includes(entry.id));

  const tell = (operation: FileOperation | null) => {
    if (operation) setNotice({ id: operation.id, text: describeOperation(operation), undo: operation });
  };
  const say = (text: string) => setNotice({ id: `say-${Date.now()}`, text });

  const visit = (id: string, record = true) => {
    setHere(id);
    setSelected([]);
    setQuery("");
    setKinds([]);
    if (scene !== "normal") setScene("normal");
    if (record) setTrail((before) => ({ list: [...before.list.slice(0, before.at + 1), id], at: before.at + 1 }));
  };
  const travel = (step: number) => {
    const to = trail.list[trail.at + step];
    if (to === undefined) return;
    setTrail({ ...trail, at: trail.at + step });
    visit(to, false);
  };

  const move = (event: FileMoveEvent) => {
    const target = event.targetId ?? here;
    tell(event.copy ? shelf.copy(event.ids, target) : shelf.move(event.ids, target));
  };
  /* 文件夹不能放进自己的下级。组件只知道自己画出来的那些，完整的关系在应用这里。 */
  const canDrop = (drag: FileDrag, targetId: string | null) => (shelf.pathTo(targetId ?? here).some((segment) => drag.ids.includes(segment.id)) ? "不能放进自己里面" : true);
  const receive = (outside: OutsideFiles, targetId: string | null) => {
    if (outside.files.length > 0) tell(shelf.add(outside.files.map(({ name, size: bytes }) => ({ name, size: bytes })), targetId ?? here));
    else say("示例不往文件夹里取内容");
  };

  const act = (action: string, targets: readonly FileEntry[]) => {
    const ids = targets.map((entry) => entry.id);
    const first = targets[0];
    if (action === "open" && first) open(targets);
    else if (action === "rename" && first) view.current?.rename(first.id);
    else if (action === "copy" || action === "cut") setClipboard({ ids, cut: action === "cut" });
    else if (action === "paste") paste();
    else if (action === "duplicate") tell(shelf.copy(ids, here));
    else if (action === "delete") remove(targets);
    else if (action === "favorite") shelf.patch(ids, (item) => ({ favorite: !item.favorite }));
    else if (action === "details") {
      setInfo(true);
      setTab("info");
    } else if (action === "new") {
      setSide(true);
      setExpanded((before) => (before.includes(here) ? before : [...before, here]));
      setCreatingIn(here === root.id ? null : here);
    } else if (action === "all") view.current?.selectAll();
    else if (action.startsWith("move:")) tell(shelf.move(ids, action.slice(5)));
    else if (action === "download") say(`应用会收到“下载 ${targets.length} 项”`);
  };

  const remove = (targets: readonly FileEntry[]) => tell(shelf.remove(targets.map((entry) => entry.id)));
  const paste = () => {
    if (!clipboard) {
      say("还没有复制或剪切");
      return;
    }
    tell(clipboard.cut ? shelf.move(clipboard.ids, here) : shelf.copy(clipboard.ids, here));
    if (clipboard.cut) setClipboard(null);
  };
  const open = (targets: readonly FileEntry[]) => {
    const [first] = targets;
    if (first && targets.length === 1 && kindOf(first) === "folder") visit(first.id);
    else say(targets.length === 1 ? `应用会打开“${first?.name}”` : `应用会打开 ${targets.length} 项`);
  };

  const menu = (targets: readonly FileEntry[]): MenuEntryList => {
    if (targets.length === 0)
      return [
        { id: "new", label: "新建文件夹", icon: <Icon name="folderPlus" /> },
        { id: "paste", label: "粘贴", shortcut: "mod+V", icon: <Icon name="clipboard" />, disabled: !clipboard },
        { type: "separator" }, { id: "all", label: "全选", shortcut: "mod+A" },
      ];
    const locked = targets.some((entry) => entry.locked);
    const one = targets.length === 1;
    const places = shelf.items.filter((item) => kindOf(item) === "folder" && !item.locked && item.id !== here && !targets.some((entry) => entry.id === item.id)).slice(0, 8);
    return [
      { id: "open", label: "打开", shortcut: "Enter", icon: <Icon name="external" /> },
      ...(one ? [{ id: "favorite", label: targets[0]?.favorite ? "取消收藏" : "收藏", icon: <Icon name="star" /> }] : []),
      { type: "separator" }, { id: "copy", label: "复制", shortcut: "mod+C", icon: <Icon name="copy" /> },
      { id: "cut", label: "剪切", shortcut: "mod+X", icon: <Icon name="cut" />, disabled: locked },
      { id: "duplicate", label: "再做一份", icon: <Icon name="plus" /> },
      { id: "move", label: "移到", icon: <Icon name="move" />, disabled: locked, entries: places.map((place) => ({ id: `move:${place.id}`, label: place.name, icon: <Icon name="folder" /> })) },
      ...(one ? [{ id: "rename", label: "改名", shortcut: "F2", icon: <Icon name="edit" />, disabled: locked }] : []),
      { type: "separator" }, { id: "details", label: "看明细", icon: <Icon name="info" /> },
      { type: "separator" }, { id: "delete", label: "删除", shortcut: "Delete", icon: <Icon name="trash" />, danger: true, disabled: locked },
    ];
  };

  const nodes = useMemo((): readonly FolderNode[] => {
    const grow = (parentId: string | null): FolderNode[] =>
      shelf.items
        .filter((item) => item.parentId === parentId && kindOf(item) === "folder")
        .map((item) => ({ id: item.id, name: item.name, hue: item.hue, locked: item.locked, lockedReason: item.lockedReason, searchText: item.searchText, count: shelf.items.filter((other) => other.parentId === item.id).length, children: grow(item.id) }));
    return [{ id: root.id, name: root.name, icon: <Icon name="home" />, children: grow(null) }];
  }, [shelf.items]);

  const shares = useMemo(() => {
    const sums = new Map<FileKind, number>();
    for (const item of shelf.items) if (item.size) sums.set(kindOf(item), (sums.get(kindOf(item)) ?? 0) + item.size);
    return [...sums].map(([kind, bytes]) => ({ kind, bytes }));
  }, [shelf.items]);

  const single = chosen.length === 1 ? chosen[0] : undefined;
  return (
    <>
      <div className="du-files-demo-bar">
        <Segments size="sm"
          label="看哪种情形"
          value={scene}
          onChange={setScene}
          options={[
            { value: "normal", label: "平常" },
            { value: "loading", label: "正在取" },
            { value: "empty", label: "空文件夹" },
            { value: "failed", label: "没取到" },
            { value: "many", label: "三千项" },
          ]}
        />
        <span>拖到文件夹、目录树或路径上移动，按住 Ctrl 是复制。右键有菜单，F2 改名，空白处能框选。</span>
      </div>
      <div className="du-files-demo-window">
        <FileShell
          sidebarOpen={side}
          inspectorOpen={info}
          onDismissSides={() => {
            setSide(false);
            setInfo(false);
          }}
          sidebar={
            <div className="du-files-demo-side">
              <FolderTree
                label="我的文件夹"
                nodes={nodes}
                selectedId={here}
                onSelect={(node) => visit(node.id)}
                expandedIds={["root", ...expanded]}
                onExpandedChange={(ids) => setExpanded(ids.filter((id) => id !== "root"))}
                onMove={move}
                canDrop={canDrop}
                onReceive={receive}
                onRename={(node, name) => node.id !== root.id && tell(shelf.rename(node.id, name))}
                creatingIn={creatingIn === null ? root.id : creatingIn}
                onCreate={(parentId, name) => {
                  shelf.create(parentId, name);
                  setCreatingIn(undefined);
                }}
                onCreateCancel={() => setCreatingIn(undefined)}
                menu={(node) => [
                  { id: "new", label: "在里面新建", icon: <Icon name="folderPlus" />, disabled: node.locked },
                  { id: "rename", label: "改名", description: "F2", icon: <Icon name="edit" />, disabled: node.locked || node.id === root.id },
                ]}
                onAction={(action, node) => {
                  if (action !== "new") return;
                  setExpanded((before) => (before.includes(node.id) ? before : [...before, node.id]));
                  setCreatingIn(node.id === root.id ? null : node.id);
                }}
              />
              <div className="du-files-demo-meter">
                <StorageMeter shares={shares} capacity={560 * 1024 * 1024} warnAt={0.9} selectedKind={kinds.length === 1 ? kinds[0] : null} onSelectKind={(kind) => setKinds(kind ? [kind] : [])} />
              </div>
            </div>
          }
          header={
            <>
              <div className="du-files-demo-line">
                <IconButton icon="panelLeft" label={side ? "收起目录" : "展开目录"} pressed={side} onClick={() => setSide(!side)} />
                <PathBar
                  path={path}
                  onNavigate={visit}
                  onBack={() => travel(-1)}
                  onForward={() => travel(1)}
                  onUp={() => visit(path.at(-2)?.id ?? root.id)}
                  canBack={trail.at > 0}
                  canForward={trail.at < trail.list.length - 1}
                  canUp={path.length > 1}
                  onMove={move}
                  canDrop={canDrop}
                  onHoverOpen={visit}
                  loading={scene === "loading"}
                  onSubmitPath={async (text) => {
                    await new Promise((done) => setTimeout(done, 350));
                    const found = shelf.items.find((item) => kindOf(item) === "folder" && shelf.pathTo(item.id).map((segment) => segment.name).join(" / ") === text);
                    if (text === root.name) visit(root.id);
                    else if (found) visit(found.id);
                    else return `没有找到“${text}”，看看是不是少写了一级`;
                  }}
                  suggest={(text) => shelf.items.filter((item) => kindOf(item) === "folder").map((item) => ({ path: shelf.pathTo(item.id).map((segment) => segment.name).join(" / "), hint: `${shelf.childrenOf(item.id).length} 项` })).filter((one) => one.path.includes(text.split("/").at(-1)?.trim() ?? ""))}
                  onCopyPath={async (text) => {
                    try {
                      await navigator.clipboard.writeText(text);
                      return true;
                    } catch {
                      return false;
                    }
                  }}
                />
                <IconButton icon="panelRight" label={info ? "收起明细" : "展开明细"} pressed={info} onClick={() => setInfo(!info)} />
              </div>
              {chosen.length > 1 ? (
                <SelectionBar
                  entries={chosen}
                  total={listed.length}
                  onSelectAll={() => view.current?.selectAll()}
                  onClear={() => setSelected([])}
                  onAction={act}
                  actions={[
                    { id: "download", label: "下载", icon: <Icon name="download" /> },
                    { id: "copy", label: "复制", icon: <Icon name="copy" /> },
                    { id: "cut", label: "剪切", icon: <Icon name="cut" />, disabled: chosen.some((entry) => entry.locked) },
                    { id: "favorite", label: "收藏", icon: <Icon name="star" /> },
                    { id: "delete", label: "删除", icon: <Icon name="trash" />, danger: true, disabled: chosen.some((entry) => entry.locked) },
                  ]}
                />
              ) : (
                <FileToolbar
                  layout={layout}
                  onLayoutChange={setLayout}
                  size={size}
                  onSizeChange={setSize}
                  sort={sort}
                  onSortChange={setSort}
                  sortChoices={["name", "modified", "size", "kind", "owner"]}
                  groupBy={groupBy}
                  onGroupChange={setGroupBy}
                  kinds={kinds}
                  kindCounts={counts}
                  onKindsChange={setKinds}
                  query={query}
                  onQueryChange={setQuery}
                  found={listed.length}
                  searchPlaceholder={`在“${path.at(-1)?.name}”里找`}
                />
              )}
            </>
          }
          inspector={
            <>
              <div className="du-files-demo-tabs">
                <Segments size="sm"
                  label="右侧看什么"
                  value={tab}
                  onChange={setTab}
                  options={[
                    { value: "info", label: "明细" },
                    { value: "versions", label: "版本" },
                    { value: "history", label: "历史", count: shelf.operations.length || undefined },
                  ]}
                />
              </div>
              {tab === "info" ? (
                <FileDetails
                  entries={chosen}
                  location={path.map((segment) => segment.name).join(" / ")}
                  taken={inside.filter((entry) => entry.id !== single?.id).map((entry) => entry.name)}
                  onRename={(entry, name) => tell(shelf.rename(entry.id, name))}
                  onFavorite={(entry, favorite) => shelf.patch([entry.id], () => ({ favorite }))}
                  onOpen={(entry) => open([entry])}
                  onCopy={(text) => void navigator.clipboard?.writeText(text).catch(() => say("没有复制成"))}
                  tagChoices={choices}
                  onCreateTag={(label) => {
                    const made: FileTag = { id: `tag-${label}`, label, hue: 8 };
                    setExtraTags((before) => [...before, made]);
                    return made;
                  }}
                  onTagsChange={(entries, { added, removed }) =>
                    tell(
                      shelf.tag(
                        entries.map((entry) => entry.id),
                        (item) => ({ tags: [...(item.tags ?? []).filter((one) => ![...added, ...removed].some((other) => other.id === one.id)), ...added] }),
                      ),
                    )
                  }
                  onNoteChange={(entry, note) => shelf.patch([entry.id], () => ({ note }))}
                />
              ) : tab === "versions" ? (
                <VersionHistory versions={single?.id === "plan" ? versions : []} onOpen={(version) => say(`应用会打开 ${version.name ?? "这一版"}`)} onRestore={() => say("应用会收到“恢复”")} />
              ) : (
                <OperationHistory
                  operations={shelf.operations}
                  onUndo={(operation) => shelf.turn([operation.id], "before")}
                  onRedo={(operation) => shelf.turn([operation.id], "after")}
                  onRewind={(_, steps) => shelf.turn(steps.map((step) => step.id), "before")}
                  onReveal={(target) => {
                    const parentId = shelf.byId.get(target.id)?.parentId;
                    if (parentId === undefined) {
                      say("它现在不在了，先撤销删除");
                      return;
                    }
                    visit(parentId ?? root.id);
                    requestAnimationFrame(() => view.current?.reveal(target.id));
                  }}
                />
              )}
            </>
          }
          footer={
            <p className="du-files-demo-status">
              {listed.length} 项{kinds.length > 0 && `，只看${kinds.map(kindLabel).join("、")}`}
              {clipboard && ` · ${clipboard.cut ? "剪切" : "复制"}了 ${clipboard.ids.length} 项，按 Ctrl V 放下`}
            </p>
          }
        >
          <FileView
            ref={view}
            entries={listed}
            label={path.at(-1)?.name ?? root.name}
            layout={layout}
            size={size}
            sort={sort}
            onSortChange={setSort}
            groupBy={groupBy}
            columns={columns}
            columnChoices={["name", "modified", "created", "size", "kind", "owner", "tags", "status"]}
            onColumnsChange={(ids) => setColumns(ids as readonly FileColumnId[])}
            selectedIds={selected}
            onSelectionChange={setSelected}
            onOpen={open}
            onFavorite={(entry, favorite) => shelf.patch([entry.id], () => ({ favorite }))}
            onRename={(entry, name) => tell(shelf.rename(entry.id, name))}
            onDelete={remove}
            onClipboard={({ action, ids }) => (action === "paste" ? paste() : setClipboard({ ids, cut: action === "cut" }))}
            cutIds={clipboard?.cut ? clipboard.ids : []}
            menu={menu}
            onAction={act}
            onMove={move}
            canDrop={canDrop}
            onReceive={receive}
            onHoverOpen={(folder) => visit(folder.id)}
            query={query}
            onClearQuery={() => setQuery("")}
            loading={scene === "loading"}
            error={scene === "failed" ? "这个文件夹在另一台电脑上，它现在没有开机。" : null}
            onRetry={() => setScene("normal")}
          />
          <div className="du-files-demo-notice">
            <UndoNotice
              id={notice?.id ?? null}
              onClose={() => setNotice(null)}
              onUndo={
                notice?.undo &&
                (() => {
                  if (notice.undo) shelf.turn([notice.undo.id], "before");
                  setNotice(null);
                })
              }
            >
              {notice?.text}
            </UndoNotice>
          </div>
        </FileShell>
      </div>
    </>
  );
}
