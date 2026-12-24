import { useEffect, useState } from "react";

/** 一串 0 到 1 的峰值，均匀分布在整段声音上。 */
export type Peaks = ArrayLike<number>;

/** 从采样里取峰值。多声道取最响的一路，再按最响处归一。 */
export function peaksFrom(channels: readonly ArrayLike<number>[], count = 1200): Float32Array {
  const length = channels[0]?.length ?? 0;
  const peaks = new Float32Array(Math.max(1, Math.min(count, Math.max(1, length))));
  let loudest = 0;
  for (let index = 0; index < peaks.length; index += 1) {
    const from = Math.floor(index * length / peaks.length);
    const to = Math.max(from + 1, Math.floor((index + 1) * length / peaks.length));
    let peak = 0;
    for (const channel of channels) {
      for (let at = from; at < to && at < length; at += 1) {
        const level = Math.abs(channel[at]);
        if (level > peak) peak = level;
      }
    }
    peaks[index] = peak;
    if (peak > loudest) loudest = peak;
  }
  if (loudest > 0) for (let index = 0; index < peaks.length; index += 1) peaks[index] /= loudest;
  return peaks;
}

/** 换成 count 根柱子：变少时取段内最高，变多时在两点之间连起来。 */
export function resample(peaks: Peaks, count: number): number[] {
  const length = peaks.length;
  if (!length || count <= 0) return [];
  return Array.from({ length: count }, (_, index) => {
    if (count >= length) {
      const at = count === 1 ? 0 : index * (length - 1) / (count - 1);
      const left = Math.floor(at);
      const right = Math.min(length - 1, left + 1);
      return peaks[left] + (peaks[right] - peaks[left]) * (at - left);
    }
    const to = Math.max(Math.floor(index * length / count) + 1, Math.floor((index + 1) * length / count));
    let peak = 0;
    for (let at = Math.floor(index * length / count); at < to; at += 1) if (peaks[at] > peak) peak = peaks[at];
    return peak;
  });
}

/** 解码一段音频并取峰值。全在本机完成，也不需要先有用户点击。 */
export async function decodePeaks(data: ArrayBuffer, count = 1200): Promise<{ peaks: Float32Array; duration: number }> {
  const audio = await new OfflineAudioContext(1, 1, 44100).decodeAudioData(data);
  const channels = Array.from({ length: audio.numberOfChannels }, (_, index) => audio.getChannelData(index));
  return { peaks: peaksFrom(channels, count), duration: audio.duration };
}

export type PeaksStatus = "idle" | "loading" | "ready" | "failed" | "large";

export interface UsePeaksOptions {
  count?: number;
  /** 超过这么多字节就不解码，状态是 large。解码后的声音比文件大十倍以上。默认 60 MiB。 */
  limit?: number;
}

export interface PeaksResult {
  status: PeaksStatus;
  peaks?: Float32Array;
  duration?: number;
}

/** 读取地址并算出波形。src 为空时不动；换地址或卸载时取消前一次。 */
export function usePeaks(src: string | undefined, { count = 1200, limit = 60 * 1024 * 1024 }: UsePeaksOptions = {}): PeaksResult {
  const [found, setFound] = useState<PeaksResult & { src?: string; count?: number; limit?: number }>({ status: "idle" });
  useEffect(() => {
    if (!src) return;
    const stop = new AbortController();
    const settle = (result: PeaksResult) => {
      if (!stop.signal.aborted) setFound({ ...result, src, count, limit });
    };
    void (async () => {
      try {
        const response = await fetch(src, { signal: stop.signal });
        if (!response.ok) throw new Error(`HTTP ${response.status}`);
        // 有的来源不报大小，读完再看一次；解码才是最占内存的一步
        const announced = Number(response.headers.get("content-length") ?? 0);
        const data = announced > limit ? undefined : await response.arrayBuffer();
        if (!data || data.byteLength > limit) {
          settle({ status: "large" });
          stop.abort();
          return;
        }
        settle({ status: "ready", ...await decodePeaks(data, count) });
      } catch {
        settle({ status: "failed" });
      }
    })();
    return () => stop.abort();
  }, [src, count, limit]);
  if (!src) return { status: "idle" };
  return found.src === src && found.count === count && found.limit === limit ? found : { status: "loading" };
}
