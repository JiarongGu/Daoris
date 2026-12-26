import type { SessionLink } from "../types.ts";

/** 宿主读一个外面来的地址，读不懂时是哪一种不对。 */
export type LinkFault = "empty" | "malformed" | "scheme" | "target" | "long";

export type LinkReading =
  | { ok: true; scheme: string; link: SessionLink }
  | { ok: false; fault: LinkFault };
