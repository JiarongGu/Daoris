import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import type { MenuEntryList } from "../navigation/overlay/Menu.tsx";
import { useEffect, useRef, useState, type CSSProperties, type KeyboardEvent, type PointerEvent, type ReactNode } from "react";
import { Icon } from "./core/icons.tsx";
import { IconButton } from "../foundation/button.tsx";
import { CaptionLayer, type CaptionSize } from "./Captions.tsx";
import { Waiting } from "./controls.tsx";
import { useDeckSource, useDeckState, useMediaDeck, type MediaDeck } from "./core/deck.ts";
import { cx, useControlled, useLatest, useSize } from "./core/hooks.ts";
import type { CaptionTrack, Chapter, Marker, Size } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import { SeekBar } from "./SeekBar.tsx";
import { DeckTrouble, handleDeckKey, PlayButton, RateMenu, SkipButton, TimeReadout, VolumeControl } from "./transport.tsx";
import "./styles/base.css";
import { Empty } from "../foundation/empty.tsx";
import "./styles/video.css";

/** 按时间画一帧。画布已按屏幕密度缩放，坐标就是 size 里的像素。 */
export type PaintFrame = (context: CanvasRenderingContext2D, time: number, size: Size) => void;

export interface VideoPlayerProps {
  /** 还没准备好时不给，画面保持等待的样子。 */
  src?: string;
  title: string;
  poster?: string;
  deck?: MediaDeck;
  /** 画面宽高比。默认 16 / 9。 */
  ratio?: number;
  /** 画面由代码画，src 只出声音，两者按同一个时间走。用来放生成的动画。 */
  paint?: PaintFrame;
  tracks?: readonly CaptionTrack[];
  /** 选中的字幕 id；null 是关。 */
  track?: string | null;
  defaultTrack?: string | null;
  onTrackChange?: (id: string | null) => void;
  chapters?: readonly Chapter[];
  markers?: readonly Marker[];
  /** 给了就有标记按钮，按 N 也行。 */
  onMarkerAdd?: (time: number) => void;
  /** 进度条悬停时浮出的画面。用 paint 时不给也会自动画。 */
  preview?: (time: number) => ReactNode;
  /** 右上角的操作，和标题一起出现。 */
  actions?: ReactNode;
  onEnded?: () => void;
  className?: string;
  style?: CSSProperties;
}

const quiet = 2600;

