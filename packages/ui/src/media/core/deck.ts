import { useEffect, useState, useSyncExternalStore } from "react";
import { clamp } from "./geometry.ts";
import type { Span } from "./types.ts";

/** blocked：浏览器要求先有一次点击；其余三种对应网络、解码和格式。 */
export type DeckProblem = "blocked" | "network" | "decode" | "unsupported";

export interface DeckState {
  playing: boolean;
  /** 想播但数据没到。 */
  waiting: boolean;
  ended: boolean;
  /** 已经知道总长，可以跳转。 */
  ready: boolean;
  /** 秒；还不知道时是 0。 */
  duration: number;
  /** 没有尽头的直播流，不能跳转。 */
  live: boolean;
  buffered: readonly Span[];
  volume: number;
  muted: boolean;
  rate: number;
  repeat: boolean;
  /** 只在这一段里循环。 */
  section: Span | null;
  /** 文件里确实有画面。 */
  pictured: boolean;
  error: DeckProblem | null;
}

/**
 * 一台播放机。它接住一个 audio 或 video 元素，把状态分成两路：
 * 不常变的（state）和每帧都变的（time）。只读时间的小部件每帧更新，播放器整体不必跟着重画。
 * 同一台可以同时交给播放器、波形、字幕稿和标记列表，它们自然同步。
 */
export interface MediaDeck {
  /** 直接当 ref 交给 audio 或 video。 */
  attach: (element: HTMLMediaElement | null) => (() => void) | undefined;
  element: () => HTMLMediaElement | null;
  state: () => DeckState;
  time: () => number;
  subscribe: (listener: () => void) => () => void;
  subscribeTime: (listener: () => void) => () => void;
  play: () => void;
  pause: () => void;
  toggle: () => void;
  /** 跳到某一秒。总长还没读到时先记下，读到后补上。 */
  seek: (time: number) => void;
  skip: (seconds: number) => void;
  setVolume: (volume: number) => void;
  setMuted: (muted: boolean) => void;
  setRate: (rate: number) => void;
  setRepeat: (repeat: boolean) => void;
  setSection: (section: Span | null) => void;
  /** 重新读取，保住当前位置。 */
  retry: () => void;
}

export interface DeckOptions {
  volume?: number;
  muted?: boolean;
  rate?: number;
  repeat?: boolean;
  /** 开始播放时让别的播放机停下。默认是。 */
  exclusive?: boolean;
}

const events = [
  "loadstart", "loadedmetadata", "loadeddata", "durationchange", "canplay", "canplaythrough", "play", "playing", "pause",
  "waiting", "seeking", "seeked", "ended", "progress", "timeupdate", "volumechange", "ratechange", "resize", "error", "emptied",
] as const;

const problems: Record<number, DeckProblem | undefined> = { 2: "network", 3: "decode", 4: "unsupported" };

let sounding: Deck | null = null;

const sameSpans = (a: readonly Span[], b: readonly Span[]) =>
  a.length === b.length && a.every((span, index) => span.start === b[index].start && span.end === b[index].end);

class Deck implements MediaDeck {
  #element: HTMLMediaElement | null = null;
  #state: DeckState;
  #time = 0;
  #pending: number | null = null;
  #source = "";
  #blocked = false;
  #frame = 0;
  #exclusive: boolean;
  #listeners = new Set<() => void>();
  #clocks = new Set<() => void>();

