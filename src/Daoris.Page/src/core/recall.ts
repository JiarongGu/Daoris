import { useEffect, useRef, useState } from "react";
import type { FoundIn, Refusal } from "../gen/views.ts";
import { unavailable } from "./press.ts";
import type { Store } from "./store.ts";

/// What a search through everything on record has found so far. `next` is where it goes on, `left` how many older conversations wait there.
export type Recall = {
  words: string; project?: string; places: FoundIn[]; left: number; next?: number; reading: boolean; refusal?: Refusal;
};

const enough = 20;

// One Latin letter is in every line. One Han character is already a word.
const searchable = (words: string) => words.length > 1 || /\p{Script=Han}/u.test(words);

/// Searches what was said and done in every task and conversation, the newest first, a page at a time until there is enough to show. Typing on
/// asks again as soon as the page being read is back, and only for the last words typed, so the record never has two searches at once.
export function useRecall(store: Store, typed: string, project?: string): { found?: Recall; more: () => void } {
  const [result, show] = useState<Recall>();
  const turn = useRef(0);
  const queue = useRef(Promise.resolve());
  const words = typed.trim();
  function read(from: Recall) {
    const mine = ++turn.current, goal = from.places.length + enough;
    show({ ...from, reading: true, refusal: undefined });
    queue.current = queue.current.then(async () => {
      let found: Recall = { ...from, refusal: undefined };
      while (mine === turn.current) {
        const { recalled, refusal } = await store.actions.query("sessions", 0, "find",
          { text: found.words, project: found.project, before: found.next });
        if (mine !== turn.current) return;
        found = recalled ? { ...found, places: [...found.places, ...recalled.places], left: recalled.left, next: recalled.next }
          : { ...found, refusal: refusal ?? unavailable };
        const reading = !!recalled && found.next !== undefined && found.places.length < goal;
        show({ ...found, reading });
        if (!reading) return;
      }
    });
  }
  useEffect(() => {
    if (searchable(words)) read({ words, project, places: [], left: 0, reading: true });
    else show(undefined);
    return () => { turn.current++; };
  }, [store, words, project]);
  const found = result?.words === words && result.project === project ? result : undefined;
  return { found, more: () => { if (found) read(found); } };
}
