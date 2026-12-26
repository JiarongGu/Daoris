import { Fragment, type HTMLAttributes, type ReactNode } from "react";
import { cx, isApple, type RootProps } from "./utils.ts";
import { useWords } from "./words.tsx";
import "./shortcut.css";

export interface KbdProps extends HTMLAttributes<HTMLElement> {
  children: ReactNode;
}

/** 一枚按键。 */
export function Kbd({ className, ...rest }: KbdProps) {
  return <kbd {...rest} className={cx("du-foundation-kbd", className)} />;
}

/* 同一枚键的不同写法，先归成一个名字。 */
const alias: Record<string, string> = {
  arrowup: "up", arrowdown: "down", arrowleft: "left", arrowright: "right", escape: "esc", return: "enter", del: "delete", spacebar: "space",
  cmd: "meta", command: "meta", win: "meta", control: "ctrl", option: "alt", pgup: "pageup", pgdn: "pagedown", comma: ",",
};
const common: Record<string, [glyph: string, spoken: string]> = {
  enter: ["↵", "Enter"], up: ["↑", "Up"], down: ["↓", "Down"], left: ["←", "Left"], right: ["→", "Right"], plus: ["+", "Plus"],
  backspace: ["⌫", "Backspace"], esc: ["Esc", "Esc"], tab: ["Tab", "Tab"], space: ["␣", "Space"], delete: ["Del", "Delete"],
  pageup: ["PgUp", "Page Up"], pagedown: ["PgDn", "Page Down"], home: ["Home", "Home"], end: ["End", "End"],
};
/* 修饰键照系统自己的次序写，不论调用处先写了哪一个。 */
const order = ["ctrl", "alt", "shift", "meta"];
const apple: Record<string, [string, string]> = {
  meta: ["⌘", "Command"], ctrl: ["⌃", "Control"], alt: ["⌥", "Option"], shift: ["⇧", "Shift"],
};
const others: Record<string, [string, string]> = {
  meta: ["Win", "Win"], ctrl: ["Ctrl", "Ctrl"], alt: ["Alt", "Alt"], shift: ["Shift", "Shift"],
};

/** 拆成一枚枚键的名字，修饰键在前。末尾多出来的加号就是加号键："mod++"。 */
function keysOf(stroke: string, onApple: boolean): string[] {
  const parts = stroke.endsWith("++") || stroke === "+" ? [...stroke.slice(0, -1).split("+"), "plus"] : stroke.split("+");
  const keys = parts.map((part) => part.trim()).filter(Boolean).map((part) => {
    const key = part.toLowerCase();
    return key === "mod" ? (onApple ? "meta" : "ctrl") : alias[key] ?? (order.includes(key) || key in common || key.length === 1 ? key : part);
  });
  return [...order.filter((key) => keys.includes(key)), ...keys.filter((key) => !order.includes(key))];
}

/** 把 "mod+shift+k" 变成当前系统的写法。加号本身写作 plus。 */
export function describeShortcut(keys: string, names: Record<string, string> = {}, onApple = isApple()): { shown: string; spoken: string }[] {
  return keysOf(keys, onApple).map((key) => {
    const known = (onApple ? apple : others)[key] ?? common[key];
    if (known) return { shown: known[0], spoken: names[key] ?? known[1] };
    const own = key.length === 1 || /^f\d+$/.test(key) ? key.toUpperCase() : key;
    return { shown: own, spoken: own };
  });
}

const spokenKey: Record<string, string> = {
  ctrl: "Control", alt: "Alt", shift: "Shift", meta: "Meta", up: "ArrowUp", down: "ArrowDown", left: "ArrowLeft", right: "ArrowRight",
  esc: "Escape", enter: "Enter", tab: "Tab", space: "Space", backspace: "Backspace", delete: "Delete", pageup: "PageUp", pagedown: "PageDown", home: "Home", end: "End", plus: "Plus",
};

/** aria-keyshortcuts 要的写法。它说不了先后两组按键，那种返回 undefined。 */
export function ariaShortcut(keys: string | undefined, onApple = isApple()): string | undefined {
  const stroke = keys?.trim();
  if (!stroke || /\s/u.test(stroke)) return undefined;
  return keysOf(stroke, onApple).map((key) => spokenKey[key] ?? (key.length === 1 ? key.toUpperCase() : key)).join("+");
}

export interface ShortcutProps extends Omit<HTMLAttributes<HTMLSpanElement>, "children">, Pick<RootProps<HTMLSpanElement>, "ref"> {
  /** 用加号连接，mod 在苹果系统上是 Command，其余是 Ctrl。连续按键用空格隔开，如 "g i"。 */
  keys: string;
  /** 只写字，不画按键的框，用在提示和菜单行尾。 */
  plain?: boolean;
}

export function Shortcut({ keys, plain, className, ref, ...rest }: ShortcutProps) {
  const words = useWords();
  const strokes = keys.trim().split(/\s+/u).map((stroke) => describeShortcut(stroke, words.keys));
  const spoken = strokes.map((stroke) => stroke.map((key) => key.spoken).join(" ")).join("，");
  return (
    <span ref={ref} {...rest} className={cx("du-foundation-shortcut", plain && "du-foundation-shortcut-plain", className)}>
      <span className="du-foundation-hidden">{spoken}</span>
      <span aria-hidden="true" className="du-foundation-shortcut-keys">
        {strokes.map((stroke, at) => (
          <Fragment key={at}>
            {at > 0 && <span className="du-foundation-shortcut-then" />}
            {stroke.map((key, index) => plain
              ? <span key={index}>{key.shown}</span>
              : <Kbd key={index}>{key.shown}</Kbd>)}
          </Fragment>
        ))}
      </span>
    </span>
  );
}
