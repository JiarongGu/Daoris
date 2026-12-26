/* 这一次要带上的内容。图片看得见图，粘贴的看得见开头，其余看得见类型与来处。 */
import { useRef, useState, type ReactNode } from "react";
import { FileRows, usePreview, weightOf } from "../../conversation/parts/Files.tsx";
import { formatBytes, inferKind, splitName } from "../../files/format.ts";
import { FileGlyph } from "../../files/Glyph.tsx";
import { IconButton } from "../../foundation/Button.tsx";
import { useRoving } from "../../foundation/hooks.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { ProgressRing } from "../../foundation/Loading.tsx";
import { Spinner } from "../../foundation/Spinner.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import type { Attachment, AttachmentForm, PromptAttachment } from "../types.ts";
import { usePromptWords, type PromptWords } from "../words.tsx";
import "../styles/attach.css";

const icons: Partial<Record<AttachmentForm, IconName>> = { link: "globe", selection: "quote", paste: "clipboard", conversation: "chat", branch: "branch", document: "fileText", screenshot: "image", image: "image" };

/** 交给对话目录显示时用它，多出来的字段收起，种类归到那边认识的四种。 */
export function asAttachment({ id, name, size, kind, preview, loadPreview, state, error }: PromptAttachment): Attachment {
  const known: Attachment["kind"] = kind === "image" || kind === "screenshot" ? "image" : kind === "link" ? "link" : kind === "text" || kind === "paste" || kind === "selection" ? "text" : "file";
  return { id, name, kind: known, ...(size === undefined ? {} : { size }), ...(preview === undefined ? {} : { preview }), ...(loadPreview === undefined ? {} : { loadPreview }), ...(state === undefined ? {} : { state }), ...(error === undefined ? {} : { error }) };
}

export interface AttachmentCardProps extends RootProps {
  item: PromptAttachment;
  onRemove?: ((id: string) => void) | undefined;
  onOpen?: ((id: string) => void) | undefined;
  onRetry?: ((id: string) => void) | undefined;
  /** 把粘贴的卡片还原成文字。 */
  onUnpack?: ((id: string) => void) | undefined;
}

type Act = NonNullable<PromptAttachment["actions"]>[number];
const can = ({ actions }: PromptAttachment, act: Act) => !actions || actions.includes(act);
const isPicture = ({ kind }: PromptAttachment) => kind === "image" || kind === "screenshot";

/** 名字下面的一行：是什么、有多大，或者停在哪里。 */
function factsOf({ name, kind = "file", state = "ready", error, progress, description, lines, size }: PromptAttachment, words: PromptWords): string {
  if (state === "failed") return error ?? words.attach.failed;
  if (state === "loading") return progress === undefined ? words.attach.loading : `${words.attach.loading} ${words.percent(progress)}`;
  return [description ?? (kind === "file" ? splitName(name).extension.replace(".", "").toUpperCase() : words.attach.forms[kind]), lines ? words.attach.lines(lines) : "", size === undefined ? "" : formatBytes(size)].filter(Boolean).join(" · ");
}

