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
