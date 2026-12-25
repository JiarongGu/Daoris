import { useEffect, useState, type CSSProperties, type ReactNode } from "react";
import { Icon } from "./core/icons.tsx";
import { Button, IconButton } from "../foundation/button.tsx";
import { useDeckSource, useDeckState, useMediaDeck, type MediaDeck } from "./core/deck.ts";
import { cx } from "./core/hooks.ts";
import { usePeaks, type Peaks, type UsePeaksOptions } from "./core/peaks.ts";
import { formatTime } from "./core/time.ts";
import type { Chapter, Marker, Span } from "./core/types.ts";
import { useMediaWords } from "./core/words.tsx";
import { SeekBar } from "./SeekBar.tsx";
import { DeckTrouble, handleDeckKey, PlayButton, RateMenu, SkipButton, TimeReadout, VolumeControl } from "./transport.tsx";
import { Waveform } from "./Waveform.tsx";
import "./styles/base.css";
import "./styles/audio.css";
import "./styles/picture.css";

export interface AudioPlayerProps {
  /** 还没准备好时不给，播放器保持等待的样子。 */
  src?: string;
  title: string;
  subtitle?: ReactNode;
  /** 封面图地址；不给就用一个音符。 */
  artwork?: string;
  /** 自带一台播放机，好让字幕稿、标记列表和它同步。 */
  deck?: MediaDeck;
  /** 波形峰值；"auto" 从文件里算；不给就用普通进度条。 */
  peaks?: Peaks | "auto";
  /** 自动波形的采样点数和文件大小预算。仅在 peaks 为 auto 时使用。 */
  peakOptions?: UsePeaksOptions;
  /** 文件读到之前先显示的总长，秒。 */
  duration?: number;
  /** compact：一行，适合会话里的语音；full：带标题、波形和全部控制。 */
  layout?: "full" | "compact";
  chapters?: readonly Chapter[];
  markers?: readonly Marker[];
  onMarkerMove?: (marker: Marker, time: number) => void;
  /** 给了就有标记按钮，按 N 也行。 */
  onMarkerAdd?: (time: number) => void;
  /** 允许在波形上拖选一段来循环。 */
  sectionable?: boolean;
  onSectionChange?: (section: Span | null) => void;
  /** 标题右边的操作，例如下载。 */
  actions?: ReactNode;
  onEnded?: () => void;
  className?: string;
  style?: CSSProperties;
}

/** 音频播放器。同一页里一次只响一个。 */
export function AudioPlayer({
  src, title, subtitle, artwork, deck: given, peaks, peakOptions, duration = 0, layout = "full", chapters, markers, onMarkerMove, onMarkerAdd,
  sectionable = false, onSectionChange, actions, onEnded, className, style,
}: AudioPlayerProps) {
  const words = useMediaWords();
  const own = useMediaDeck();
  const deck = given ?? own;
  const state = useDeckState(deck);
  useDeckSource(deck, src);
  const drawn = usePeaks(peaks === "auto" ? src : undefined, peakOptions);
  const [selection, setSelection] = useState<Span | null>(null);
  const compact = layout === "compact";
  const levels = peaks === "auto" ? drawn.peaks : peaks;
  const broken = state.problem !== null && state.problem !== "blocked";
  const disabled = !src || broken;
  const looping = state.section !== null;

  // 换了文件，旧的选段没有意义
  useEffect(() => setSelection(null), [src]);

  const select = (section: Span | null) => {
    setSelection(section);
    onSectionChange?.(section);
    // 正在循环时，拖动边界立刻生效
    if (!section || looping) deck.setSection(section);
  };

  const track = levels ? (
    <Waveform peaks={levels} deck={deck} duration={duration} disabled={disabled} height={compact ? 30 : 76} markers={compact ? undefined : markers}
      onMarkerMove={onMarkerMove} selection={selection} onSelectionChange={sectionable && !compact ? select : undefined} maxZoom={compact ? 1 : undefined}
      label={`${title}，${words.progress}`} />
  ) : peaks === "auto" && drawn.status === "loading" ? (
    <div className="du-media-audio-drawing" role="status" aria-label={words.loading} style={{ height: compact ? 30 : 76 }} />
  ) : (
    <SeekBar deck={deck} duration={duration} disabled={disabled} chapters={chapters} markers={markers} label={`${title}，${words.progress}`} />
  );
  const waiting = state.waiting ? words.buffering : !src ? words.playerPending : null;

  return (
    <div className={cx("du-media-audio", className)} style={style} data-layout={layout} role="group" aria-label={title}
      onKeyDown={(event) => src && handleDeckKey(event, deck, { onMarker: onMarkerAdd && (() => onMarkerAdd(deck.time())) })}>
      <audio ref={deck.attach} src={src} preload="metadata" onEnded={onEnded} />
      {compact ? (
        <div className="du-media-audio-row">
          <PlayButton deck={deck} disabled={disabled} />
          <div className="du-media-audio-track">{track}</div>
          <TimeReadout deck={deck} duration={duration} show="left" />
          <RateMenu deck={deck} size="sm" disabled={disabled} />
          {actions}
        </div>
      ) : (
        <>
          <header>
            <span className="du-media-audio-art" aria-hidden="true">{artwork ? <img src={artwork} alt="" draggable={false} /> : <Icon name="music" size="xl" />}</span>
            <div>
              <h3>{title}</h3>
              <p aria-live="polite">{waiting ?? subtitle}</p>
            </div>
            {actions && <div className="du-media-audio-acts">{actions}</div>}
          </header>
          <div className="du-media-audio-track">{track}</div>
          {peaks === "auto" && (drawn.status === "failed" || drawn.status === "large") && !broken && (
            <p className="du-media-hint">{drawn.status === "large" ? words.waveformLarge : words.waveformFailed}</p>
          )}
          {selection && (
            <div className="du-media-section">
              <span>{words.section}</span>
              <time>{formatTime(selection.start, { digits: 1 })} – {formatTime(selection.end, { digits: 1 })}</time>
              <Button size="sm" variant="ghost" icon="repeat" aria-pressed={looping} tone={looping ? "accent" : undefined} onClick={() => {
                if (looping) return deck.setSection(null);
                deck.setSection(selection);
                deck.seek(selection.start);
                deck.play();
              }}>{words.sectionPlay}</Button>
              <IconButton size="sm" icon="close" label={words.sectionClear} onClick={() => select(null)} />
            </div>
          )}
          <div className="du-media-audio-row">
            <TimeReadout deck={deck} duration={duration} />
            <span className="du-media-audio-main">
              <SkipButton deck={deck} seconds={-10} disabled={disabled} />
              <PlayButton deck={deck} size="lg" disabled={disabled} />
              <SkipButton deck={deck} seconds={10} disabled={disabled} />
            </span>
            <span className="du-media-audio-side">
              {onMarkerAdd && <IconButton icon="flag" label={words.markerAdd} shortcut="N" disabled={disabled} onClick={() => onMarkerAdd(deck.time())} />}
              <IconButton icon="repeat" label={words.repeat} pressed={state.repeat} tone={state.repeat ? "accent" : undefined} disabled={disabled} onClick={() => deck.setRepeat(!state.repeat)} />
              <RateMenu deck={deck} disabled={disabled} />
              <VolumeControl deck={deck} disabled={disabled} />
            </span>
          </div>
        </>
      )}
      <DeckTrouble deck={deck} />
    </div>
  );
}
