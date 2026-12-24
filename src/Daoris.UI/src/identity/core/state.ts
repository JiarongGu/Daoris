// 连接处境的记号、轻重和下一步。别处要画同样的处境时从这里取，说法就不会各写各的。
import type { IconName } from "../../foundation/icon.tsx";
import type { LinkState, Tone } from "./types.ts";

export const linkLook: Record<LinkState, { icon: IconName; tone: Tone; moving?: boolean }> = {
  unchecked: { icon: "circleDashed", tone: "neutral" },
  "signed-out": { icon: "logout", tone: "neutral" },
  "signing-in": { icon: "refresh", tone: "accent", moving: true },
  ready: { icon: "success", tone: "success" },
  renewing: { icon: "refresh", tone: "accent", moving: true },
  expiring: { icon: "clock", tone: "warning" },
  expired: { icon: "lock", tone: "danger" },
  revoked: { icon: "ban", tone: "danger" },
  partial: { icon: "circleHalf", tone: "warning" },
  limited: { icon: "circlePause", tone: "warning" },
  unreachable: { icon: "cloud", tone: "warning" },
  failed: { icon: "failure", tone: "danger" },
  off: { icon: "minus", tone: "neutral" },
};

/** 接下来该做什么。null 是不用做：好好的，或者等一等自己会好。 */
export type NextStep = "sign-in" | "reconnect" | "grant" | "check" | "enable";

export function nextStep(state: LinkState): NextStep | null {
  switch (state) {
    case "signed-out": return "sign-in";
    case "expired": case "revoked": case "expiring": return "reconnect";
    case "partial": return "grant";
    case "unchecked": case "unreachable": case "failed": return "check";
    case "off": return "enable";
    default: return null;
  }
}

/** 现在能不能拿来干活。 */
export const usable = (state: LinkState): boolean => state === "ready" || state === "expiring" || state === "renewing" || state === "partial";

/** 只有人能解决的，越靠前越急。没列的都不必打扰人。 */
const urgent: readonly LinkState[] = ["revoked", "expired", "failed", "partial", "expiring"];
export const needsPerson = (state: LinkState): boolean => urgent.includes(state);

/** 要紧的在前：先看有多少工作在等，再看处境。次序相同的保持原样。 */
export function byUrgency<T extends { state: LinkState; waiting?: number }>(links: readonly T[]): T[] {
  const rank = (state: LinkState) => { const at = urgent.indexOf(state); return at < 0 ? urgent.length : at; };
  return [...links].sort((a, b) => (b.waiting ?? 0) - (a.waiting ?? 0) || rank(a.state) - rank(b.state));
}
