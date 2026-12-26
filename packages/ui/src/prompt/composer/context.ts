import { createContext, use, useEffect, type RefObject } from "react";
import type { PickOptions } from "../../files/pick.tsx";
import { useLatest } from "../../foundation/hooks.ts";
import type { PromptEditorHandle } from "../editor/PromptEditor.tsx";
import type { ComposerActivity, DraftPoint, DraftReason, PromptAttachment, PromptDraft, PromptMode, PromptQuote, SendHow } from "../types.ts";

export type ComposerVariant = "dock" | "hero" | "inline" | "compact";
export type SendKey = "enter" | "mod+enter";
export type FilesVia = "drop" | "paste" | "pick";

export interface ComposerValue {
  draft: PromptDraft;
  setDraft: (draft: string | PromptDraft, reason?: DraftReason, from?: DraftPoint) => void;
  editor: RefObject<PromptEditorHandle | null>;
  /** 整个外框，@ 面板贴着它。 */
  box: RefObject<HTMLDivElement | null>;
  variant: ComposerVariant;
  disabled: boolean;
  activity: ComposerActivity;
  /** 正在把这份草稿交出去。 */
  sending: boolean;
  attachments: readonly PromptAttachment[];
  quotes: readonly PromptQuote[];
  /** 有没有可以发的东西。 */
  filled: boolean;
  /** 现在不能发的原因，空字符串是可以发。 */
  blocked: string;
  /** 上一次没有成功的原因。 */
  problem: string;
  dismiss: () => void;
  /** 平常按下发送会怎么送。 */
  how: SendHow;
  /** 另一种送法，按住主修饰键回车。 */
  alternate: SendHow;
  /** 不写 how 就用平常的送法。 */
  submit: (how?: SendHow, at?: number) => void;
  stop: (() => void) | undefined;
  escapeStops: boolean;
  sendKey: SendKey;
  /** 已经写了多少字，与上限。 */
  length: number;
  limit: number | undefined;
  mode: PromptMode | undefined;
  setMode: (id: string | null) => void;
  modes: readonly PromptMode[];
  pickFiles: ((options?: PickOptions) => void) | undefined;
  takeFiles: ((files: File[], via: FilesVia) => void) | undefined;
  /** 登记过的快捷键。 */
  keys: RefObject<Map<string, () => void>>;
}

export const ComposerContext = createContext<ComposerValue | undefined>(undefined);

/** 在输入栏里面用；外面返回 undefined，单独摆放的零件照样能用。 */
export const useComposerMaybe = (): ComposerValue | undefined => use(ComposerContext);

export function useComposer(): ComposerValue {
  const value = use(ComposerContext);
  if (!value) throw new Error("useComposer needs a Composer around it");
  return value;
}

/** 编辑器有焦点时的快捷键，写法如 shift+tab、mod+r。最后登记的生效。 */
export function useComposerKey(combo: string, handler: (() => void) | undefined): void {
  const composer = use(ComposerContext);
  const run = useLatest(handler);
  const keys = composer?.keys;
  const active = handler !== undefined;
  useEffect(() => {
    if (!keys || !active) return;
    const map = keys.current;
    const own = () => { run(); };
    map.set(combo, own);
    return () => { if (map.get(combo) === own) map.delete(combo); };
  }, [keys, combo, active, run]);
}
