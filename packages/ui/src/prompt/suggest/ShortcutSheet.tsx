import { cx } from "../../foundation/utils.ts";
import type { RootProps } from "../../foundation/utils.ts";
import { Shortcut } from "../../foundation/shortcut.tsx";
import type { SendKey } from "../composer/context.ts";
import { usePromptWords } from "../words.tsx";
import "../styles/layer.css";
import "../styles/suggest.css";

export interface ShortcutSheetProps extends RootProps {
  sendKey?: SendKey;
  /** 有哪些能力，没有的不列。不写就全列。 */
  has?: { sources?: readonly string[]; history?: boolean; permission?: boolean; stop?: boolean };
}

export function ShortcutSheet({ sendKey = "enter", has, className, style, ref }: ShortcutSheetProps) {
  const words = usePromptWords();
  const s = words.shortcuts;
  const enter = sendKey === "enter";
  const rows: readonly (readonly [string, string, boolean])[] = [
    [s.send, enter ? "enter" : "mod+enter", true], [s.newline, enter ? "shift+enter" : "enter", true], [s.bold, "mod+b", true], [s.italic, "mod+i", true], [s.alternate, enter ? "mod+enter" : "mod+shift+enter", has?.stop ?? true], [s.stop, "esc", has?.stop ?? true],
    [s.mention, "@", has?.sources?.includes("@") ?? !has], [s.command, "/", has?.sources?.includes("/") ?? !has],
    [s.recall, "up", has?.history ?? true], [s.history, "mod+r", has?.history ?? true], [s.mode, "shift+tab", has?.permission ?? true], [s.undo, "mod+z", true], [s.title, "mod+/", true],
  ];
  return (
    <div style={style} ref={ref} className={cx("du-prompt-panel du-prompt-shortcuts", className)} tabIndex={0} data-autofocus=""><h3 className="du-prompt-panel-title">{s.title}</h3>
      <dl>{rows.filter(row => row[2]).map(([label, keys]) => <div key={label}><dt>{label}</dt><dd><Shortcut keys={keys} /></dd></div>)}</dl></div>
  );
}
