/// A small word on a coloured ground; `tone` is one of the state tones (`idle`, `working`, `waiting`, `needs`, `done`, `failed`, `off`) or `count`.
export function Badge({ words, tone }: { words: string; tone: string }) {
  return <span className={`badge ${tone}`}>{words}</span>;
}
