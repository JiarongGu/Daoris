import { useState, useSyncExternalStore } from "react";
import type { ReactNode } from "react";
import { Spinner } from "../../foundation/spinner.tsx";
import { Icon, type IconSource } from "../../foundation/icon.tsx";
import { Button, IconButton, TextButton, CopyButton, type ButtonLook } from "../../foundation/button.tsx";
import { isOutsideDrag } from "../../files/drag.ts";
import { useFileDrop } from "../../files/drop.ts";
import { splitName } from "../../files/format.ts";
import { FileGlyph } from "../../files/glyph.tsx";
import { useFilePick } from "../../files/pick.tsx";
import { ProgressBar } from "../../foundation/loading.tsx";
import { AudioPlayer } from "../../media/AudioPlayer.tsx";
import { useObjectUrl } from "../../media/core/source.ts";
import { VideoPlayer } from "../../media/VideoPlayer.tsx";
import { ZoomPane } from "../../media/ZoomPane.tsx";
import { cx, formatBytes } from "../core/base.ts";
import { Dialog } from "../core/dialog.tsx";
import { useReorder } from "../core/reorder.ts";
import { useWords } from "../core/words.tsx";
import type { Words } from "../core/words.tsx";
import { useControl } from "../field/Field.tsx";
import type { ControlProps } from "../field/Field.tsx";
import { InlineEdit, TextArea } from "../inputs/Text.tsx";
import { ImageEditor } from "./ImageEditor.tsx";
import { linesOf } from "./store.ts";
import type { Attachment, AttachmentStore } from "./store.ts";
import "../styles/base.css";
import "../styles/select.css";
import "../styles/attach.css";

/** 状态一句话：不只靠颜色和图标 */
function stateText(item: Attachment, words: Words): string {
  switch (item.state) {
    case "waiting": return words.waiting;
    case "uploading": return item.progress === null ? words.uploadingUnknown : words.uploading(Math.round(item.progress * 100));
    case "paused": return words.paused;
    case "failed": return item.problem || words.uploadFailed;
    default: return [splitName(item.name).extension.slice(1).toUpperCase(), item.text !== undefined && item.kind !== "code" ? words.lines(linesOf(item.text)) : "", formatBytes(item.size)].filter(Boolean).join(" · ");
  }
}

function Thumb({ item }: { item: Attachment }) {
  const [broken, setBroken] = useState(false);
  return (
    <span className="du-forms-thumb-box" data-kind={item.kind}>
      {item.url && item.kind === "image" && !broken
        ? <img src={item.url} alt="" draggable={false} onError={() => setBroken(true)} />
        : <FileGlyph kind={item.kind} size={20} />}
    </span>
  );
}
function useStore(store: AttachmentStore) {
  return useSyncExternalStore(store.subscribe, store.snapshot, store.snapshot);
}

/** 打开着的是哪一个、在看还是在改 */
type Shown = { id: string; mode: "view" | "edit" } | null;

function Details({ store, shown, setShown, editable }: { store: AttachmentStore; shown: Shown; setShown: (next: Shown) => void; editable: boolean }) {
  const { items } = useStore(store);
  const item = items.find((one) => one.id === shown?.id);
  if (!shown || !item) return null;
  const close = () => setShown(null);
  if (shown.mode === "edit" && item.kind === "image") {
    return (
      <ImageEditor
        open
        source={item.file ?? item.url ?? ""}
        name={item.name}
        onClose={close}
        onApply={(file) => {
          store.replace(item.id, file);
          close();
        }}
      />
    );
  }
  if (shown.mode === "edit") return <TextEditor item={item} onClose={close} onSave={(text) => store.setText(item.id, text)} />;
  return <AttachmentPreview items={items} current={item.id} onCurrent={(id) => setShown({ id, mode: "view" })} onClose={close} onEdit={editable ? (id) => setShown({ id, mode: "edit" }) : undefined} />;
}

/** ".pdf,image/*" 写成人看的 */
function acceptNames(accept: string, words: Words): string {
  return accept.split(",").map((one) => one.trim()).filter(Boolean).map((one) => {
    const [family, form] = one.toLowerCase().split("/");
    if (form === undefined) return one.replace(/^\./, "").toUpperCase();
    return form === "*" ? words.fileFamilies[family!] ?? family! : form.toUpperCase();
  }).join(words.listComma);
}

const canEdit = (item: Attachment) => (item.kind === "image" && item.type !== "image/svg+xml" && item.type !== "image/gif" && Boolean(item.file)) || item.text !== undefined;
const canView = (item: Attachment) => Boolean(item.url) || item.text !== undefined || ((item.kind === "audio" || item.kind === "video") && Boolean(item.file));

