/// The first name in a row of them that nothing here has yet. It is taken from then on.
export function free(taken: Set<string>, named: (number: number) => string) {
  let number = 1;
  while (taken.has(named(number))) number++;
  taken.add(named(number));
  return named(number);
}

/// A file's own name, and with a number before its ending from the second on: 报告.docx, 报告 (2).docx.
export const numbered = (name: string) => (number: number) => number === 1 ? name : name.replace(/(?<=.)(?=(\.tar)?\.[^.]+$)|$/, ` (${number})`);
