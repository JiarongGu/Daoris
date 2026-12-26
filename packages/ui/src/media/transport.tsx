import type { RootProps } from "../foundation/utils.ts";
import { MenuButton } from "../navigation/overlay/MenuButton.tsx";
import type { KeyboardEvent } from "react";
import { Button, IconButton, type ButtonSize, type ButtonVariant } from "../foundation/button.tsx";
import { Range } from "./controls.tsx";
import { useDeckPick, useDeckState, type MediaDeck } from "./core/deck.ts";
import { cx, isPressable, isTyping } from "./core/hooks.ts";
import { SkipIcon } from "./core/icons.tsx";
import { formatTime } from "./core/time.ts";
import { useMediaWords } from "./core/words.tsx";
import "./styles/base.css";
import "./styles/transport.css";
import "./styles/video.css";

/* 播放器的零件，也可以单独拿去拼自己的播放器。每一件只订阅自己用到的状态。 */

export interface DeckPartProps {
  deck: MediaDeck;
  size?: ButtonSize;
  disabled?: boolean;
}

export function PlayButton({ deck, size = "md", disabled, variant = "solid", className, style, ref }: DeckPartProps & { variant?: ButtonVariant } & RootProps<HTMLButtonElement>) {
  const words = useMediaWords();
  const { playing, ended } = useDeckState(deck);
  const label = playing ? words.pause : ended ? words.replay : words.play;
  return <IconButton className={className} style={style} ref={ref} round size={size} variant={variant} icon={playing ? "pause" : ended ? "rotateLeft" : "play"} label={label} shortcut="K" disabled={disabled} onClick={deck.toggle} />;
}

export interface SkipButtonProps extends DeckPartProps, RootProps<HTMLButtonElement> {
  /** 负数是后退。 */
  seconds: number;
}

export function SkipButton({ deck, seconds, size = "md", disabled, className, style, ref }: SkipButtonProps) {
  const words = useMediaWords();
  const { ready, live } = useDeckState(deck);
  const back = seconds < 0;
  return (
    <IconButton style={style} ref={ref} size={size} icon={<SkipIcon seconds={seconds} size={size === "sm" ? 18 : 21} />} label={back ? words.back(-seconds) : words.forward(seconds)}
      shortcut={Math.abs(seconds) === 10 ? (back ? "J" : "L") : undefined} className={cx("du-media-skip", className)} disabled={disabled || !ready || live} onClick={() => deck.skip(seconds)} />
  );
}

/** 静音按钮和音量滑块。窄的时候滑块收起，只留按钮。 */
export function VolumeControl({ deck, size = "md", disabled, className, style, ref }: DeckPartProps & RootProps<HTMLSpanElement>) {
  const words = useMediaWords();
  const { volume, muted } = useDeckState(deck);
  const level = muted ? 0 : volume;
  return (
    <span style={style} ref={ref} className={cx("du-media-volume", className)}>
      <IconButton size={size} icon={level === 0 ? "speakerOff" : level < 0.5 ? "speakerLow" : "speaker"} label={muted ? words.unmute : words.mute} shortcut="M" disabled={disabled} onClick={() => deck.setMuted(!muted)} />
      <Range label={words.volume} value={level} text={`${Math.round(level * 100)}%`} disabled={disabled} onChange={deck.setVolume} />
    </span>
  );
}

export const defaultRates: readonly number[] = [0.5, 0.75, 1, 1.25, 1.5, 2];

export function RateMenu({ deck, size = "md", disabled, rates = defaultRates, className, style, ref }: DeckPartProps & { rates?: readonly number[] } & RootProps<HTMLButtonElement>) {
  const words = useMediaWords();
  const { rate } = useDeckState(deck);
  return (
    <MenuButton style={style} ref={ref} className={className} label={words.rate} size={size} variant="ghost" end={false} side="top" align="center" disabled={disabled} tone={rate === 1 ? undefined : "accent"} entries={[{
      type: "choice",
      id: "rate",
      label: words.rate,
      value: String(rate),
      options: rates.map((value) => ({ value: String(value), label: value === 1 ? `1×　${words.rateNormal}` : `${value}×` })),
      onChange: (value) => deck.setRate(Number(value)),
    }]}>
      {`${rate}×`}
    </MenuButton>
  );
}