function TextEditor({ item, onClose, onSave }: { item: Attachment; onClose: () => void; onSave: (text: string) => void }) {
  const words = useWords();
  const [text, setText] = useState(item.text ?? "");
  return (
    <Dialog
      open
      wide
      title={`${words.editText} · ${item.name}`}
      onClose={onClose}
      footer={(
        <>
          <span className="du-forms-about">{words.lines(linesOf(text))} · {formatBytes(new Blob([text]).size)}</span>
          <span className="du-forms-grow" />
          <Button onClick={onClose}>{words.cancel}</Button>
          <Button variant="solid" disabled={text === item.text} onClick={() => {
              onSave(text);
              onClose();
            }}>
            {words.save}
          </Button>
        </>
      )}
    >
      <TextArea aria-label={item.name} code minRows={14} maxRows={24} value={text} onValueChange={setText} />
    </Dialog>
  );
}

export interface AttachmentPreviewProps {
  items: readonly Attachment[];
  current: string;
  onCurrent: (id: string) => void;
  onClose: () => void;
  onEdit?: (id: string) => void;
}

/** 看大图、读文本、听录音。左右键在几个之间走。 */
export function AttachmentPreview({ items, current, onCurrent, onClose, onEdit }: AttachmentPreviewProps) {
  const words = useWords();
  const at = items.findIndex((item) => item.id === current);
  const item = items[at];
  const media = useObjectUrl(item?.kind === "audio" || item?.kind === "video" ? item.file : undefined);
  if (!item) return null;
  const go = (by: number) => {
    const next = items[at + by];
    if (next) onCurrent(next.id);
  };
  return (
    <Dialog
      open
      wide
      title={item.name}
      onClose={onClose}
      className="is-preview"
      actions={(
        <>
          {item.text !== undefined ? <CopyButton size="xs" value={item.text} /> : null}
          {onEdit && canEdit(item) ? (
            <Button size="sm" icon="edit" onClick={() => onEdit(item.id)}>{item.kind === "image" ? words.editPicture : words.editText}</Button>
          ) : null}
        </>
      )}
      footer={(
        <>
          <span className="du-forms-about">{[item.caption, stateText({ ...item, state: "ready" }, words)].filter(Boolean).join(" · ")}</span>
          <span className="du-forms-grow" />
          {items.length > 1 ? (
            <>
              <IconButton size="sm" icon="chevronLeft" label={words.previous} disabled={at === 0} onClick={() => go(-1)} />
              <span className="du-forms-about" aria-live="polite">{at + 1} / {items.length}</span>
              <IconButton size="sm" icon="chevronRight" label={words.next} disabled={at === items.length - 1} onClick={() => go(1)} />
            </>
          ) : null}
        </>
      )}
    >
      <div
        className="du-forms-preview du-forms-scroll"
        tabIndex={0}
        data-autofocus
        aria-label={item.name}
        role="group"
        onKeyDown={(event) => {
          // 放大的图和正在放的声音自己也用左右键
          if (event.defaultPrevented || (event.key !== "ArrowLeft" && event.key !== "ArrowRight")) return;
          event.preventDefault();
          go(event.key === "ArrowLeft" ? -1 : 1);
        }}
      >
        {item.kind === "image" && item.url ? <ZoomPane key={item.id} src={item.url} alt={item.caption || item.name} />
          : item.text !== undefined ? <pre>{item.text}</pre>
            : media && item.kind === "audio" ? <AudioPlayer key={item.id} src={media} title={item.name} peaks="auto" />
              : media && item.kind === "video" ? <VideoPlayer key={item.id} src={media} title={item.name} />
                : <div className="du-forms-list-state"><Thumb item={item} />{words.noPreview}</div>}
      </div>
    </Dialog>
  );
}

function Refused({ store }: { store: AttachmentStore }) {
  const words = useWords();
  const { refused, removed } = useStore(store);
  return (
    <div aria-live="polite" className="du-forms-attach-notes">
      {refused.length ? (
        <div className="du-forms-attach-note is-wrong">
          <Icon name="alert" size="sm" />
          <ul>{refused.slice(0, 4).map((line) => <li key={line}>{line}</li>)}{refused.length > 4 ? <li>{words.andMore(refused.length - 4)}</li> : null}</ul>
          <IconButton size="xs" icon="close" label={words.close} onClick={() => store.dismiss()} />
        </div>
      ) : null}
      {removed ? (
        <div className="du-forms-attach-note">
          <span>{words.removed(removed.item.name)}</span>
          <TextButton onClick={() => store.restore()}>{words.undo}</TextButton>
        </div>
      ) : null}
    </div>
  );
}

