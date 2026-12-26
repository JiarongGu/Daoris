import type { RootProps } from "../../foundation/utils.ts";
import { useState, type ReactNode } from "react";
import { DropZone, type FileRules } from "../../files/DropZone.tsx";
import { splitName } from "../../files/format.ts";
import { FileGlyph } from "../../files/Glyph.tsx";
import { useFilePick } from "../../files/pick.tsx";
import type { FileKind } from "../../files/types.ts";
import { Button, CopyButton, IconButton, TextButton, type ButtonLook } from "../../foundation/Button.tsx";
import { Icon, type IconSource } from "../../foundation/Icon.tsx";
import { ProgressBar } from "../../foundation/Loading.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { AudioPlayer } from "../../media/AudioPlayer.tsx";
import { useObjectUrl } from "../../media/core/source.ts";
import { VideoPlayer } from "../../media/VideoPlayer.tsx";
import { ZoomPane } from "../../media/ZoomPane.tsx";
import { Dialog } from "../../navigation/overlay/Dialog.tsx";
import { cx, formatBytes } from "../core/base.ts";
import { Grip } from "../../foundation/Grip.tsx";
import { useReorder } from "../../foundation/reorder.ts";
import { useWords, type Words } from "../core/words.tsx";
import { useControl, type ControlProps } from "../field/Field.tsx";
import { InlineEdit } from "../inputs/Inline.tsx";
import { TextArea } from "../inputs/Text.tsx";
import { ImageEditor } from "./ImageEditor.tsx";
import "../styles/base.css";
import "../styles/select.css";
import "../styles/attach.css";

export interface Attachment {
  id: string;
  name: string;
  size: number;
  type: string;
  kind: FileKind;
  file?: Blob;
  /** 文本类附件的内容，可以就地编辑 */
  text?: string;
  /** 能直接显示的地址：预览图 */
  url?: string;
  caption?: string;
  /** 送过去的进展，不写就是已经可用。 */
  state?: "queued" | "running" | "paused" | "done" | "failed";
  /** 0 到 1；还不知道多少时不写 */
  progress?: number | undefined;
  /** 没成的原因 */
  error?: string | undefined;
}

const linesOf = (text: string): number => (text ? text.split("\n").length : 0);