export interface TimeReadoutProps extends RootProps<HTMLSpanElement> {
  deck: MediaDeck;
  /** 文件还没读到总长时先用这个。 */
  duration?: number;
  /** both：已播和总长；left：还剩多少。 */
  show?: "both" | "left";
}

/** 时间读数，每秒更新一次。数字等宽，走动时不抖。 */
export function TimeReadout({ deck, duration = 0, show = "both", className, style, ref }: TimeReadoutProps) {
  const words = useMediaWords();
  const state = useDeckState(deck);
  const second = useDeckPick(deck, Math.floor);
  const total = state.duration || duration;
  const hours = total >= 3600;
  if (state.live) return <span style={style} ref={ref} className={cx("du-media-readout", className)} data-live="">{words.live}</span>;
  if (show === "left") {
    // 剩余向上取整，最后一秒不显示成 0
    return <span style={style} ref={ref} className={cx("du-media-readout", className)}>{second ? "−" : ""}{formatTime(second ? Math.ceil(total - second) : total, { hours })}</span>;
  }
  return <span style={style} ref={ref} className={cx("du-media-readout", className)}><span>{formatTime(second, { hours })}</span><span aria-hidden="true">/</span><span>{formatTime(total, { hours })}</span></span>;
}

export interface DeckKeyActions {
  onFullscreen?: () => void;
  onCaptions?: () => void;
  onMarker?: () => void;
}

/** 播放器的单键快捷键：空格和 K 播放，J、L 跳十秒，M 静音，上下调音量，逗号句号调速，F 全屏，C 字幕，N 标记。 */
export function handleDeckKey(event: KeyboardEvent, deck: MediaDeck, { onFullscreen, onCaptions, onMarker }: DeckKeyActions = {}): void {
  if (event.defaultPrevented || event.ctrlKey || event.metaKey || event.altKey || isTyping(event.target)) return;
  const { volume, muted, rate } = deck.state();
  const slower = defaultRates.findLast((value) => value < rate);
  const faster = defaultRates.find((value) => value > rate);
  const ranged = event.target instanceof HTMLInputElement;
  switch (event.key) {
    case " ":
      if (isPressable(event.target)) return;
      deck.toggle();
      break;
    case "k": case "K": deck.toggle(); break;
    case "j": case "J": deck.skip(-10); break;
    case "l": case "L": deck.skip(10); break;
    case "m": case "M": deck.setMuted(!muted); break;
    case "ArrowUp": case "ArrowDown":
      if (ranged) return;
      deck.setVolume((muted ? 0 : volume) + (event.key === "ArrowUp" ? 0.05 : -0.05));
      break;
    case "ArrowLeft": case "ArrowRight":
      if (ranged) return;
      deck.skip(event.key === "ArrowLeft" ? -5 : 5);
      break;
    case "<": case ",": if (slower) deck.setRate(slower); break;
    case ">": case ".": if (faster) deck.setRate(faster); break;
    case "f": case "F": if (!onFullscreen) return; onFullscreen(); break;
    case "c": case "C": if (!onCaptions) return; onCaptions(); break;
    case "n": case "N": if (!onMarker) return; onMarker(); break;
    default: return;
  }
  event.preventDefault();
}

/** 播放出错时的一句话和重试。 */
export function DeckTrouble({ deck, className }: { deck: MediaDeck; className?: string }) {
  const words = useMediaWords();
  const { error } = useDeckState(deck);
  if (!error) return null;
  return (
    <div className={cx("du-media-deck-trouble", className)} role="alert">
      <span>{words.playerProblem[error]}</span>
      {error === "blocked"
        ? <Button size="sm" onClick={deck.play}>{words.play}</Button>
        : <Button size="sm" onClick={deck.retry}>{words.retry}</Button>}
    </div>
  );
}
