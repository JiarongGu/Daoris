import { useCallback, useEffect, useRef, type ComponentPropsWithRef, type MouseEvent, type PointerEvent } from "react";
import { chain, cx } from "./utils.ts";
import "./pressable.css";

export interface PressInfo {
  /** 从哪里按下：指针、键盘，或读屏与脚本。 */
  source: "mouse" | "touch" | "pen" | "keyboard" | "virtual";
  /** 按住了 Ctrl 或 Command，通常表示在新地方打开或多选。 */
  mod: boolean;
  shift: boolean;
  alt: boolean;
  event: MouseEvent<HTMLButtonElement>;
}

export interface PressableProps extends Omit<ComponentPropsWithRef<"button">, "onClick"> {
  onPress?: (info: PressInfo) => void;
  /** 按住半秒。发生之后，松手不再算一次按下。触摸屏上可以代替右键。 */
  onLongPress?: (info: Pick<PressInfo, "source">) => void;
  longPressAfter?: number;
  /** 悬停时铺一层薄墨，默认开；完全自己画时关掉。 */
  wash?: boolean;
}

/** 没有样子的按钮：整行、整格、缩略图都用它，键盘、焦点、长按已经处理好。 */
export function Pressable({ onPress, onLongPress, longPressAfter = 500, wash = true, className, type = "button", onPointerDown, onPointerUp, onPointerMove, onPointerCancel, onKeyDown, ...rest }: PressableProps) {
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const from = useRef<{ kind: PressInfo["source"]; x: number; y: number }>({ kind: "virtual", x: 0, y: 0 });
  const held = useRef(false);
  const cancel = useCallback(() => clearTimeout(timer.current), []);
  useEffect(() => cancel, [cancel]);
  return (
    <button {...rest} type={type} className={cx("du-foundation-pressable", wash && "du-foundation-pressable-wash", className)}
      onPointerDown={chain(onPointerDown, (event: PointerEvent<HTMLButtonElement>) => {
        held.current = false;
        from.current = { kind: event.pointerType === "touch" || event.pointerType === "pen" ? event.pointerType : "mouse", x: event.clientX, y: event.clientY };
        cancel();
        if (!onLongPress || event.button !== 0) return;
        timer.current = setTimeout(() => { held.current = true; onLongPress({ source: from.current.kind }); }, longPressAfter);
      })}
      onPointerMove={chain(onPointerMove, (event: PointerEvent<HTMLButtonElement>) => {
        if (Math.hypot(event.clientX - from.current.x, event.clientY - from.current.y) > 8) cancel();
      })}
      onPointerUp={chain(onPointerUp, cancel)}
      onPointerCancel={chain(onPointerCancel, cancel)}
      onKeyDown={chain(onKeyDown, () => { from.current = { kind: "keyboard", x: 0, y: 0 }; held.current = false; })}
      onClick={(event) => {
        cancel();
        if (held.current) { held.current = false; return; }
        const source = event.detail > 0 || from.current.kind === "keyboard" ? from.current.kind : "virtual";
        from.current = { kind: "virtual", x: 0, y: 0 };
        onPress?.({ source, mod: event.ctrlKey || event.metaKey, shift: event.shiftKey, alt: event.altKey, event });
      }} />
  );
}
