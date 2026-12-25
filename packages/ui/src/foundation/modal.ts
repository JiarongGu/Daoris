/* 浏览器自带的模态对话框，从开到关：背后按不到，焦点进来、关上还回去，Escape 和按背景由这里接。各组只管画里面。 */
import { useLayoutEffect, useRef, type KeyboardEvent, type MouseEvent, type PointerEvent, type RefObject, type SyntheticEvent } from "react";
import { giveBack } from "./float.ts";
import { firstFocusable } from "./focus.ts";
import { useLatest } from "./hooks.ts";
import { enterModal } from "./layers.ts";
import { isComposing } from "./utils.ts";

export interface ModalOptions {
  /** 元素一直画着、只有开合在变时才给。 */
  open?: boolean;
  /** 人想离开。现在不能关就什么也不做，它会留着。 */
  onLeave: () => void;
  /** 焦点先去哪。写了 data-autofocus 的总是最先。 */
  focus?: (node: HTMLDialogElement) => HTMLElement | null | undefined;
  /** 按在背景上也算想离开。 */
  outside?: boolean;
}

export interface ModalProps {
  ref: RefObject<HTMLDialogElement | null>;
  onCancel: (event: SyntheticEvent<HTMLDialogElement>) => void;
  onKeyDown: (event: KeyboardEvent<HTMLDialogElement>) => void;
  onPointerDown: (event: PointerEvent<HTMLDialogElement>) => void;
  onClick: (event: MouseEvent<HTMLDialogElement>) => void;
}

export function useModal({ open = true, onLeave, focus = firstFocusable, outside }: ModalOptions): ModalProps {
  const ref = useRef<HTMLDialogElement>(null), pressed = useRef(false);
  const leave = useLatest(onLeave), first = useLatest(focus);
  useLayoutEffect(() => {
    const node = ref.current;
    if (!node || !open) return;
    const before = document.activeElement;
    if (!node.open) node.showModal();
    const away = enterModal(leave);
    (node.querySelector<HTMLElement>("[data-autofocus]") ?? first(node))?.focus({ preventScroll: true });
    return () => {
      away();
      if (node.open) node.close();
      giveBack(node, true, before);
    };
  }, [open, leave, first]);
  return {
    ref,
    // 里面的文件选择框也会发 cancel，别认错。
    onCancel: (event) => { if (event.target === event.currentTarget) { event.preventDefault(); leave(); } },
    // 不能让浏览器接到这一下 Escape：连着第二次它不再问，直接把对话框收走，外面却以为还开着。
    onKeyDown: (event) => {
      event.stopPropagation();
      if (event.key === "Escape" && !event.defaultPrevented && !isComposing(event)) { event.preventDefault(); leave(); }
    },
    // 按下和松开都在外面才算：在里面选字拖出去不该关掉。
    onPointerDown: (event) => { event.stopPropagation(); pressed.current = event.target === event.currentTarget; },
    onClick: (event) => { event.stopPropagation(); if (outside && pressed.current && event.target === event.currentTarget) leave(); pressed.current = false; },
  };
}