/** 视频播放器：字幕、章节、标记、悬停预览、小窗和全屏。 */
export function VideoPlayer({
  src, title, poster, deck: given, ratio = 16 / 9, paint, tracks = [], track, defaultTrack = null, onTrackChange, chapters, markers,
  onMarkerAdd, preview, actions, onEnded, className, style,
}: VideoPlayerProps) {
  const words = useMediaWords();
  const own = useMediaDeck();
  const deck = given ?? own;
  const state = useDeckState(deck);
  useDeckSource(deck, src);
  const stage = useSize<HTMLDivElement>();
  const [chosen, setChosen] = useControlled<string | null>(track, defaultTrack, onTrackChange);
  const lastTrack = useRef<string | null>(null);
  const [captionSize, setCaptionSize] = useState<CaptionSize>("medium");
  const [begun, setBegun] = useState(false);
  const [near, setNear] = useState(false);
  const [menus, setMenus] = useState(0);
  // full 是系统全屏；filled 是系统不许时退而铺满窗口
  const [mode, setMode] = useState<"inline" | "full" | "filled">("inline");
  const timer = useRef(0);

  const active = tracks.find((item) => item.id === chosen);
  const broken = state.problem !== null && state.problem !== "blocked";
  const disabled = !src || broken;
  const shown = !state.playing || near || menus > 0;
  // 封面只在第一次播放之前盖着
  const covered = Boolean(poster) && !begun;

  useEffect(() => setBegun(false), [src]);
  useEffect(() => {
    if (state.playing) setBegun(true);
  }, [state.playing]);
  useEffect(() => () => window.clearTimeout(timer.current), []);

  const wake = (hold = quiet) => {
    setNear(true);
    window.clearTimeout(timer.current);
    timer.current = window.setTimeout(() => setNear(false), hold);
  };

  useEffect(() => {
    const change = () => {
      const full = document.fullscreenElement !== null && document.fullscreenElement === stage.node.current;
      setMode((old) => (full ? "full" : old === "full" ? "inline" : old));
    };
    document.addEventListener("fullscreenchange", change);
    return () => document.removeEventListener("fullscreenchange", change);
  }, [stage.node]);

  const toggleFull = () => {
    const element = stage.node.current;
    if (!element) return;
    if (mode === "full") void document.exitFullscreen().catch(() => setMode("inline"));
    else if (mode === "filled") setMode("inline");
    else if (document.fullscreenEnabled) element.requestFullscreen().catch(() => setMode("filled"));
    else setMode("filled");
  };
  const floatable = state.pictured && !paint && document.pictureInPictureEnabled;
  const toggleFloat = () => {
    const element = deck.element();
    if (!(element instanceof HTMLVideoElement)) return;
    const turn: Promise<unknown> = document.pictureInPictureElement === element ? document.exitPictureInPicture() : element.requestPictureInPicture();
    // 系统不许开小窗时留在原处，播放不受影响
    turn.catch(() => undefined);
  };
  const toggleCaptions = () => {
    if (chosen) lastTrack.current = chosen;
    setChosen(chosen ? null : lastTrack.current ?? tracks[0]?.id ?? null);
  };

  const keys = (event: KeyboardEvent) => {
    if (!src) return;
    wake();
    if (event.key === "Escape" && mode === "filled") {
      event.preventDefault();
      event.stopPropagation();
      setMode("inline");
      return;
    }
    handleDeckKey(event, deck, {
      onFullscreen: toggleFull,
      onCaptions: tracks.length ? toggleCaptions : undefined,
      onMarker: onMarkerAdd && (() => onMarkerAdd(deck.time())),
    });
  };
  const tap = (event: PointerEvent) => {
    // 菜单开着时，这一下只用来收起菜单
    if (event.button !== 0 || disabled || menus > 0) return;
    // 手指点一下先叫出控制条，鼠标点一下直接播放或暂停
    if (event.pointerType === "touch" && state.playing) {
      if (near) setNear(false);
      else wake();
    } else deck.toggle();
  };

  const captionEntries: MenuEntryList = [
    {
      type: "choice",
      id: "track",
      label: words.captions,
      value: chosen ?? "",
      options: [{ value: "", label: words.off }, ...tracks.map((item) => ({ value: item.id, label: item.label }))],
      onChange: (id) => setChosen(id || null),
    },
    { type: "separator" },
    {
      type: "choice",
      id: "size",
      label: words.captionSize,
      value: captionSize,
      options: (["small", "medium", "large"] as const).map((size) => ({ value: size, label: words.captionSizes[size] })),
      onChange: (size) => setCaptionSize(size as CaptionSize),
    },
  ];
  const countMenu = (open: boolean) => setMenus((old) => Math.max(0, old + (open ? 1 : -1)));
  const thumb = preview ?? (paint && ((time: number) => <PaintedThumb paint={paint} time={time} ratio={ratio} />));

  return (
    <div ref={stage.ref} className={cx("du-media-video", className)} data-theme="dark" data-mode={mode} data-idle={shown ? undefined : ""}
      // 点过画面之后快捷键就该管用，所以外框自己要能接住焦点
      role="group" aria-label={title} tabIndex={-1} style={{ aspectRatio: mode === "inline" ? ratio : undefined, ...style }} onKeyDown={keys}
      onPointerMove={(event) => event.pointerType !== "touch" && wake()} onPointerLeave={(event) => event.pointerType !== "touch" && wake(400)}
      onFocus={(event) => event.target.matches(":focus-visible") && wake()}>
      <video ref={deck.attach} src={src} preload="metadata" playsInline onEnded={onEnded} />
      {paint && src && <PaintedStage deck={deck} paint={paint} size={stage.size} />}
      {covered && src && <img className="du-media-video-poster" src={poster} alt="" draggable={false} />}
      <div className="du-media-video-touch" onPointerUp={tap} onDoubleClick={toggleFull} />
      {active && !covered && <CaptionLayer deck={deck} cues={active.cues} language={active.language} size={captionSize} raised={shown} />}
      {state.waiting && !broken && <Waiting label={words.buffering} />}
      {!src && <Empty icon="video" title={words.playerPending} />}
      {src && !state.playing && !begun && !broken && (
        <button type="button" className="du-media-video-start" aria-label={`${words.play} ${title}`} onClick={deck.play}><PlayMark /></button>
      )}
      <div className="du-media-video-head"><h3>{title}</h3>{actions}</div>
      <DeckTrouble deck={deck} />
      <div className="du-media-video-foot">
        <SeekBar deck={deck} disabled={disabled} chapters={chapters} markers={markers} preview={thumb} />
        <div className="du-media-video-row">
          <PlayButton deck={deck} variant="ghost" disabled={disabled} />
          <SkipButton deck={deck} seconds={-10} disabled={disabled} />
          <SkipButton deck={deck} seconds={10} disabled={disabled} />
          <VolumeControl deck={deck} disabled={disabled} />
          <TimeReadout deck={deck} />
          <span className="du-media-gap" />
          {onMarkerAdd && <IconButton icon="flag" label={words.markerAdd} shortcut="N" disabled={disabled} onClick={() => onMarkerAdd(deck.time())} />}
          {tracks.length > 0 && <MenuButton icon={<Icon name="captions" size="lg" />} size="md" side="top" align="center" label={words.captions} tone={chosen === null ? undefined : "accent"} disabled={disabled} entries={captionEntries} onOpenChange={countMenu} />}
          <RateMenu deck={deck} disabled={disabled} />
          {floatable && <IconButton icon={<Icon name="floating" size="lg" />} label={words.floating} disabled={disabled} onClick={toggleFloat} />}
          <IconButton icon={mode === "inline" ? "expand" : "shrink"} label={mode === "inline" ? words.fullscreen : words.leaveFullscreen} shortcut="F" disabled={disabled} onClick={toggleFull} />
        </div>
      </div>
    </div>
  );
}

