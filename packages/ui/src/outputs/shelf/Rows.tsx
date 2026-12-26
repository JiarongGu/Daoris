/*
  清单里的行，和不带标题、卡片、查找的一小段清单。`Shelf` 的每一组用它，别的窄栏里要列几样东西时也用它，所以同一样东西在哪里都是同一行。
  不需要 OutputsProvider，也不认识会话。每一行说什么、按下去做什么都由使用者给。
*/
import { ChangeCount } from "../../foundation/ChangeCount.tsx";
import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Fragment, useMemo, type ReactNode } from "react";
import { formatBytes, type Moment } from "../../foundation/format.ts";
import { Icon, type IconName } from "../../foundation/Icon.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { useWords as useSharedWords } from "../../foundation/words.tsx";
import { Few, type FewProps } from "../parts/Few.tsx";
import { Line } from "../parts/Line.tsx";
import { fileIcon } from "../parts/Mark.tsx";
import { FileName } from "../parts/FileName.tsx";
import { useWords } from "../words.ts";
import { ShelfActs, ShelfTold, useShelfActs, type ShelfActList } from "./Acts.tsx";
import { openApart, sourceBeside, tellApart, whereFrom } from "./names.ts";
import type { ShelfPeekSource } from "./PeekView.tsx";
import "../styles/parts.css";
import "../styles/shelf.css";

export interface ShelfItem {
  id: string;
  name: string;
  /** 不给就按名字的扩展名认。 */
  icon?: IconName;
  /** 在哪个文件夹。跟在名字后面；清单里还有同名的，就露出分得清的那一截，不先让位。 */
  place?: string | undefined;
  /** 从哪里交来的，例如另一个项目。写在 place 前面，同名的几件先靠它分清，按它也找得到。 */
  from?: string | undefined;
  /** 跟着上一件来的，缩进一级排在它下面，从哪里来由上一件说。找东西时各自独立，不缩进。 */
  under?: boolean | undefined;
  /** 再后面的一句：写过几次、第几轮。地方不够时先收它。 */
  description?: string | undefined;
  /** 它自己说的话，给全文。平时露出开头一行，找东西时也在里面找，露出对上的那一行。 */
  says?: string | undefined;
  /** 它已经不是该用的那一份，一句原因。写在最前面，窄了也看得见。 */
  outdated?: string | undefined;
  /** 有话要紧，例如没有保存下来。代替 place 和 detail。 */
  trouble?: string | undefined;
  /** 同一样东西的另一面，例如这次的改动。给了行数就写 `+12 −3`，没有才写 label。 */
  mark?: {
    label: string; /** 完整的说法，读屏和悬停用。 */ title: string; added?: number | undefined; removed?: number | undefined;
    /** 按它打开的不是名字那一面。不给就只是写着，这一行本身已经通到那里。 */
    onOpen?: (() => void) | undefined;
  } | false | undefined;
  /** 右边一小句，例如第几版。 */
  note?: string | undefined;
  /** 有多大。没有时间的写在行尾，有时间的写在说明里，把行尾让给时间。 */
  bytes?: number | undefined;
  at?: Moment | undefined;
  /** 名字和说明写不下时悬停看到的全文，一般是完整路径。 */
  title?: string | undefined;
  actions?: ShelfActList;
  /** 打开之前能先看到的开头。每组最前面有得看的几件会做成卡片；只在光看名字认不出时给。 */
  peek?: ShelfPeekSource | undefined;
  onOpen: () => void;
}

function Mark({ mark: { label, title, added = 0, removed = 0, onOpen } }: { mark: Exclude<ShelfItem["mark"], false | undefined> }) {
  const words = useWords(), counted = added + removed > 0, full = counted ? `${title} · ${words.changes(added, removed)}` : title;
  const told = counted ? <ChangeCount added={added} removed={removed} /> : label;
  return onOpen ? <button type="button" className="du-outputs-count du-outputs-shelf-mark" aria-label={full} title={full} onClick={onOpen}>{told}</button>
    : <span className="du-outputs-count du-outputs-shelf-mark">{told}</span>;
}

