// 能对一样东西做的几件事。常用的直接露着，其余收进“更多”；正在做、做成了、没做成都只说一次，说在它自己下面。
import { use, useLayoutEffect, useState } from "react";
import { createPortal } from "react-dom";
import { useActing } from "../../foundation/act.ts";
import { IconButton } from "../../foundation/Button.tsx";
import { InlineMessage } from "../../foundation/Feedback.tsx";
import type { IconName } from "../../foundation/Icon.tsx";
import { cx, isThenable } from "../../foundation/utils.ts";
import { Menu, type MenuEntryList } from "../../navigation/overlay/Menu";
import { ReaderSlot } from "../reader/slot.ts";
import { useWords } from "../words.ts";
import "../styles/parts.css";
import "../styles/shelf.css";

export interface ShelfAct {
  id: string;
  /** 做什么。露着的是提示和读屏的名字，收起来的是菜单里的字。 */
  label: string;
  icon: IconName;
  /** 要等就返回 Promise。最后给一句话，会说在下面；抛出的错误也说在下面。 */
  run?: () => unknown;
  /** 里面还有几样可选的，代替 run。露着的打开一个菜单，收起来的展开成下一层。 */
  entries?: MenuEntryList;
  /** 直接露着。其余收进“更多”。 */
  pinned?: boolean;
  /** 开关式的写上现在开没开。 */
  pressed?: boolean;
}

/** 做不了的在原处写成 false：`canSave && { … }`。 */
export type ShelfActList = readonly (ShelfAct | false | null | undefined)[];

export function useShelfActs() {
  const words = useWords();
  const act = useActing(words.failed);
  const [told, tell] = useState<string>();
  const press = (one: ShelfAct) => {
    let said: unknown;
    tell(undefined);
    void act.run(one.id, () => {
      const answer = one.run?.();
      if (!isThenable(answer)) { said = answer; return; }
      return answer.then((words) => { said = words; });
    }, () => { if (typeof said === "string") tell(said); });
  };
  return { busy: act.busy, error: act.error, told, press };
}
export type ShelfActing = ReturnType<typeof useShelfActs>;

/** 一排按钮。结果由放按钮的地方用 ShelfTold 说。 */
export function ShelfActs({ actions, acting, size = "xs", most, more = [] }: { actions: ShelfActList; acting: ShelfActing; size?: "xs" | "sm"; /** 地方小，最多直接露这么多个。 */ most?: number | undefined; /** 接在“更多”最后的。 */ more?: MenuEntryList }) {
  const words = useWords();
  const all = actions.filter((one): one is ShelfAct => !!one), shown = all.filter(({ pinned }) => pinned).slice(0, most), rest = all.filter((one) => !shown.includes(one));
  const entries: MenuEntryList = [...rest.map((one) => ({ id: one.id, label: one.label, icon: one.icon, checked: one.pressed, entries: one.entries, onSelect: () => acting.press(one) })), { type: "separator" }, ...more];
  const look = (one: ShelfAct) => ({ size, icon: one.icon, label: one.label, pressed: one.pressed, busy: acting.busy === one.id });
  if (!all.length) return null;
  return (
    <span className="du-outputs-acts">
      {shown.map((one) => one.entries
        ? <Menu key={one.id} label={one.label} align="end" entries={one.entries} trigger={<IconButton {...look(one)} />} />
        : <IconButton key={one.id} {...look(one)} onClick={() => acting.press(one)} />)}
      {entries.some((entry) => entry && entry.type !== "separator") && <Menu label={words.more} align="end" entries={entries} trigger={<IconButton size={size} icon="more" label={words.more} busy={rest.some(({ id }) => id === acting.busy)} />} />}
    </span>
  );
}

export function ShelfTold({ acting: { error, told }, className }: { acting: ShelfActing; className?: string }) {
  const said = error ?? told;
  return said === undefined ? null : <InlineMessage tone={error === undefined ? "success" : "danger"} className={cx("du-outputs-error", className)}>{said}</InlineMessage>;
}

export interface ActBarProps { /** 这几件事合起来是做什么的。 */ label: string; actions: ShelfActList }

/** 单独一排，旁边没有名字可以跟的时候用。画在 OutputReader 里面时，名字就在上面，这一排跟到它右边去。 */
export function ActBar({ label, actions }: ActBarProps) {
  const acting = useShelfActs(), slot = use(ReaderSlot), some = actions.some(Boolean), take = some ? slot?.take : undefined;
  useLayoutEffect(() => take?.(), [take]);
  if (slot?.actions && slot.said) return some && <>
    {createPortal(<span role="group" aria-label={label}><ShelfActs actions={actions} acting={acting} size="sm" most={slot.most} more={slot.more} /></span>, slot.actions)}
    {createPortal(<ShelfTold acting={acting} />, slot.said)}
  </>;
  return some && <div role="group" aria-label={label} className="du-outputs-bar"><ShelfActs actions={actions} acting={acting} size="sm" /><ShelfTold acting={acting} /></div>;
}
