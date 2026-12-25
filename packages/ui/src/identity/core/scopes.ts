// 授权范围的选择。选一项会带上它依赖的，去掉一项会带走依赖它的，必需的去不掉。
import type { AccessScope, ScopePreset, ScopeRisk } from "./types.ts";

const byId = (scopes: readonly AccessScope[]) => new Map(scopes.map((scope) => [scope.id, scope]));

/** 按清单的次序排好，补上必需的。清单里没有的原样留在末尾，不悄悄丢掉。 */
export function settleScopes(scopes: readonly AccessScope[], value: readonly string[]): string[] {
  const picked = new Set(value), known = byId(scopes);
  return [...scopes.filter((scope) => scope.required || picked.has(scope.id)).map((scope) => scope.id), ...value.filter((id) => !known.has(id))];
}

export function addScopes(scopes: readonly AccessScope[], value: readonly string[], ids: readonly string[]): string[] {
  const known = byId(scopes), picked = new Set(value);
  /** 依赖里有给不了的，这一项也就给不了。 */
  const reach = (id: string, path: ReadonlySet<string>): string[] | null => {
    if (picked.has(id) || path.has(id)) return [];
    const scope = known.get(id);
    if (!scope || scope.unavailable) return null;
    const found = [id];
    for (const need of scope.requires ?? []) {
      const more = reach(need, new Set([...path, id]));
      if (!more) return null;
      found.push(...more);
    }
    return found;
  };
  for (const id of ids) for (const one of reach(id, new Set()) ?? []) picked.add(one);
  return settleScopes(scopes, [...picked]);
}

export function dropScopes(scopes: readonly AccessScope[], value: readonly string[], ids: readonly string[]): string[] {
  const known = byId(scopes), picked = new Set(value);
  const locked = new Set<string>();
  const lock = (id: string) => { if (locked.has(id)) return; locked.add(id); known.get(id)?.requires?.forEach(lock); };
  for (const scope of scopes) if (scope.required) lock(scope.id);
  const drop = (id: string) => {
    if (!picked.has(id) || locked.has(id)) return;
    picked.delete(id);
    for (const scope of scopes) if (scope.requires?.includes(id)) drop(scope.id);
  };
  ids.forEach(drop);
  return settleScopes(scopes, [...picked]);
}

/** 已选的里面，哪些正需要它。界面用来说明去掉它会连带什么。 */
export const neededBy = (scopes: readonly AccessScope[], value: readonly string[], id: string): AccessScope[] =>
  scopes.filter((scope) => value.includes(scope.id) && scope.requires?.includes(id));

export function compareScopes(before: readonly string[], after: readonly string[]): { added: string[]; removed: string[] } {
  return { added: after.filter((id) => !before.includes(id)), removed: before.filter((id) => !after.includes(id)) };
}

/** 现在的选择正好是哪一档。对不上任何一档就是自选。 */
export function presetOf(presets: readonly ScopePreset[], scopes: readonly AccessScope[], value: readonly string[]): ScopePreset | undefined {
  const now = [...value].sort().join("\n");
  return presets.find((preset) => settleScopes(scopes, preset.scopes).sort().join("\n") === now);
}

const levels: readonly ScopeRisk[] = ["read", "write", "admin"];
/** 选中的里面最重的一级。 */
export function heaviest(scopes: readonly AccessScope[], value: readonly string[]): ScopeRisk {
  return levels[Math.max(0, ...scopes.filter((scope) => value.includes(scope.id)).map((scope) => levels.indexOf(scope.risk ?? "read")))]!;
}