export function AttachmentCard({ item, onRemove: remove, onOpen: open, onRetry: retry, onUnpack: unpack, className, style, ref }: AttachmentCardProps) {
  const words = usePromptWords(), spot = useRef<HTMLButtonElement>(null), preview = usePreview(item, spot);
  const { id, name, kind = "file", state = "ready", progress } = item;
  const onRemove = can(item, "remove") ? remove : undefined, onOpen = can(item, "open") ? open : undefined, onRetry = can(item, "retry") ? retry : undefined, onUnpack = can(item, "unpack") ? unpack : undefined;
  // 预览打不开（格式不认得、地址失效）就按普通文件显示，不留一张破图。还没取到时先占住图的位置，取到以后不跳动。
  const [broken, setBroken] = useState<string>();
  const picture = isPicture(item) && preview !== null && (preview === undefined || preview !== broken);
  const text = (kind === "paste" || kind === "selection") && item.excerpt;
  const shape = picture ? "image" : text ? "text" : "file";
  const failed = state === "failed", loading = state === "loading";
  const facts = factsOf(item, words);
  const spinning = progress === undefined ? <Spinner size="lg" /> : <ProgressRing label={words.attach.loading} value={Math.round(progress * 100)} />;
  const note = item.caution ?? (item.kept ? words.attach.kept : undefined);
  let body: ReactNode;
  if (picture) body = preview ? <img src={preview} alt="" draggable={false} onError={() => setBroken(preview)} /> : <span className="du-prompt-card-mark"><Icon name="image" size="lg" /></span>;
  else if (text) body = <><span className="du-prompt-card-excerpt">{item.excerpt}</span><span className="du-prompt-card-label">{words.attach.forms[kind]}{item.lines ? ` · ${words.attach.lines(item.lines)}` : ""}</span></>;
  else body = (
    <>
      <span className="du-prompt-card-mark">
        {loading ? spinning : failed ? <Icon name="alert" size="lg" />
          : kind === "folder" ? <FileGlyph kind="folder" size={26} /> : icons[kind] ? <Icon name={icons[kind]!} size="lg" /> : <FileGlyph kind={inferKind(name)} size={22} />}
      </span>
      <span className="du-prompt-card-text"><span className="du-prompt-card-name">{name}</span><span className="du-prompt-card-facts">{facts}</span></span>
    </>
  );
  const spoken = [name, facts, note].filter(Boolean).join("，");
  return (
    <div style={style} ref={ref} role="listitem" className={cx("du-prompt-card", className)} data-shape={shape} data-state={state} data-caution={item.caution ? "" : undefined}
      onKeyDown={event => { if ((event.key === "Delete" || event.key === "Backspace") && onRemove) { event.preventDefault(); onRemove(id); } }}>
      <button ref={spot} type="button" data-card="" className="du-prompt-card-main" title={[name, failed ? facts : note].filter(Boolean).join("\n")} aria-label={onOpen && !failed ? words.attach.open(spoken) : spoken} aria-disabled={onOpen && !loading ? undefined : true}
        onClick={() => { if (failed) onRetry?.(id); else if (!loading) onOpen?.(id); }}>
        {body}
      </button>
      {shape !== "file" && loading && <span className="du-prompt-card-veil">{spinning}</span>}
      {shape !== "file" && failed && <span className="du-prompt-card-veil" data-failed=""><Icon name="alert" size="lg" /></span>}
      {note && !failed && <span className="du-prompt-card-badge" title={note}><Icon name={item.caution ? "warning" : "pin"} size="xs" /></span>}
      <span className="du-prompt-card-acts">
        {failed && onRetry && <button type="button" tabIndex={-1} aria-label={words.attach.retry(name)} title={words.retry} onClick={() => onRetry(id)}><Icon name="refresh" size="xs" /></button>}
        {kind === "paste" && onUnpack && state === "ready" && <button type="button" tabIndex={-1} aria-label={words.editor.undoPaste} title={words.editor.undoPaste} onClick={() => onUnpack(id)}><Icon name="text" size="xs" /></button>}
        {onRemove && <button type="button" tabIndex={-1} aria-label={words.attach.remove(name)} title={words.remove} onClick={() => onRemove(id)}><Icon name="close" size="xs" /></button>}
      </span>
    </div>
  );
}

export interface AttachmentTrayProps extends Omit<AttachmentCardProps, "item">, RootProps {
  items: readonly PromptAttachment[];
  /** 最多摆几张卡片，默认 6。再多就先露出这几张，展开后是一份高度有上限的清单。 */
  limit?: number;
  onClear?: (() => void) | undefined;
  /** 把没成功的一起再试一次。不写就一张一张来。 */
  onRetryAll?: ((ids: readonly string[]) => void) | undefined;
}

/**
 * 几份是卡片，左右键在里面走，Delete 移除。
 * 几十上百份时占的地方不变：没成功的排在最前面，不会被收起来；一共多少、添加到第几份写在下面一行。
 */