const PlayMark = () => (
  <svg viewBox="0 0 24 24" width="30" height="30" aria-hidden="true"><path d="M8 5.6v12.8a.9.9 0 0 0 1.37.77l10.3-6.4a.9.9 0 0 0 0-1.54L9.37 4.83A.9.9 0 0 0 8 5.6Z" fill="currentColor" /></svg>
);

/** 按屏幕密度备好画布，再交给 paint。 */
function draw(canvas: HTMLCanvasElement, paint: PaintFrame, time: number, size: Size) {
  const context = canvas.getContext("2d");
  if (!context || !size.width || !size.height) return;
  const density = Math.min(2, window.devicePixelRatio || 1);
  const width = Math.round(size.width * density);
  const height = Math.round(size.height * density);
  if (canvas.width !== width || canvas.height !== height) Object.assign(canvas, { width, height });
  context.setTransform(density, 0, 0, density, 0, 0);
  context.clearRect(0, 0, size.width, size.height);
  paint(context, time, size);
}

function PaintedStage({ deck, paint, size }: { deck: MediaDeck; paint: PaintFrame; size: Size }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const frame = useLatest(() => canvas.current && draw(canvas.current, paint, deck.time(), size));
  // 直接听时间，不经过 React 重画
  useEffect(() => deck.subscribeTime(() => frame.current()), [deck, frame]);
  useEffect(() => {
    frame.current();
  }, [frame, paint, size]);
  return <canvas ref={canvas} className="du-media-video-canvas" aria-hidden="true" />;
}

function PaintedThumb({ paint, time, ratio }: { paint: PaintFrame; time: number; ratio: number }) {
  const canvas = useRef<HTMLCanvasElement>(null);
  const size = { width: 160, height: Math.round(160 / ratio) };
  useEffect(() => {
    if (canvas.current) draw(canvas.current, paint, time, { width: 160, height: Math.round(160 / ratio) });
  }, [paint, time, ratio]);
  return <canvas ref={canvas} style={size} />;
}
