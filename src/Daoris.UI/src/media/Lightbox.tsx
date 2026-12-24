import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { IconButton } from "../foundation/button.tsx";
import { enterModal } from "../foundation/layers.ts";
import { Filmstrip } from "./Album.tsx";
import { cx, isTyping, useControlled } from "./core/hooks.ts";
import type { PictureItem } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import { ZoomPane, type ZoomPaneHandle } from "./ZoomPane.tsx";
import "./styles/lightbox.css";

export interface LightboxProps {
  items: readonly PictureItem[];
  open: boolean;
  onClose: () => void;
  /** 当前第几张，从 0 数起；给了就由外面管。 */
  index?: number;
  defaultIndex?: number;
  onIndexChange?: (index: number) => void;
  /** 翻过最后一张回到第一张。 */
  loop?: boolean;
  /** 底下的胶片条。默认多于一张时显示。 */
  filmstrip?: boolean;
  /** 右上角的操作，例如下载、裁剪、发到会话。 */
  actions?: (item: PictureItem, index: number) => ReactNode;
  /** 详细信息；给了就有一个信息按钮。 */
  details?: (item: PictureItem, index: number) => ReactNode;
  className?: string;
}

/**
 * 全窗看图。用平台的对话框：焦点关在里面，Escape 关闭，关上后焦点回到打开它的地方。
 */
export function Lightbox(props: LightboxProps) {
  // 关上就整个卸下，下次打开从头来
  return props.open && props.items.length ? <OpenLightbox {...props} /> : null;
}

function OpenLightbox({
  items, onClose, index, defaultIndex = 0, onIndexChange, loop = false, filmstrip = items.length > 1, actions, details, className,
}: LightboxProps) {
  const words = useMediaWords();
  const title = useId();
  const dialog = useRef<HTMLDialogElement>(null);
  const pane = useRef<ZoomPaneHandle>(null);
  const [at, setAt] = useControlled(index, defaultIndex, onIndexChange);
  const [informed, setInformed] = useState(false);
  // 图可能在打开期间被删掉几张
  const now = Math.min(Math.max(0, at), items.length - 1);
  const item = items[now];

  useLayoutEffect(() => {
    const element = dialog.current;
    if (!element) return;
    if (!element.open) element.showModal();
    const away = enterModal();
    element.querySelector<HTMLElement>(".du-media-zoom-frame")?.focus({ preventScroll: true });
    return () => { away(); element.close(); };
  }, []);

  // 左右两张先取好，翻过去不等
  useEffect(() => {
    for (const near of [items[now + 1], items[now - 1]]) {
      if (near) new Image().src = near.src;
    }
  }, [items, now]);

  const go = (step: number) => {
    const next = now + step;
    if (next >= 0 && next < items.length) setAt(next);
    else if (loop && items.length > 1) setAt((next + items.length) % items.length);
  };

  const keys = (event: KeyboardEvent) => {
    if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || isTyping(event.target)) return;
    const { key } = event;
    if (pane.current?.press(key, event.shiftKey)) event.preventDefault();
    else if (key === "ArrowLeft" || key === "PageUp") go(-1);
    else if (key === "ArrowRight" || key === "PageDown") go(1);
    else if (key === "Home") setAt(0);
    else if (key === "End") setAt(items.length - 1);
    else if (key.toLowerCase() === "i" && details) setInformed((old) => !old);
    else return;
    event.preventDefault();
  };

  const name = item.title ?? item.alt;
  return (
    <dialog ref={dialog} className={cx("du-media-lightbox", className)} data-theme="dark" aria-labelledby={title} onKeyDown={keys}
      onCancel={(event) => {
        // 里面的文件选择框也会发 cancel，别认错
        if (event.target !== event.currentTarget) return;
        event.preventDefault();
        onClose();
      }}
      onClose={(event) => {
        if (event.target === event.currentTarget && !event.currentTarget.open) onClose();
      }}>
      <header>
        <div className="du-media-lightbox-title">
          <h2 id={title}>{name}</h2>
          {items.length > 1 && <span aria-live="polite" aria-label={words.position(now + 1, items.length)}>{now + 1} / {items.length}</span>}
        </div>
        <div className="du-media-lightbox-acts">
          {actions?.(item, now)}
          {details && <IconButton icon="info" label={words.details} shortcut="I" pressed={informed} tone={informed ? "accent" : undefined} onClick={() => setInformed(!informed)} />}
          <IconButton icon="close" label={words.close} shortcut="Esc" onClick={onClose} />
        </div>
      </header>
      <div className="du-media-lightbox-body">
        <div className="du-media-lightbox-stage">
          <ZoomPane key={item.id} ref={pane} src={item.src} alt={item.alt} width={item.width} height={item.height} wheel="zoom" tone="stage" onSwipe={go} />
          {items.length > 1 && <>
            <IconButton size="lg" icon="chevronLeft" label={words.previous} shortcut="left" round className="du-media-lightbox-side" data-side="left" disabled={!loop && now === 0} onClick={() => go(-1)} />
            <IconButton size="lg" icon="chevronRight" label={words.next} shortcut="right" round className="du-media-lightbox-side" data-side="right" disabled={!loop && now === items.length - 1} onClick={() => go(1)} />
          </>}
        </div>
        {informed && details && <aside aria-label={words.details}>{details(item, now)}</aside>}
      </div>
      {(item.caption || filmstrip) && (
        <footer>
          {item.caption && <p>{item.caption}</p>}
          {filmstrip && <Filmstrip items={items} index={now} onIndexChange={setAt} />}
        </footer>
      )}
    </dialog>
  );
}