export function AttachmentTray({ items, limit = 6, onClear, onRetryAll, className, style, ref, ...acts }: AttachmentTrayProps) {
  const words = usePromptWords(), { onRemove, onOpen, onRetry, onUnpack } = acts;
  const [open, setOpen] = useState(false);
  const roving = useRoving({ selector: "[data-card]", loop: false });
  if (items.length === 0) return null;
  // 只多出一个时不值得收起。
  const many = items.length > limit + 1, listed = many && open;
  const failed = items.filter(({ state }) => state === "failed"), waiting = items.filter(({ state }) => state === "loading").length, again = failed.filter(item => can(item, "retry"));
  const sorted = many && failed.length ? [...failed, ...items.filter(({ state }) => state !== "failed")] : items;
  const remove = onRemove && ((id: string) => {
    // 焦点随卡片消失之前先移到旁边那张。
    const card = document.activeElement?.closest<HTMLElement>(".du-prompt-card");
    const cards = card ? [...card.parentElement!.querySelectorAll<HTMLElement>("[data-card]")] : [];
    const at = cards.findIndex(node => card!.contains(node));
    if (at >= 0) (cards[at + 1] ?? cards[at - 1])?.focus();
    onRemove(id);
  });
  const size = weightOf(items);
  return (
    <div style={style} ref={ref} className={cx("du-prompt-tray", className)}>
      {listed ? (
        <FileRows files={sorted} label={words.attach.tray} onRemove={onRemove && (id => { if (can(items.find(item => item.id === id)!, "remove")) onRemove(id); })}
          facts={item => item.state === "failed" ? { note: factsOf(item, words), tone: "danger", end: "" } : item.state === "loading" ? { end: factsOf(item, words) }
            : { note: item.caution ?? item.description, tone: item.caution ? "warning" : undefined, end: item.size === undefined ? item.lines ? words.attach.lines(item.lines) : "" : formatBytes(item.size) }}
          onOpen={(onOpen ?? onRetry) && (item => { if (item.state === "failed") { if (can(item, "retry")) onRetry?.(item.id); } else if (item.state !== "loading" && can(item, "open")) onOpen?.(item.id); })}
          actions={item => <>
            {item.state === "failed" && onRetry && can(item, "retry") && <IconButton size="xs" tabIndex={-1} icon="refresh" label={words.attach.retry(item.name)} hint={words.retry} onClick={() => onRetry(item.id)} />}
            {item.kind === "paste" && item.state !== "failed" && onUnpack && can(item, "unpack") && <IconButton size="xs" tabIndex={-1} icon="text" label={words.editor.undoPaste} onClick={() => onUnpack(item.id)} />}
            {onRemove && can(item, "remove") && <IconButton size="xs" tabIndex={-1} icon="close" label={words.attach.remove(item.name)} hint={words.remove} onClick={() => onRemove(item.id)} />}
          </>} />
      ) : (
        <div role="list" aria-label={words.attach.tray} className="du-prompt-tray-list" onKeyDown={roving}>
          {(many ? sorted.slice(0, limit) : items).map(item => <AttachmentCard key={item.id} item={item} {...acts} onRemove={remove} />)}
        </div>
      )}
      {(many || (items.length > 3 && onClear)) && (
        <div className="du-prompt-tray-foot">
          <span>{waiting ? words.attach.progress(items.length - waiting, items.length) : [words.attach.total(items.length), size ? formatBytes(size) : ""].filter(Boolean).join(" · ")}</span>
          {failed.length > 0 && <span data-failed="">{words.attach.failures(failed.length)}</span>}
          {again.length > 1 && onRetryAll && <button type="button" onClick={() => onRetryAll(again.map(({ id }) => id))}>{words.retry}</button>}
          {many && <button type="button" aria-expanded={open} onClick={() => setOpen(!open)}>{open ? words.attach.less : words.attach.more(items.length - limit)}</button>}
          {onClear && <button type="button" onClick={onClear}>{words.attach.clear}</button>}
        </div>
      )}
    </div>
  );
}
