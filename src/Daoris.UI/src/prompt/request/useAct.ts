import { useActing } from "../../foundation/act.ts";
import { usePromptWords } from "../words.tsx";

/** 按下去的事还没有结果时占住，失败就在原处说。 */
export function useAct(): { pending: string; problem: string; run: (id: string, act: () => unknown) => void } {
  const { busy, problem, run } = useActing(usePromptWords().failed);
  return { pending: busy ?? "", problem: problem ?? "", run: (id, act) => { void run(id, act); } };
}
