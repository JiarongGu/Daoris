import type { RootProps } from "../../foundation/utils.ts";
import { useEffect, useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { clock } from "../core/format.ts";
import { useModal } from "../../foundation/modal.ts";
import { cx, IconButton, isComposing, useNow } from "../core/foundation.ts";
import { useArtifactWords } from "../words.tsx";
import { SlideFit, type Slide } from "./Deck.tsx";
import "../browser/browser.css";
import "./show.css";

export interface SlideShowProps extends Pick<RootProps, "className" | "style"> {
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
export function SlideShow({ title, slides, startAt, width = 1280, height = 720, presenter = false, renderSlide, onClose, className, style }: SlideShowProps) {
  const t = useArtifactWords();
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

  const leave = () => onClose((slide ?? visible[0])?.id ?? "");
  const modal = useModal({ onLeave: leave, focus: (dialog) => dialog });
  // 排在上面之后：先打开，再放大到全屏。
  useLayoutEffect(() => {
    const dialog = modal.ref.current;
    if (!dialog) return;
    // 能全屏就全屏；浏览器或外壳不许时，铺满窗口照样能放。
    void dialog.requestFullscreen?.().catch(() => undefined);
    return () => {
      if (document.fullscreenElement === dialog) void document.exitFullscreen().catch(() => undefined);
    };
  }, []);
  const stir = () => {
    setIdle(false);
    clearTimeout(wake.current);
    wake.current = setTimeout(() => setIdle(true), 2200);
  };
  useEffect(() => { stir(); return () => clearTimeout(wake.current); }, []);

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
    <dialog style={style} {...modal} aria-label={t.slides.showing(title)} tabIndex={-1} className={cx("du-artifacts-show", speaking && "du-artifacts-show-speaking", className)} data-idle={(idle && !speaking) || undefined} data-theme="dark"
      onPointerMove={stir}
      onKeyDown={(event) => {
        modal.onKeyDown(event);
        if (event.defaultPrevented) return;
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
