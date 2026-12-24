/* 提示词里的空格：{{名称}}、{{名称=默认}}、{{名称:甲|乙}}。同名的只填一次。 */
export interface TemplateBlank { name: string; preset: string; options: readonly string[] }
export type TemplatePart = string | { blank: string };
export interface ParsedTemplate { parts: readonly TemplatePart[]; blanks: readonly TemplateBlank[] }

export function parseTemplate(body: string): ParsedTemplate {
  const parts: TemplatePart[] = [];
  const blanks = new Map<string, TemplateBlank>();
  let at = 0;
  for (const found of body.matchAll(/\{\{([^{}\n]+)\}\}/g)) {
    const inside = found[1]!;
    const cut = /[=:：]/.exec(inside);
    const name = (cut ? inside.slice(0, cut.index) : inside).trim();
    if (!name) continue;
    const rest = cut ? inside.slice(cut.index + 1).trim() : "";
    if (found.index > at) parts.push(body.slice(at, found.index));
    parts.push({ blank: name });
    at = found.index + found[0].length;
    const known = blanks.get(name);
    const options = cut && cut[0] !== "=" ? rest.split("|").map(option => option.trim()).filter(Boolean) : [];
    if (!known || (!known.preset && !known.options.length)) blanks.set(name, { name, preset: cut?.[0] === "=" ? rest : options[0] ?? "", options });
  }
  if (at < body.length) parts.push(body.slice(at));
  return { parts, blanks: [...blanks.values()] };
}

/** 没填的留着名字，交出去的人看得出哪里还空着。 */
export const fillTemplate = (template: ParsedTemplate, values: Readonly<Record<string, string>>): string =>
  template.parts.map(part => typeof part === "string" ? part : values[part.blank]?.trim() || `〔${part.blank}〕`).join("");