export interface FilePickerProps extends ButtonLook {
  onFiles: (files: File[]) => void;
  accept?: string;
  multiple?: boolean;
  disabled?: boolean;
  className?: string;
  /** 只有图标时必填：读屏的名字，也是悬停提示。 */
  label?: string;
  icon?: IconSource;
  /** 夹在一句话里时用文字按钮。 */
  inline?: boolean;
  children?: ReactNode;
}

/** 打开系统的选择文件。选同一个文件两次也会触发。 */
export function FilePicker({ onFiles, accept, multiple = true, disabled, className, label, icon, inline, children, ...look }: FilePickerProps) {
  const pick = useFilePick(onFiles);
  const press = { disabled, className, onClick: () => pick.open({ accept, multiple }) };
  return (
    <>
      {!children ? <IconButton {...look} {...press} icon={icon ?? "attach"} label={label ?? ""} />
        : inline ? <TextButton {...press} icon={icon} aria-label={label}>{children}</TextButton>
        : <Button {...look} {...press} icon={icon} aria-label={label}>{children}</Button>}
      {pick.input}
    </>
  );
}

export interface AttachmentEditorProps extends ControlProps {
  attachments: AttachmentStore;
  /** list 一行一个，信息全；grid 缩略图为主 */
  layout?: "list" | "grid";
  /** 每个附件可以写一句说明 */
  captions?: boolean;
  /** 拖动调整先后 */
  sortable?: boolean;
  className?: string;
}

