import type { RootProps } from "../foundation/utils.ts";
import { useFileWords, type FileWords } from "./words.ts";
import { Input } from "../foundation/Input.tsx";
import { useEffect, useId, useMemo, useRef, useState } from "react";
import type { ReactNode } from "react";
import { Icon } from "../foundation/Icon.tsx";
import { Button, IconButton } from "../foundation/Button.tsx";
import "./base.css";
import "./picker.css";
import { useModal } from "../foundation/modal.ts";
import { checkName, describeSelection, kindOf, matchesAccept, matchesQuery, splitName } from "./format.ts";
import { FileGlyph } from "./Glyph.tsx";
import { composing, cx, useControlled } from "./hooks.ts";
import { FileToolbar } from "./FileToolbar.tsx";
import { FileView } from "./FileView.tsx";
import type { FileViewHandle } from "./FileView.tsx";
import { NameField } from "./NameField.tsx";
import { PathBar } from "./PathBar.tsx";
import type { PathBarProps } from "./PathBar.tsx";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import type { FileEntry, FileKind, FileLayout, FileSort, FileTime, PathSegment } from "./types.ts";

export type FilePickerMode = "open" | "open-many" | "folder" | "save";

export interface FilePlace {
  id: string;
  name: string;
  icon?: ReactNode;
  /** 同一组的排在一起，组名画在上面。 */
  group?: string;
}

export interface FileFilter {
  id: string;
  label: string;
  /** 只列这些类型。 */
  kinds?: readonly FileKind[];
  /** 或者按扩展名，写法同 input 的 accept。 */
  accept?: string;
  /** 另存时补上的扩展名，带点。 */
  extension?: string;
}

export interface FilePickerResult {
  entries: readonly FileEntry[];
  folderId: string | null;
  /** 只在另存时有。 */
  name?: string;
  filterId?: string;
  /** 另存时，人已经同意替换同名的。 */
  overwrite: boolean;
}

export interface FilePickerProps extends Pick<PathBarProps, "onSubmitPath" | "suggest" | "onBack" | "onForward" | "onUp" | "canBack" | "canForward" | "canUp" | "separator">, Pick<RootProps, "className" | "style"> {
  mode?: FilePickerMode;
  /** 弹窗是否开着。inline 时不用写。 */
  open?: boolean;
  /** 直接画在页面里，不弹窗。 */
  inline?: boolean;
  title?: string;
  confirmLabel?: string;

  places?: readonly FilePlace[];
  path: readonly PathSegment[];
  onNavigate: (id: string) => void;
  /** 现在这个文件夹里的全部内容。筛选由选择器做。 */
  entries: readonly FileEntry[];
  loading?: boolean;
  error?: string | null;
  onRetry?: () => void;

  filters?: readonly FileFilter[];
  filterId?: string;
  onFilterChange?: (id: string) => void;
  /** 多选时最多几个。 */
  max?: number;
  /** 返回一句原因，表示这个不能选。 */
  refuse?: (entry: FileEntry) => string | null;

  defaultName?: string;
  onCreateFolder?: (name: string) => void;
  onConfirm: (result: FilePickerResult) => void;
  onCancel: () => void;
  /** 应用正在处理确定之后的事。 */
  busy?: boolean;
  /** 应用处理时出的错，写在底部。 */
  confirmError?: string | null;
  defaultLayout?: FileLayout;
  now?: FileTime;
}

const titles = (w: FileWords): Record<FilePickerMode, string> => ({ open: w.chooseAFile, "open-many": w.chooseSomeFiles, folder: w.chooseAFolder, save: w.saveWhere });
const verbs = (w: FileWords): Record<FilePickerMode, string> => ({ open: w.openIt, "open-many": w.add, folder: w.chooseThisFolder, save: w.save });

/** 选择器：打开、多选、选文件夹、另存。内容和跳转都由应用给，确定后只送出结果。 */
export function FilePicker(props: FilePickerProps) {
  const w = useFileWords();
  const { open = true, inline, mode = "open", title = titles(w)[mode], onCancel, busy, className } = props;
  const id = useId();
  const modal = useModal({ open: open && !inline, onLeave: () => { if (!busy) onCancel(); } });

  if (inline) {
    return (
      <section style={props.style} aria-labelledby={id} className={cx("du-files-root du-files-picker", className)}>
        <Body {...props} titleId={id} title={title} />
      </section>
    );
  }
  return (
    <dialog style={props.style}
      {...modal}
      aria-labelledby={id}
      className={cx("du-files-root du-files-picker du-files-picker-modal", className)}
    >
      {open && <Body {...props} titleId={id} title={title} />}
    </dialog>
  );
}