/** 状态一句话：不只靠颜色和图标 */
function stateText(item: Attachment, words: Words): string {
  switch (item.state) {
    case "queued": return words.waiting;
    case "running": return item.progress === undefined ? words.uploadingUnknown : words.uploading(Math.round(item.progress * 100));
    case "paused": return words.paused;
    case "failed": return item.error || words.uploadFailed;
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
const canEdit = (item: Attachment) => (item.kind === "image" && item.type !== "image/svg+xml" && item.type !== "image/gif" && Boolean(item.file)) || item.text !== undefined;
const canView = (item: Attachment) => Boolean(item.url) || item.text !== undefined || ((item.kind === "audio" || item.kind === "video") && Boolean(item.file));

function TextEditor({ item, onClose, onSave }: { item: Attachment; onClose: () => void; onSave: (text: string) => void }) {
  const words = useWords();
  const [text, setText] = useState(item.text ?? "");
  return (
    <Dialog
      open
      width="lg"
      title={`${words.editText} · ${item.name}`}
      footerStart={<>{words.lines(linesOf(text))} · {formatBytes(new Blob([text]).size)}</>}
      onOpenChange={onClose}
      footer={(
        <>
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
      <TextArea aria-label={item.name} code minRows={14} maxRows={24} value={text} onChange={setText} />
    </Dialog>
  );
}

export interface AttachmentPreviewProps {
  items: readonly Attachment[];
  current: string;
  onCurrentChange: (id: string) => void;
  onClose: () => void;
  onEdit?: (id: string) => void;
}

/** 看大图、读文本、听录音。左右键在几个之间走。 */
export function AttachmentPreview({ items, current, onCurrentChange, onClose, onEdit }: AttachmentPreviewProps) {
  const words = useWords();
  const at = items.findIndex((item) => item.id === current);
  const item = items[at];
  const media = useObjectUrl(item?.kind === "audio" || item?.kind === "video" ? item.file : undefined);
  if (!item) return null;
  const go = (by: number) => {
    const next = items[at + by];
    if (next) onCurrentChange(next.id);
  };
  return (
    <Dialog
      open
      width="lg"
      title={item.name}
      onOpenChange={onClose}
      className="is-preview"
      actions={(
        <>
          {item.text !== undefined ? <CopyButton size="xs" value={item.text} /> : null}
          {onEdit && canEdit(item) ? (
            <Button size="sm" icon="edit" onClick={() => onEdit(item.id)}>{item.kind === "image" ? words.editPicture : words.editText}</Button>
          ) : null}
        </>
      )}
      footerStart={[item.caption, stateText({ ...item, state: undefined }, words)].filter(Boolean).join(" · ")}
      footer={(
        <>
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
            : media && item.kind === "audio" ? <AudioPlayer key={item.id} src={media} title={item.name} />
              : media && item.kind === "video" ? <VideoPlayer key={item.id} src={media} title={item.name} />
                : <div className="du-forms-list-state"><Thumb item={item} />{words.noPreview}</div>}
      </div>
    </Dialog>
  );
}

export interface FileButtonProps extends ButtonLook {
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
export function FileButton({ onFiles, accept, multiple = true, disabled, className, label, icon, inline, children, ...look }: FileButtonProps) {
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

export interface AttachmentEditorProps extends ControlProps, Pick<FileRules, "accept" | "maxSize" | "maxFiles">, RootProps {
  items: readonly Attachment[];
  /** list 一行一个，信息全；grid 缩略图为主 */
  layout?: "list" | "grid";
  /** 加进来的文件，选的、拖的、贴的。不合规矩的已经挡下并说明。不给就不能加。 */
  onAdd?: ((files: File[]) => void) | undefined;
  onRemove?: ((id: string) => void) | undefined;
  onRename?: ((id: string, name: string) => void) | undefined;
  /** 给了，每个附件可以写一句说明 */
  onCaption?: ((id: string, caption: string) => void) | undefined;
  /** 给了就能调整先后 */
  onMove?: ((from: number, to: number) => void) | undefined;
  /** 换成另一份内容：重新选的文件、裁过的图、改过的文本 */
  onReplace?: ((id: string, file: File) => void) | undefined;
  onRetry?: ((id: string) => void) | undefined;
  onPause?: ((id: string) => void) | undefined;
}

/** 就是同一个文件。同名的不算：贴进来的截图都叫 image.png。 */
const sameFile = (one: Blob | undefined, other: File) => one instanceof File && one.name === other.name && one.size === other.size && one.lastModified === other.lastModified;

/** 打开着的是哪一个、在看还是在改 */
type Shown = { id: string; mode: "view" | "edit" } | null;

/** 附件编辑：添加、改名、说明、排序、替换、裁图、改文本、暂停与重试。清单由外面拿着，这里只显示和报告。 */
export function AttachmentEditor({ items, layout = "list", accept, maxSize, maxFiles, onAdd, onRemove, onRename, onCaption, onMove, onReplace, onRetry, onPause, className, style, ref, ...rest }: AttachmentEditorProps) {
  const words = useWords();
  const control = useControl(rest);
  const [shown, setShown] = useState<Shown>(null);
  const still = control.disabled || control.readOnly, open = items.find((one) => one.id === shown?.id);
  const order = useReorder({ keys: items.map(({ id }) => id), grid: layout === "grid", disabled: still || !onMove, name: (at) => items[at]?.name ?? "", onMove: (from, to) => onMove?.(from, to) });
  const editable = (item: Attachment) => !still && !!onReplace && canEdit(item);
  const close = () => setShown(null);

  return (
    <div style={style} ref={ref} {...control.region} role="group" className={cx("du-forms-attach", className)} data-size={control.size} data-tone={control.tone}>
      {!still && onAdd && (
        <DropZone variant={items.length ? "strip" : "panel"} accept={accept} maxSize={maxSize} maxFiles={maxFiles} already={items.length} validate={(file) => (items.some((item) => sameFile(item.file, file)) ? words.tokenRepeated(file.name) : null)} multiple={maxFiles !== 1}
          onFiles={({ accepted }) => { if (accepted.length) onAdd(accepted); }} />
      )}
      {items.length ? (
        <ul {...order.box} ref={order.box.ref as never} className={layout === "grid" ? "du-forms-attach-grid" : "du-forms-attach-list"}>
          {items.map((item, at) => (
            <li key={item.id} {...order.item(at)} className="du-forms-attach-item" data-state={item.state}>
              {onMove && !still && items.length > 1 ? <Grip {...order.handle(at)} className="du-forms-grip" /> : null}
              <button type="button" className="du-forms-attach-open" aria-label={`${words.preview} ${item.name}`} disabled={!canView(item)} onClick={() => setShown({ id: item.id, mode: "view" })}>
                <Thumb item={item} />
              </button>
              <div className="du-forms-attach-words">
                <InlineEdit label={words.fileName} value={item.name} disabled={still || !onRename} stem check={(name) => (/[\\/:*?"<>|]/.test(name) ? '\\ / : * ? " < > |' : null)} onCommit={(name) => onRename?.(item.id, name)} />
                <span className="du-forms-attach-state">
                  {item.state === "running" ? <Spinner size="xs" /> : item.state === "failed" ? <Icon name="alert" size="xs" /> : null}
                  {stateText(item, words)}
                </span>
                {onCaption ? <InlineEdit allowEmpty label={words.caption} value={item.caption ?? ""} placeholder={words.captionHint} disabled={still} className="is-caption" onCommit={(text) => onCaption(item.id, text)} /> : null}
              </div>
              {still ? null : (
                <div className="du-forms-attach-acts">
                  {(item.state === "failed" || item.state === "paused") && onRetry ? (
                    <IconButton size="xs" icon={item.state === "paused" ? "play" : "refresh"} label={`${words.retry} ${item.name}`} hint={words.retry} onClick={() => onRetry(item.id)} />
                  ) : item.state === "running" && onPause ? (
                    <IconButton size="xs" icon="pause" label={`${words.stop} ${item.name}`} hint={words.stop} onClick={() => onPause(item.id)} />
                  ) : editable(item) ? (
                    <IconButton size="xs" icon="edit" label={item.kind === "image" ? words.editPicture : words.editText} onClick={() => setShown({ id: item.id, mode: "edit" })} />
                  ) : null}
                  {onReplace && <FileButton size="xs" icon="upload" label={words.replace} accept={accept} multiple={false} onFiles={([file]) => file && onReplace(item.id, file)} />}
                  {onRemove && <IconButton size="xs" icon="close" label={words.removeItem(item.name)} hint={words.remove} onClick={() => onRemove(item.id)} />}
                </div>
              )}
              {item.state === "running" ? <ProgressBar size="sm" className="du-forms-progress" label={item.name} max={1} value={item.progress} /> : null}
            </li>
          ))}
        </ul>
      ) : null}
      {(still || !onAdd) && !items.length ? <p className="du-forms-attach-none">{words.noAttachments}</p> : null}
      {open && (shown?.mode === "view"
        ? <AttachmentPreview items={items} current={open.id} onCurrentChange={(id) => setShown({ id, mode: "view" })} onClose={close} onEdit={editable(open) ? (id) => setShown({ id, mode: "edit" }) : undefined} />
        : open.kind === "image"
          ? <ImageEditor open source={open.file ?? open.url ?? ""} name={open.name} onClose={close} onApply={(blob) => { onReplace?.(open.id, new File([blob], open.name, { type: blob.type })); close(); }} />
          : <TextEditor item={open} onClose={close} onSave={(text) => onReplace?.(open.id, new File([text], open.name, { type: open.type || "text/plain" }))} />)}
    </div>
  );
}
