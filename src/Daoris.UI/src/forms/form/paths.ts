/** 用“owner.email”“items.0.name”这样的路径指到表单里的一格，类型跟着走。 */
type Leaf = string | number | boolean | bigint | symbol | null | undefined | Date | Blob | ((...args: never[]) => unknown);
type Depth = [never, 0, 1, 2, 3, 4];

export type Path<T, D extends number = 4, At extends string = `${number}`> = [D] extends [never]
  ? never
  : T extends Leaf
    ? never
    : T extends readonly (infer Item)[]
      ? At | `${At}.${Path<Item, Depth[D], At>}`
      : { [K in keyof T & string]: K | `${K}.${Path<NonNullable<T[K]>, Depth[D], At>}` }[keyof T & string];

/** 规则表里的路径，列表的每一项可以用 * 代表：“members.*.name”。 */
export type RulePath<T> = Path<T, 4, `${number}` | "*">;

export type PathValue<T, P extends string> = P extends `${infer Head}.${infer Rest}`
  ? Head extends keyof T
    ? PathValue<NonNullable<T[Head]>, Rest>
    : T extends readonly (infer Item)[]
      ? PathValue<NonNullable<Item>, Rest>
      : never
  : P extends keyof T
    ? T[P]
    : T extends readonly (infer Item)[]
      ? Item
      : never;

export function readPath(root: unknown, path: string): unknown {
  let now: unknown = root;
  for (const key of path.split(".")) {
    if (now === null || typeof now !== "object") return undefined;
    now = (now as Record<string, unknown>)[key];
  }
  return now;
}

/** 只复制路上经过的那几层，其余保持原样，没变的部分身份不变。 */
export function writePath<T>(root: T, path: string, value: unknown): T {
  const [key, ...rest] = path.split(".") as [string, ...string[]];
  const list = Array.isArray(root);
  const now = (root ?? (/^\d+$/.test(key) ? [] : {})) as Record<string, unknown>;
  const next = rest.length ? writePath(now[key], rest.join("."), value) : value;
  if (Object.is(now[key], next) && key in now) return root;
  const copy = (list || Array.isArray(now) ? (now as unknown as unknown[]).slice() : { ...now }) as Record<string, unknown>;
  copy[key] = next;
  return copy as T;
}

export function within(path: string, parent: string): boolean {
  return path === parent || path.startsWith(`${parent}.`);
}