export function Row({ item, apart, opens, current, last, query = "", lead }: { item: ShelfItem; /** 同名的几件里，靠这一截文件夹分清。 */ apart?: string | undefined; /** 开头和别的一样时，从哪里露起。 */ opens?: string | undefined; current: boolean; /** 刚读过的那一件。 */ last?: boolean; query?: string; /** 排在最前，有得看就画成卡片。 */ lead?: boolean }) {
  const { id, name, icon, place, from, under, description, says, outdated, trouble, mark, note, bytes, at, title, actions, onOpen } = item;
  const acting = useShelfActs(), { locale } = useSharedWords(), big = bytes === undefined ? undefined : formatBytes(bytes, locale), timed = at !== undefined;
  // 缩进的那几件，从哪里来已经写在上面那一行。
  const source = under && !query ? undefined : sourceBeside(from, name);
  return (
    <Line id={id} variant="delivery" current={current} last={last} under={under && !query} title={title} onOpen={onOpen} peek={lead ? item.peek : undefined}
      icon={() => <Icon name={icon ?? fileIcon(name)} size="md" />} name={<FileName query={query}>{name}</FileName>}
      apart={apart} told={trouble || [outdated, apart === undefined && whereFrom(source, place), description, timed && big].filter(Boolean).join(" · ")} trouble={!!trouble} says={says} opens={opens} query={query} below={apart !== undefined || !!source || !!says}
      description={[note, !timed && big].filter(Boolean).join(" · ") || undefined} time={timed && <Timestamp at={at} hint={false} />} marks={mark && <Mark mark={mark} />} actions={actions && <ShelfActs actions={actions} acting={acting} />}>
      <ShelfTold acting={acting} />
    </Line>
  );
}

/** 一件和跟着它来的几件。 */
export const families = (items: readonly ShelfItem[]) => items.reduce<ShelfItem[][]>((all, item) => { if (item.under && all.length) all.at(-1)!.push(item); else all.push([item]); return all; }, []);
/** 同名的各露哪一截。跟着一件来的只在那几件里分，别处还有没有同名的，上面那一行已经分开了。 */
export const apartIn = (groups: readonly { items: readonly ShelfItem[] }[]) => {
  const all = groups.flatMap(({ items }) => items), told = new Map(tellApart(all));
  for (const [, ...kin] of groups.flatMap(({ items }) => families(items))) {
    const near = tellApart(kin.map(({ id, name, place }) => ({ id, name, place })));
    for (const { id } of kin) { const own = near.get(id); if (own === undefined) told.delete(id); else told.set(id, own); }
  }
  return told as ReadonlyMap<string, string>;
};
const FOLLOWING = 3;

/** 先列几行，其余在原处展开。跟着一件来的几件另外数，所以一件带着很多文件时，后面几件照样看得见。 */
export function Families({ items, most, keep, extent, children }: { items: readonly ShelfItem[]; most: number; keep?: (item: ShelfItem) => boolean; extent?: (key: string) => FewProps<unknown>["extent"]; children: (item: ShelfItem) => ReactNode }) {
  return <ul><Few all={families(items)} most={most} keep={(family) => !!keep && family.some(keep)} extent={extent?.("")}>{([first, ...kin]) => <Fragment key={first!.id}>
    {children(first!)}
    {kin.length > 0 && <Few all={kin} most={FOLLOWING} {...(keep ? { keep } : {})} extent={extent?.(first!.id)} under>{children}</Few>}
  </Fragment>}</Few></ul>;
}

export interface ShelfRowsProps extends RootProps {
  items: readonly ShelfItem[];
  /** 先列几行，其余在原处展开。默认 6。 */
  most?: number;
}

/** 放进别的一栏里的几行。标题、收起和上下键都归那一栏，所以这里一行就是一行，不画卡片，也不另占一行说话。 */
export function ShelfRows({ items, most = 6, className, style, ref }: ShelfRowsProps) {
  const apart = useMemo(() => apartIn([{ items }]), [items]), opens = useMemo(() => openApart(items), [items]);
  return <div style={style} ref={ref} className={cx("du-outputs-rows", className)}><Families items={items} most={most}>{(item) => <Row key={item.id} item={item} apart={apart.get(item.id)} opens={opens.get(item.id)} current={false} />}</Families></div>;
}
