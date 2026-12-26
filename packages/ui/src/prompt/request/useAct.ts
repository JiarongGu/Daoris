import { useActing } from "../../foundation/act.ts";
import { usePromptWords } from "../words.tsx";

/** 按下去的事还没有结果时占住，失败就在原处说。 */
export function useAct(): { pending: string; error: string; run: (id: string, act: () => unknown) => void } {
  const { busy, error, run } = useActing(usePromptWords().failed);
  return { pending: busy ?? "", error: error ?? "", run: (id, act) => { void run(id, act); } };
}
