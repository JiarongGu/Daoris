export interface Clock {
  now(): number
  /** Rings once, no later than soon after `at`, and possibly before. Returns what cancels it. */
  wake(at: number, ring: () => void): () => void
}

const LONGEST_TIMEOUT = 2 ** 31 - 1

export const systemClock: Clock = {
  now: Date.now,
  wake(at, ring) {
    const timer = setTimeout(ring, Math.min(Math.max(at - Date.now(), 0), LONGEST_TIMEOUT)).unref()
    return () => clearTimeout(timer)
  },
}
