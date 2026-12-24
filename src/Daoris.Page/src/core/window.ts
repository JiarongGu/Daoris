import { useEffect, useRef, type MouseEvent, type PointerEvent, type RefObject } from "react";
import { WindowCommands, useShellInfo, useWindowMaximized, type CaptionButtonKind } from "@shenora/react";
import { captionPress } from "./caption.ts";

/// The window the title strip is the caption of, through Shenora's window commands. Only where the shell says it draws no frame of its own (`windowChrome`):
/// a page in a browser has no window to command, and its strip is a strip.
let commands: WindowCommands | undefined;

function command(run: (window: WindowCommands) => Promise<unknown>): void {
  try { void run((commands ??= new WindowCommands())).catch(() => undefined); } catch { /* no bridge: nothing to command */ }
}

const kinds: readonly CaptionButtonKind[] = ["minimize", "maximize", "close"];

/// Whether a press landed on the strip's own space (a group's or the mark's, marked `data-strip`) rather than on a control or a menu inside it.
function own(target: EventTarget | null): boolean {
  return target instanceof Element && target.closest("[data-strip], button, a, [role=menu]")?.hasAttribute("data-strip") === true;
}

/// Tells the window where the strip reserved its caption buttons (CSS px, the window converts) and the colours it paints them in, read from the tokens; and
/// whether the page is dark, for the frame's edge. Again whenever the strip's layout or the theme moves: a stale rectangle moves the buttons off what is seen.
function useRoom(room: RefObject<HTMLElement | null>, hosted: boolean): void {
  useEffect(() => {
    if (!hosted) return;
    const report = () => {
      const rects = [...(room.current?.children ?? [])].map((slot, at) => {
        const { x, y, width, height } = slot.getBoundingClientRect();
        return { kind: kinds[at]!, x, y, width, height };
      }).filter((r) => r.width > 0 && r.height > 0);
      if (rects.length === kinds.length) command((w) => w.setCaptionButtons(rects));
    };
    const theme = () => {
      const style = getComputedStyle(document.documentElement);
      const token = (name: string) => style.getPropertyValue(`--${name}`).trim();
      command((w) => w.setCaptionButtonColors({ surface: token("page"), hover: token("hover"), pressed: token("line"), glyph: token("ink"), closeHover: token("close"), closePressed: token("close-pressed"), closeGlyphHot: token("on-close"), inactiveGlyph: token("ink-faint") }));
      command((w) => w.setTheme(style.colorScheme.trim() === "dark"));
    };
    report();
    theme();
    const sized = new ResizeObserver(report);
    if (room.current?.parentElement) sized.observe(room.current.parentElement);
    addEventListener("resize", report);
    const system = matchMedia("(prefers-color-scheme: dark)");
    system.addEventListener("change", theme);
    const chosen = new MutationObserver(theme);
    chosen.observe(document.documentElement, { attributes: true, attributeFilter: ["data-theme"] });
    return () => { sized.disconnect(); removeEventListener("resize", report); system.removeEventListener("change", theme); chosen.disconnect(); };
  }, [room, hosted]);
}

/// The title strip as the window's caption: a press on its own space that travels drags the window, a double click maximizes or restores it, a right click opens
/// its system menu, and a sliver on its top edge resizes it. `room` is the box whose three children are the caption buttons' slots.
export function useCaption() {
  const hosted = useShellInfo()?.capabilities.includes("windowChrome") ?? false;
  const maximized = useWindowMaximized();
  const room = useRef<HTMLElement>(null);
  const release = useRef<(() => void) | null>(null);
  useEffect(() => () => release.current?.(), []);
  useRoom(room, hosted);
  const onPointerDown = (event: PointerEvent<HTMLElement>) => {
    release.current?.();
    if (!hosted || event.button !== 0 || !own(event.target)) return;
    const press = captionPress({ x: event.clientX, y: event.clientY });
    const move = (next: globalThis.PointerEvent) => {
      const step = press({ x: next.clientX, y: next.clientY, buttons: next.buttons });
      if (step === "wait") return;
      stop();
      if (step === "drag") command((w) => w.startDrag());
    };
    const stop = () => {
      removeEventListener("pointermove", move);
      removeEventListener("pointerup", stop);
      removeEventListener("pointercancel", stop);
      release.current = null;
    };
    addEventListener("pointermove", move);
    addEventListener("pointerup", stop);
    addEventListener("pointercancel", stop);
    release.current = stop;
  };
  // A press on the strip's own space keeps the focus where it is (the field being typed in), as a system caption does.
  const onMouseDown = (event: MouseEvent<HTMLElement>) => { if (own(event.target)) event.preventDefault(); };
  const onDoubleClick = (event: MouseEvent<HTMLElement>) => { if (hosted && own(event.target)) command((w) => w.toggleMaximize()); };
  const onContextMenu = (event: MouseEvent<HTMLElement>) => {
    if (!hosted || !own(event.target)) return;
    event.preventDefault();
    command((w) => w.showSystemMenu());
  };
  const onResize = (event: PointerEvent<HTMLElement>) => { if (event.button === 0) command((w) => w.startResize("top")); };
  return { hosted, maximized, room, onPointerDown, onMouseDown, onDoubleClick, onContextMenu, onResize };
}