  constructor({ volume = 1, muted = false, rate = 1, repeat = false, exclusive = true }: DeckOptions = {}) {
    this.#exclusive = exclusive;
    this.#state = {
      playing: false, waiting: false, ended: false, ready: false, duration: 0, live: false, buffered: [],
      volume: clamp(volume, 0, 1), muted, rate, repeat, section: null, pictured: false, error: null,
    };
  }

  attach = (element: HTMLMediaElement | null) => {
    if (!element) return undefined;
    this.#element = element;
    const { volume, muted, rate } = this.#state;
    element.volume = volume;
    element.muted = muted;
    // 换片源时浏览器会把速度退回默认值，所以默认值也要改
    element.defaultPlaybackRate = rate;
    element.playbackRate = rate;
    this.#applyRepeat();
    for (const name of events) element.addEventListener(name, this.#read);
    this.#read();
    return () => {
      for (const name of events) element.removeEventListener(name, this.#read);
      cancelAnimationFrame(this.#frame);
      this.#frame = 0;
      this.#element = null;
      if (sounding === this) sounding = null;
      this.#update({ playing: false, waiting: false });
    };
  };

  element = () => this.#element;
  state = () => this.#state;
  time = () => this.#time;

  subscribe = (listener: () => void) => {
    this.#listeners.add(listener);
    return () => void this.#listeners.delete(listener);
  };

  subscribeTime = (listener: () => void) => {
    this.#clocks.add(listener);
    return () => void this.#clocks.delete(listener);
  };

  play = () => {
    const element = this.#element;
    if (!element) return;
    const { section } = this.#state;
    if (section && (this.#time < section.start || this.#time >= section.end - 0.02)) this.seek(section.start);
    element.play().catch((reason: unknown) => {
      // 还没播起来就被暂停或换源，不算出错；格式问题由 error 事件报告
      if (!(reason instanceof DOMException) || reason.name !== "NotAllowedError") return;
      this.#blocked = true;
      this.#read();
    });
  };

  pause = () => this.#element?.pause();
  toggle = () => (this.#element?.paused ?? true ? this.play() : this.pause());

  seek = (time: number) => {
    const { duration, live } = this.#state;
    if (live || !Number.isFinite(time)) return;
    const next = Math.max(0, duration ? Math.min(time, duration) : time);
    const element = this.#element;
    if (element && element.readyState >= HTMLMediaElement.HAVE_METADATA) element.currentTime = next;
    else this.#pending = next;
    this.#tell(next);
  };

  skip = (seconds: number) => this.seek(this.#time + seconds);

  setVolume = (volume: number) => {
    const next = clamp(volume, 0, 1);
    if (this.#element) {
      this.#element.volume = next;
      this.#element.muted = next === 0;
    }
    this.#update({ volume: next, muted: next === 0 });
  };

  setMuted = (muted: boolean) => {
    // 音量拖到零之后再取消静音，得给回一点声音
    const volume = !muted && this.#state.volume === 0 ? 0.5 : this.#state.volume;
    if (this.#element) {
      this.#element.volume = volume;
      this.#element.muted = muted;
    }
    this.#update({ muted, volume });
  };

  setRate = (rate: number) => {
    const next = clamp(rate, 0.25, 4);
    if (this.#element) {
      this.#element.defaultPlaybackRate = next;
      this.#element.playbackRate = next;
    }
    this.#update({ rate: next });
  };

  setRepeat = (repeat: boolean) => {
    this.#update({ repeat });
    this.#applyRepeat();
  };

  setSection = (section: Span | null) => {
    const usable = section && section.end - section.start >= 0.05 ? section : null;
    this.#update({ section: usable });
    this.#applyRepeat();
    if (usable && this.#state.playing && (this.#time < usable.start || this.#time >= usable.end)) this.seek(usable.start);
  };

  retry = () => {
    if (!this.#element) return;
    this.#pending = this.#time || null;
    this.#blocked = false;
    this.#element.load();
  };

  #applyRepeat() {
    if (this.#element) this.#element.loop = this.#state.repeat && !this.#state.section;
  }

  #read = (event?: Event) => {
    const element = this.#element;
    if (!element) return;
    if (event?.type === "loadstart" && element.currentSrc !== this.#source) {
      // 换了片源：旧的循环段和记下的位置都不再有意义
      if (this.#source) {
        this.#pending = null;
        this.#update({ section: null });
        this.#applyRepeat();
      }
      this.#source = element.currentSrc;
    }
    if (event?.type === "loadedmetadata" && this.#pending !== null) {
      element.currentTime = this.#pending;
      this.#pending = null;
    }
    if (event?.type === "play") {
      this.#blocked = false;
      if (this.#exclusive) {
        if (sounding && sounding !== this) sounding.pause();
        sounding = this;
      }
    }
    if (event?.type === "ended" && this.#state.section) {
      element.currentTime = this.#state.section.start;
      this.play();
    }
    const problem = element.error ? problems[element.error.code] ?? null : this.#blocked ? "blocked" : null;
    const playing = !element.paused && !element.ended && !element.error;
    this.#update({
      playing,
      waiting: playing && element.readyState < HTMLMediaElement.HAVE_FUTURE_DATA,
      ended: element.ended,
      ready: element.readyState >= HTMLMediaElement.HAVE_METADATA,
      duration: Number.isFinite(element.duration) ? element.duration : 0,
      live: element.duration === Infinity,
      buffered: Array.from({ length: element.buffered.length }, (_, index) => ({
        start: element.buffered.start(index), end: element.buffered.end(index),
      })),
      volume: element.volume,
      muted: element.muted,
      rate: element.playbackRate,
      pictured: element instanceof HTMLVideoElement && element.videoWidth > 0,
      error: problem,
    });
    this.#clock();
    if (playing && !this.#frame) this.#frame = requestAnimationFrame(this.#tick);
  };

  #tick = () => {
    this.#frame = 0;
    this.#clock();
    if (this.#state.playing) this.#frame = requestAnimationFrame(this.#tick);
  };

  /** 后台标签页没有动画帧，timeupdate 也会走到这里，循环段因此照样生效。 */
  #clock() {
    const element = this.#element;
    if (!element) return;
    const { section, playing } = this.#state;
    if (section && playing && !element.seeking && element.currentTime >= section.end) element.currentTime = section.start;
    this.#tell(this.#pending ?? element.currentTime);
  }

  #tell(time: number) {
    if (time === this.#time) return;
    this.#time = time;
    for (const listener of [...this.#clocks]) listener();
  }

  #update(change: Partial<DeckState>) {
    const old = this.#state;
    if (change.buffered && sameSpans(change.buffered, old.buffered)) change.buffered = old.buffered;
    const next = { ...old, ...change };
    if ((Object.keys(next) as (keyof DeckState)[]).every((key) => Object.is(next[key], old[key]))) return;
    this.#state = next;
    for (const listener of [...this.#listeners]) listener();
  }
}

export const createDeck = (options?: DeckOptions): MediaDeck => new Deck(options);

/** 建一台随组件生灭的播放机。选项只在第一次生效，之后用它的方法改。 */
export function useMediaDeck(options?: DeckOptions): MediaDeck {
  const [deck] = useState(() => createDeck(options));
  return deck;
}

export const useDeckState = (deck: MediaDeck): DeckState => useSyncExternalStore(deck.subscribe, deck.state, deck.state);

/** 每帧更新的当前秒数。只在真正画时间的小部件里用。 */
export const useDeckTime = (deck: MediaDeck): number => useSyncExternalStore(deck.subscribeTime, deck.time, deck.time);

/** 从时间算出一个值，值变了才重画，例如“现在第几句”。pick 要返回数字、字符串这类简单值。 */
export function useDeckPick<T extends string | number | boolean | null>(deck: MediaDeck, pick: (time: number) => T): T {
  const read = () => pick(deck.time());
  return useSyncExternalStore(deck.subscribeTime, read, read);
}

/** 地址撤掉后，浏览器仍会留着旧文件继续播，得明说一声才放手。播放器内部用。 */
export function useDeckSource(deck: MediaDeck, src: string | undefined): void {
  useEffect(() => {
    const element = deck.element();
    if (src || !element || element.networkState === HTMLMediaElement.NETWORK_EMPTY) return;
    deck.setSection(null);
    element.load();
  }, [deck, src]);
}

/** 没有接播放机的部件也要有个去处，免得按条件调用 Hook。 */
export const idleDeck = createDeck();

export interface TimelineInput {
  /** 接上播放机后，时间、总长、缓冲和跳转都由它负责，下面几项不必再给。 */
  deck?: MediaDeck;
  time?: number;
  duration?: number;
  playing?: boolean;
  buffered?: readonly Span[];
  onSeek?: (time: number) => void;
}

export interface Timeline {
  time: number;
  duration: number;
  playing: boolean;
  buffered: readonly Span[];
  seek: (time: number) => void;
}

/** 时间轴部件的两种喂法：交一台播放机，或逐项给值。 */
export function useTimeline({ deck, time = 0, duration = 0, playing = false, buffered = [], onSeek }: TimelineInput): Timeline {
  const source = deck ?? idleDeck;
  const state = useDeckState(source);
  const clock = useDeckTime(source);
  if (!deck) return { time, duration, playing, buffered, seek: (next) => onSeek?.(clamp(next, 0, duration)) };
  return {
    time: clock,
    duration: state.duration || duration,
    playing: state.playing,
    buffered: state.buffered,
    seek: (next) => {
      deck.seek(next);
      onSeek?.(next);
    },
  };
}