function Body(props: FilePickerProps & { titleId: string; title: string }) {
  const w = useFileWords();
  const { mode = "open", title, titleId, places = [], path, onNavigate, entries, loading, error, onRetry, filters = [], max, refuse, defaultName = "", onCreateFolder, onConfirm, onCancel, busy, confirmError, now } = props;
  const [filterId, setFilterId] = useControlled<string>(props.filterId, filters[0]?.id ?? "", props.onFilterChange);
  const [layout, setLayout] = useState<FileLayout>(props.defaultLayout ?? "details");
  const [sort, setSort] = useState<FileSort>({ key: "name", direction: "asc" });
  const [query, setQuery] = useState("");
  const [picked, setPicked] = useState<readonly string[]>([]);
  const [name, setName] = useState(defaultName);
  const [creating, setCreating] = useState(false);
  /* 问过要不要替换的那个名字。改了名字就要重新问。 */
  const [replacing, setReplacing] = useState<string | null>(null);
  const view = useRef<FileViewHandle>(null);
  const field = useRef<HTMLInputElement>(null);
  const folderId = path.at(-1)?.id ?? null;
  const filter = filters.find((one) => one.id === filterId);
  const many = mode === "open-many";
  const save = mode === "save";

  /* 换了文件夹，之前的选择和筛选就不算了。 */
  const [seen, setSeen] = useState(folderId);
  if (seen !== folderId) {
    setSeen(folderId);
    setPicked([]);
    setQuery("");
    setCreating(false);
    setReplacing(null);
  }

  useEffect(() => {
    if (save) {
      field.current?.focus();
      field.current?.setSelectionRange(0, splitName(defaultName).stem.length);
    } else view.current?.focus();
    /* 只在打开时放一次焦点。 */
  }, []);

  const { listed, hidden } = useMemo(() => {
    const fits = (entry: FileEntry) => {
      const kind = kindOf(entry);
      if (kind === "folder") return true;
      if (mode === "folder") return false;
      if (!filter || (!filter.kinds && !filter.accept)) return true;
      return (filter.kinds?.includes(kind) ?? false) || (filter.accept !== undefined && matchesAccept(entry, filter.accept));
    };
    const kept = entries.filter(fits);
    return { listed: kept.filter((entry) => matchesQuery(entry, query)), hidden: mode === "folder" ? 0 : entries.length - kept.length };
  }, [entries, filter, mode, query]);

  const chosen = listed.filter((entry) => picked.includes(entry.id));
  const files = chosen.filter((entry) => kindOf(entry) !== "folder");
  const folder = chosen.length === 1 && chosen[0] && kindOf(chosen[0]) === "folder" ? chosen[0] : undefined;

  /* 没写扩展名就按选的格式补上。 */
  const trimmed = name.trim();
  const full = save && filter?.extension && trimmed !== "" && !trimmed.toLowerCase().endsWith(filter.extension.toLowerCase()) ? trimmed + filter.extension : trimmed;
  const clash = save ? entries.find((entry) => entry.name.toLocaleLowerCase() === full.toLocaleLowerCase()) : undefined;
  const badName = save ? (clash && kindOf(clash) === "folder" ? w.folderNamed : checkName(w, full)) : null;
  const refusal = save ? null : (files.map((entry) => refuse?.(entry) ?? null).find((reason) => reason !== null) ?? null);
  const tooMany = many && max !== undefined && files.length > max ? w.tooManyChosen(max, files.length) : null;
  const stop = badName ?? refusal ?? tooMany;
  const ready = stop === null && !loading && (save || mode === "folder" ? folderId !== null || folder !== undefined : files.length > 0);

  const confirm = (list: readonly FileEntry[] = files, overwrite = false) => {
    if (busy) return;
    if (mode === "folder") {
      onConfirm({ entries: folder ? [folder] : [], folderId: folder?.id ?? folderId, overwrite: false });
      return;
    }
    if (save) {
      if (badName !== null) return;
      if (clash && !overwrite) {
        setReplacing(full);
        return;
      }
      onConfirm({ entries: [], folderId, name: full, filterId: filter?.id, overwrite });
      return;
    }
    if (list.length === 0 || list.some((entry) => refuse?.(entry)) || (many && max !== undefined && list.length > max)) return;
    onConfirm({ entries: many ? list : list.slice(0, 1), folderId, filterId: filter?.id, overwrite: false });
  };

  const openThese = (targets: readonly FileEntry[]) => {
    const inside = targets.find((entry) => kindOf(entry) === "folder");
    if (inside && targets.length === 1) onNavigate(inside.id);
    else if (save) {
      const file = targets.find((entry) => kindOf(entry) !== "folder");
      if (file) {
        setName(file.name);
        field.current?.focus();
      }
    } else confirm(targets.filter((entry) => kindOf(entry) !== "folder"));
  };

  const groups = [...new Set(places.map((place) => place.group ?? ""))];
  const asking = save && replacing !== null && replacing === full;
  const label = path.at(-1)?.name ?? w.file;

  return (
    <>
      <header className="du-files-picker-head">
        <h2 id={titleId}>{title}</h2>
        <IconButton icon="close" label={w.cancel} onClick={onCancel} disabled={busy} />
      </header>
      <div className="du-files-picker-bars">
        <PathBar path={path} onNavigate={onNavigate} separator={props.separator} onSubmitPath={props.onSubmitPath} suggest={props.suggest} onBack={props.onBack} onForward={props.onForward} onUp={props.onUp} canBack={props.canBack} canForward={props.canForward} canUp={props.canUp} loading={loading && entries.length > 0} />
        <FileToolbar
          layout={layout}
          onLayoutChange={setLayout}
          sort={sort}
          onSortChange={setSort}
          query={query}
          onQueryChange={setQuery}
          found={listed.length}
          end={onCreateFolder && <IconButton icon="folderPlus" label={w.newFolder} onClick={() => setCreating(true)} disabled={creating} />}
        />
      </div>
      <div className="du-files-picker-body">
        {places.length > 0 && (
          <nav aria-label={w.usualPlaces} className="du-files-picker-places">
            {groups.map((group) => (
              <div key={group} role="group" aria-label={group || undefined}>
                {group && <p>{group}</p>}
                {places
                  .filter((place) => (place.group ?? "") === group)
                  .map((place) => (
                    <button key={place.id} type="button" aria-current={place.id === folderId ? "location" : undefined} onClick={() => onNavigate(place.id)}>
                      {place.icon ?? <FileGlyph kind="folder" size={17} />}
                      <span>{place.name}</span>
                    </button>
                  ))}
              </div>
            ))}
          </nav>
        )}
        <div className="du-files-picker-view">
          {creating && onCreateFolder && (
            <div className="du-files-picker-new">
              <FileGlyph kind="folder" size={20} />
              <NameField
                value={w.newFolder}
                fresh
                folder
                label={w.newFolderName}
                taken={entries.map((entry) => entry.name)}
                onCommit={(text) => {
                  setCreating(false);
                  onCreateFolder(text);
                  view.current?.focus();
                }}
                onCancel={() => {
                  setCreating(false);
                  view.current?.focus();
                }}
              />
            </div>
          )}
          <FileView
            ref={view}
            entries={listed}
            label={label}
            layout={layout}
            size="sm"
            sort={sort}
            onSortChange={setSort}
            columns={["name", "modified", "size"]}
            selectionMode={many ? "multiple" : "single"}
            selected={picked}
            onSelectedChange={(ids) => {
              setPicked(ids);
              const only = ids.length === 1 ? entries.find((entry) => entry.id === ids[0]) : undefined;
              if (save && only && kindOf(only) !== "folder") setName(only.name);
            }}
            onOpen={openThese}
            query={query}
            onClearQuery={() => setQuery("")}
            loading={loading}
            error={error}
            onRetry={onRetry}
            now={now}
          />
        </div>
      </div>
      <footer className="du-files-picker-foot">
        {save && (
          <label className="du-files-picker-name">
            <span>{w.fileName}</span>
            <Input
              ref={field}
              value={name}
              spellCheck={false}
              autoComplete="off"
              aria-invalid={badName !== null && trimmed !== ""}
              disabled={busy}
              onChange={(next) => {
                setName(next);
                setReplacing(null);
              }}
              onKeyDown={(event) => {
                if (composing(event) || event.key !== "Enter") return;
                event.preventDefault();
                const inside = entries.find((entry) => kindOf(entry) === "folder" && entry.name === trimmed);
                if (inside) onNavigate(inside.id);
                else confirm();
              }}
            />
          </label>
        )}
        <div className="du-files-picker-line">
          {asking ? (
            <div role="alertdialog" aria-label={w.askReplace} className="du-files-picker-ask">
              <p>
                <Icon name="warning" />
                {w.replaceNamed(full)}
              </p>
              <Button autoFocus onClick={() => {
                  setReplacing(null);
                  field.current?.focus();
                }}>
                {w.otherName}
              </Button>
              <Button tone="danger" busy={busy} onClick={() => confirm(files, true)}>
                {w.replace}
              </Button>
            </div>
          ) : (
            <>
              <p className="du-files-picker-state" data-tone={confirmError || (stop && (trimmed !== "" || !save)) ? "danger" : undefined} role={confirmError ? "alert" : "status"}>
                {confirmError ??
                  (stop && (trimmed !== "" || !save) ? stop : save ? (full !== trimmed ? w.savedAs(full) : w.saveTo(label)) : mode === "folder" ? `“${folder?.name ?? label}”` : chosen.length > 0 ? w.chosenWhat(describeSelection(w, chosen)) : hidden > 0 ? w.hiddenKinds(hidden) : w.itemCount(listed.length))}
              </p>
              {filters.length > 1 && filter && mode !== "folder" && (
                <MenuButton label={save ? w.saveFormat : w.onlyKind} align="end" end="chevronDown" entries={filters.map((one) => ({ id: one.id, label: one.label, checked: one.id === filterId, onSelect: () => setFilterId(one.id) }))}>
                  {filter.label}
                </MenuButton>
              )}
              <Button onClick={onCancel} disabled={busy}>
                {w.cancel}
              </Button>
              {folder && mode !== "folder" ? (
                <Button variant="solid" onClick={() => onNavigate(folder.id)}>
                  {w.enterFolder}
                </Button>
              ) : (
                <Button variant="solid" busy={busy} disabled={!ready} onClick={() => confirm()}>
                  {props.confirmLabel ?? verbs(w)[mode]}
                  {many && files.length > 1 ? w.countOf(files.length) : ""}
                </Button>
              )}
            </>
          )}
        </div>
      </footer>
    </>
  );
}
