import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { clock } from "../core/format.ts";
import { enterModal } from "../../foundation/layers.ts";
import { cx, IconButton, isComposing, useNow } from "../core/foundation.ts";
import { useArtifactWords } from "../words.tsx";
import { SlideFit, type Slide } from "./Deck.tsx";
import "./show.css";

export interface SlideShowProps {
  title: string;
  slides: readonly Slide[];
  startAt?: string | undefined;
  width?: number | undefined;
  height?: number | undefined;
  /** 讲者视图：这一页、下一页、备注、用时。 */
  presenter?: boolean | undefined;
  renderSlide: (slide: Slide, index: number) => ReactNode;
  /** 报告停在哪一页。 */
  onClose: (slideId: string) => void;
}

/** 放映。方向键、空格、翻页笔都能翻；数字加回车跳页，B 黑屏，N 开关备注，Esc 结束。 */
export function SlideShow({ title, slides, startAt, width = 1280, height = 720, presenter = false, renderSlide, onClose }: SlideShowProps) {
  const t = useArtifactWords();
  const node = useRef<HTMLDialogElement>(null);
  const visible = slides.filter((slide) => !slide.hidden || slide.id === startAt);
  const [at, setAt] = useState(() => Math.max(0, visible.findIndex((slide) => slide.id === startAt)));
  const [ended, setEnded] = useState(false);
  const [black, setBlack] = useState(false);
  const [speaking, setSpeaking] = useState(presenter);
  const [idle, setIdle] = useState(false);
  const [paused, setPaused] = useState<number>();
  const [since, setSince] = useState(() => Date.now());
  const now = useNow(1000);
  const digits = useRef("");
  const wake = useRef<ReturnType<typeof setTimeout>>(undefined);
  const slide = visible[at];
  const next = visible[at + 1];

  useLayoutEffect(() => {
    const dialog = node.current;
    if (!dialog) return;
    const before = document.activeElement;
    if (!dialog.open) dialog.showModal();
    const away = enterModal();
    dialog.focus();
    // 能全屏就全屏；浏览器或外壳不许时，铺满窗口照样能放。
    void dialog.requestFullscreen?.().catch(() => undefined);
    return () => {
      away();
      if (document.fullscreenElement === dialog) void document.exitFullscreen().catch(() => undefined);
      dialog.close();
      if (before instanceof HTMLElement && before.isConnected) before.focus({ preventScroll: true });
    };
  }, []);
  const stir = () => {
    setIdle(false);
    clearTimeout(wake.current);
    wake.current = setTimeout(() => setIdle(true), 2200);
  };
  useEffect(() => { stir(); return () => clearTimeout(wake.current); }, []);

  const leave = () => onClose((slide ?? visible[0])?.id ?? "");
  const go = (to: number) => {
    setBlack(false);
    if (to >= visible.length) { setEnded(true); return; }
    setEnded(false);
    setAt(Math.max(0, to));
  };
  const back = () => go(ended ? visible.length - 1 : at - 1);
  const forward = () => { if (ended) leave(); else go(at + 1); };
  const elapsed = Math.max(0, ((paused ?? now) - since) / 1000);

  if (!slide) return null;
  return (
    <dialog ref={node} aria-label={t.slides.showing(title)} tabIndex={-1} className={cx("du-artifacts-show", speaking && "du-artifacts-show-speaking")} data-idle={(idle && !speaking) || undefined} data-theme="dark"
      onCancel={(event) => { event.preventDefault(); leave(); }} onPointerMove={stir}
      onKeyDown={(event) => {
        event.stopPropagation();
        if (isComposing(event) || event.ctrlKey || event.metaKey || event.altKey) return;
        if (/^\d$/u.test(event.key)) { digits.current = (digits.current + event.key).slice(-3); return; }
        const typed = Number(digits.current);
        digits.current = "";
        const onButton = (event.target as HTMLElement).closest("button");
        if (event.key === "Enter" && typed > 0) go(Math.min(typed, visible.length) - 1);
        else if ((event.key === "Enter" || event.key === " ") && onButton) return;
        else if (["ArrowRight", "ArrowDown", "PageDown", " ", "Enter"].includes(event.key)) { if (event.shiftKey && event.key === " ") back(); else forward(); }
        else if (["ArrowLeft", "ArrowUp", "PageUp", "Backspace"].includes(event.key)) back();
        else if (event.key === "Home") go(0);
        else if (event.key === "End") go(visible.length - 1);
        else if (event.key.toLowerCase() === "b" || event.key === ".") setBlack(!black);
        else if (event.key.toLowerCase() === "n") setSpeaking(!speaking);
        else if (event.key === "Escape") leave();
        else return;
        event.preventDefault();
      }}>
      <div className="du-artifacts-show-screen" onClick={(event) => { if (!(event.target as HTMLElement).closest("a, button, input, video, audio, summary")) forward(); }} onContextMenu={(event) => { event.preventDefault(); back(); }}>
        {ended ? <p className="du-artifacts-show-end">{t.slides.ended}</p> : black ? <span className="du-foundation-hidden">{t.slides.black}</span> : <SlideFit key={slide.id} width={width} height={height}>{renderSlide(slide, slides.indexOf(slide))}</SlideFit>}
      </div>
      <span role="status" className="du-foundation-hidden">{ended ? t.slides.ended : t.slides.pageOf(at + 1, slide.title, false)}</span>
      {speaking && (
        <aside aria-label={t.slides.presenter}>
          <div className="du-artifacts-show-clock">
            <time>{clock(elapsed)}</time>
            <IconButton icon={paused === undefined ? "pause" : "play"} label={paused === undefined ? t.slides.pauseClock : t.slides.resumeClock} size="sm" onClick={() => { if (paused === undefined) setPaused(Date.now()); else { setSince(since + Date.now() - paused); setPaused(undefined); } }} />
            <IconButton icon="undo" label={t.slides.resetClock} size="sm" onClick={() => { setSince(Date.now()); if (paused !== undefined) setPaused(Date.now()); }} />
          </div>
          <h3>{next ? t.slides.nextUp : t.slides.lastPage}</h3>
          {next && <div inert className="du-artifacts-show-next" style={{ aspectRatio: `${width} / ${height}` }}><SlideFit width={width} height={height}>{renderSlide(next, slides.indexOf(next))}</SlideFit></div>}
          <h3>{t.slides.notes}</h3>
          <p tabIndex={0}>{slide.notes || <span>{t.slides.noNotes}</span>}</p>
        </aside>
      )}
      <footer>
        <IconButton icon="chevronLeft" label={t.slides.previous} disabled={at === 0 && !ended} onClick={back} />
        <span>{at + 1} / {visible.length}</span>
        <IconButton icon="chevronRight" label={t.slides.next} onClick={forward} />
        <IconButton icon="text" label={t.slides.presenter} shortcut="n" pressed={speaking} onClick={() => setSpeaking(!speaking)} />
        <IconButton icon="moon" label={t.slides.blackout} shortcut="b" pressed={black} onClick={() => setBlack(!black)} />
        <IconButton icon="close" label={t.slides.stop} shortcut="esc" onClick={leave} />
      </footer>
      <i aria-hidden="true" className="du-artifacts-show-progress" style={{ transform: `scaleX(${(at + 1) / visible.length})` }} />
    </dialog>
  );
}
