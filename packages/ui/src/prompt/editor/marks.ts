/** 在列表的一项里换行：接着写下一项。这一项还空着就离开列表。不在列表里返回 undefined。 */
export function continueList(text: string, at: number): { from: number; insert: string } | undefined {
  const line = text.lastIndexOf("\n", at - 1) + 1, head = /^(\s*)(?:([-*+])|(\d+)([.)]))( \[[ xX]\])? /.exec(text.slice(line, at));
  if (!head) return undefined;
  const rest = text.slice(line + head[0].length).split("\n", 1)[0]!;
  if (!rest.trim()) return { from: line, insert: "" };
  const [, indent, bullet, number, dot, box] = head;
  return { from: at, insert: `\n${indent}${bullet ?? `${Number(number) + 1}${dot}`}${box ? " [ ]" : ""} ` };
}
