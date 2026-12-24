import { useEffect, useRef } from "react";

const carries = (event: DragEvent) => !!event.dataTransfer?.types.includes("Files");

type Reach = {
  /** The field itself, while the page has one. */ field: () => HTMLElement | null | undefined;
  focus: () => void;
  files: (files: File[]) => void;
  /** Words selected in what is being read, with the line they stand in where it is known. */ quote: (text: string, line?: string) => void;
};

/// What reaches the one box of a page from anywhere on it: a file let go beside it, Shift+Esc, and Ctrl+Shift+Q with words selected in what is being read.
/// A box that has given its place away for now takes none of them.
export function usePageBox(reach: Reach) {
  const latest = useRef(reach);
  latest.current = reach;
  useEffect(() => {
    const open = () => { const field = latest.current.field(); return !!field?.isConnected && !field.closest("[inert], [hidden]"); };
    const dropped = (event: DragEvent) => {
      // WebView2 prevents navigation during capture. A box accepting the files stops propagation.
      if (!carries(event) || !open()) return;
      event.preventDefault();
      latest.current.files([...event.dataTransfer!.files]);
      latest.current.focus();
    };
    const pressed = (event: KeyboardEvent) => {
      if (event.isComposing || event.keyCode === 229 || event.repeat || !event.shiftKey || !open()) return;
      if (event.key === "Escape" && !event.ctrlKey && !event.altKey) latest.current.focus();
      else if (event.key.toLowerCase() === "q" && event.ctrlKey && !event.altKey) {
        const selection = document.getSelection(), at = selection?.anchorNode, text = selection?.toString().trim();
        const read = at instanceof Element ? at : at?.parentElement;
        if (!text || !read?.closest("main, [data-pane=end]") || read.closest("[contenteditable], input, textarea")) return;
        latest.current.quote(text, read.closest<HTMLElement>("[data-quotable]")?.dataset.quotable);
        selection!.removeAllRanges();
        latest.current.focus();
      } else return;
      event.preventDefault();
      event.stopPropagation();
    };
    // On the document, so it is asked before the window lets a file fall, whichever of the two began to listen first.
    document.addEventListener("drop", dropped);
    window.addEventListener("keydown", pressed, true);
    return () => {
      document.removeEventListener("drop", dropped);
      window.removeEventListener("keydown", pressed, true);
    };
  }, []);
}

/// A file let go where nothing takes it would open in place of the window, so the window lets it fall.
export function useFilesStayOut() {
  useEffect(() => {
    const fall = (event: DragEvent) => { if (carries(event)) event.preventDefault(); };
    window.addEventListener("dragover", fall);
    window.addEventListener("drop", fall);
    return () => {
      window.removeEventListener("dragover", fall);
      window.removeEventListener("drop", fall);
    };
  }, []);
}