/** 附件编辑：添加、改名、说明、排序、替换、裁图、改文本、重试与撤销移除。 */
export function AttachmentEditor({ attachments: store, layout = "list", captions, sortable = true, className, ...rest }: AttachmentEditorProps) {
  const words = useWords();
  const control = useControl(rest);
  const { items } = useStore(store);
  const [shown, setShown] = useState<Shown>(null);
  const still = control.disabled || control.readOnly;
  const { accept, maxSize, maxCount } = store.options;
  const drop = useFileDrop({ onDrop: (data) => void store.receive(data, "drop"), disabled: still });
  const order = useReorder({ count: items.length, grid: layout === "grid", disabled: still, name: (at) => items[at]?.name ?? "", onMove: (from, to) => store.move(from, to) });
  const hints = [
    accept ? words.acceptHint(acceptNames(accept, words)) : "",
    maxSize ? words.sizeHint(formatBytes(maxSize)) : "",
    maxCount ? words.countHint(maxCount) : "",
  ].filter(Boolean).join("，");

  return (
    <div
      {...control.region}
      {...drop.props}
      role="group"
      className={cx("du-forms-attach", drop.over && "is-over", className)}
      data-size={control.size}
      data-tone={control.tone}
      onPaste={(event) => {
        if (still || !isOutsideDrag(event.clipboardData) || (event.target as HTMLElement).closest("input,textarea")) return;
        event.preventDefault();
        void store.receive(event.clipboardData, "paste");
      }}
    >
      {still ? null : (
        <div className={cx("du-forms-drop", items.length > 0 && "is-slim", store.full && "is-full")} tabIndex={-1}>
          <span className="du-forms-drop-icon"><Icon name="upload" size={items.length ? "md" : "lg"} /></span>
          <div>
            {drop.over ? <strong>{words.dropHere}</strong> : (
              <span>
                {words.dropOr}
                {/\w$/.test(words.dropOr) ? " " : null}
                <FilePicker inline accept={accept} multiple={maxCount !== 1} disabled={store.full} onFiles={(files) => store.add(files)}>{words.browse}</FilePicker>
              </span>
            )}
            <small>{store.full ? words.tooMany(maxCount!) : hints || words.pasteToo}</small>
          </div>
        </div>
      )}
      {items.length ? (
        <ul {...order.box} ref={order.box.ref as never} className={layout === "grid" ? "du-forms-attach-grid" : "du-forms-attach-list"}>
          {items.map((item, at) => (
            <li key={item.id} {...order.item(at)} className="du-forms-attach-item" data-state={item.state}>
              {sortable && !still && items.length > 1 ? <button {...order.handle(at)} className="du-forms-grip"><Icon name="drag" size="sm" /></button> : null}
              <button
                type="button"
                className="du-forms-attach-open"
                aria-label={`${words.preview} ${item.name}`}
                disabled={!canView(item)}
                onClick={() => setShown({ id: item.id, mode: "view" })}
              >
                <Thumb item={item} />
              </button>
              <div className="du-forms-attach-words">
                <InlineEdit
                  name={words.fileName}
                  value={item.name}
                  disabled={still}
                  selection={(name) => [0, splitName(name).stem.length]}
                  check={(name) => (/[\\/:*?"<>|]/.test(name) ? '\\ / : * ? " < > |' : null)}
                  onCommit={(name) => store.rename(item.id, name)}
                />
                <span className="du-forms-attach-state">
                  {item.state === "uploading" ? <Spinner size="xs" /> : item.state === "failed" ? <Icon name="alert" size="xs" /> : null}
                  {stateText(item, words)}
                </span>
                {captions ? (
                  <InlineEdit name={words.caption} value={item.caption ?? ""} placeholder={words.captionHint} disabled={still} className="is-caption" onCommit={(text) => store.caption(item.id, text)} />
                ) : null}
              </div>
              {still ? null : (
                <div className="du-forms-attach-acts">
                  {item.state === "failed" || item.state === "paused" ? (
                    <IconButton size="xs" icon={item.state === "paused" ? "play" : "refresh"} label={`${words.retry} ${item.name}`} hint={words.retry} onClick={() => store.retry(item.id)} />
                  ) : item.state === "uploading" ? (
                    <IconButton size="xs" icon="pause" label={`${words.stop} ${item.name}`} hint={words.stop} onClick={() => store.pause(item.id)} />
                  ) : canEdit(item) ? (
                    <IconButton size="xs" icon="edit" label={item.kind === "image" ? words.editPicture : words.editText} onClick={() => setShown({ id: item.id, mode: "edit" })} />
                  ) : null}
                  <FilePicker size="xs" icon="upload" label={words.replace} accept={accept} multiple={false} onFiles={([file]) => file && store.replace(item.id, file, file.name)} />
                  <IconButton size="xs" icon="close" label={words.removeItem(item.name)} hint={words.remove} onClick={() => store.remove(item.id)} />
                </div>
              )}
              {item.state === "uploading" ? <ProgressBar size="sm" className="du-forms-progress" label={item.name} value={item.progress === null ? undefined : Math.round(item.progress * 100)} /> : null}
            </li>
          ))}
        </ul>
      ) : null}
      {still && !items.length ? <p className="du-forms-attach-none">{words.noAttachments}</p> : null}
      <Refused store={store} />
      <span role="status" className="du-foundation-hidden">{order.said}</span>
      <Details store={store} shown={shown} setShown={setShown} editable={!still} />
    </div>
  );
}

export interface AttachmentTrayProps {
  attachments: AttachmentStore;
  disabled?: boolean;
  className?: string;
}

/** 撰写框里的一排附件：占地小，点开看，移到上面才出现移除。 */
export function AttachmentTray({ attachments: store, disabled, className }: AttachmentTrayProps) {
  const words = useWords();
  const { items, refused, removed } = useStore(store);
  const [shown, setShown] = useState<Shown>(null);
  if (!items.length && !refused.length && !removed) return null;
  return (
    <div className={cx("du-forms-tray", className)}>
      {items.length ? (
        <ul aria-label={words.attachments}>
          {items.map((item) => (
            <li key={item.id} className="du-forms-tile" data-kind={item.kind} data-state={item.state}>
              <button
                type="button"
                className="du-forms-tile-open"
                title={item.name}
                aria-label={`${item.name}，${stateText(item, words)}`}
                onClick={() => {
                  if (item.state === "failed" && !disabled) store.retry(item.id);
                  else if (canView(item)) setShown({ id: item.id, mode: "view" });
                }}
              >
                <Thumb item={item} />
                {item.kind === "image" && item.url ? null : (
                  <span className="du-forms-tile-words">
                    <b>{item.name}</b>
                    <small>{stateText(item, words)}</small>
                  </span>
                )}
                {item.state === "failed" ? <span className="du-forms-tile-cover"><Icon name="refresh" size="md" /></span> : null}
              </button>
              {disabled ? null : (
                <button type="button" className="du-forms-tile-drop" aria-label={words.removeItem(item.name)} onClick={() => store.remove(item.id)}><Icon name="close" size="xs" /></button>
              )}
              {item.state === "uploading" ? <ProgressBar size="sm" className="du-forms-progress" label={item.name} value={item.progress === null ? undefined : Math.round(item.progress * 100)} /> : null}
            </li>
          ))}
        </ul>
      ) : null}
      <Refused store={store} />
      <Details store={store} shown={shown} setShown={setShown} editable={!disabled} />
    </div>
  );
}
