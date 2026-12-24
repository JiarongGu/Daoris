import { useEffect, useState } from "react";
import { readClipboard } from "./clipboard.ts";
import { composing } from "./keys.ts";

export const editKeys = { undo: "Ctrl+Z", redo: "Ctrl+Y", cut: "Ctrl+X", copy: "Ctrl+C", paste: "Ctrl+V", selectAll: "Ctrl+A" };
type Edit = keyof typeof editKeys;

function target(node = document.activeElement) {
  const field = node instanceof HTMLTextAreaElement || node instanceof HTMLInputElement && node.selectionStart !== null;
  const editor = field || node instanceof HTMLElement && node.isContentEditable ? node as HTMLElement : undefined;
  const range = document.getSelection();
  const selection = !field && range?.rangeCount ? range.getRangeAt(0).cloneRange() : undefined;
  const selected = field ? node.selectionStart !== node.selectionEnd : !!selection && !selection.collapsed;
  const writable = field ? !node.readOnly && !node.disabled : !!editor;
  const accepts = (id: Edit) => id === "selectAll" || (id === "copy" ? selected : writable && (id !== "cut" || selected));

  return { accepts, async run(id: Edit) {
    if (!accepts(id) || editor && !editor.isConnected) return;
    const pasted = id === "paste" ? await readClipboard() : undefined;
    if (id === "paste" && pasted == null) return false;
    if (editor && !editor.isConnected) return;
    editor?.focus({ preventScroll: true });
    if (selection?.commonAncestorContainer.isConnected && range) {
      range.removeAllRanges();
      range.addRange(selection);
    }
    if (id === "selectAll" && !editor) {
      const page = document.querySelector("main");
      if (page) range?.selectAllChildren(page);
      return;
    }
    // Rich drafts own their history and interpret pasted words. Ordinary fields use the browser's history.
    if (editor && (id === "undo" || id === "redo")) {
      const event = new InputEvent("beforeinput", { inputType: id === "undo" ? "historyUndo" : "historyRedo", bubbles: true, cancelable: true });
      if (!editor.dispatchEvent(event)) return;
    }
    if (id === "paste" && editor && pasted != null) {
      const data = new DataTransfer();
      data.setData("text/plain", pasted);
      if (editor.dispatchEvent(new ClipboardEvent("paste", { clipboardData: data, bubbles: true, cancelable: true })))
        document.execCommand("insertText", false, pasted);
      return;
    }
    document.execCommand(id);
  } };
}

/// A menu takes focus before the person chooses an item. Keep the selection it will act on, even across neighbouring menus.
export function useEditTarget() {
  const [saved, remember] = useState<ReturnType<typeof target>>();
  useEffect(() => {
    function capture() {
      if (!document.activeElement?.closest('[role="menu"], [role="menubar"], [data-region="app-menu"]')) remember(target());
    }
    const pointer = (e: PointerEvent) => {
      if (e.target instanceof Element && e.target.closest('[data-region="app-menu"]')) capture();
    };
    const key = (e: KeyboardEvent) => { if (e.altKey && !e.ctrlKey && !composing(e)) capture(); };
    const tab = (e: FocusEvent) => {
      if (e.target instanceof Element && e.relatedTarget instanceof Element && e.relatedTarget.closest('[data-region="app-menu"]') &&
          !e.target.closest('[role="menu"], [data-region="app-menu"]')) {
        remember(target(e.target));
      }
    };
    document.addEventListener("pointerdown", pointer, true);
    document.addEventListener("keydown", key, true);
    document.addEventListener("focusout", tab, true);
    return () => {
      document.removeEventListener("pointerdown", pointer, true);
      document.removeEventListener("keydown", key, true);
      document.removeEventListener("focusout", tab, true);
    };
  }, []);
  return saved;
}
