import { useEffect, useId, useMemo, useState } from "react";
import type { KeyboardEvent, ReactNode } from "react";
import { Kbd } from "../../foundation/Shortcut.tsx";
import type { Box } from "../../foundation/place.ts";
import { Popup } from "../core/Popup.tsx";
import { Icon, type FormIconName } from "../core/icons.tsx";
import { useWords } from "../core/words.tsx";
import type { Words } from "../core/words.tsx";
import { OptionList, useWalk } from "../select/List.tsx";
import { buildRows, useSource } from "../select/options.ts";
import type { Loader, Option } from "../select/options.ts";
import { atom, isCaret, plainOf } from "./model.ts";
import type { BlockType, Point } from "./model.ts";
import type { RichState, RichStore } from "./store.ts";
import "../styles/base.css";
import "../styles/select.css";

export interface TriggerContext {
  store: RichStore;
  /** 触发字符所在的位置；光标在 store.state.span.focus */
  from: Point;
  query: string;
}

export interface Trigger {
  /** 打出这个字符就出建议，例如 @ */
  char: string;
  /** 同样算数的别的字符：全角的 ＠，中文键盘上的 、 */
  also?: readonly string[];
  /** word 前面是空白、标点或汉字就行；start 只在开头或空白之后 */
  at?: "word" | "start";
  /** 不给就按语言说“提及”“命令”。 */
  label?: string | undefined;
  options?: readonly Option<string>[];
  load?: Loader<string>;
  /** 选中之后做什么。默认的提及和命令由 mentionTrigger、commandTrigger 给出 */
  onSelect: (option: Option<string>, context: TriggerContext) => void;
}

/** @ 提到人、文件、任务。kind 会原样写进内容里。 */
export function mentionTrigger(options: Omit<Trigger, "char" | "onSelect" | "label"> & { kind: string; char?: string; label?: string }): Trigger {
  const { kind, char = "@", label, ...rest } = options;
  return {
    also: char === "@" ? ["＠"] : [],
    ...rest,
    char,
    label,
    onSelect: (option, { store, from }) => store.mention({ kind, id: option.value, label: option.label }, from),
  };
}

export interface Command extends Option<string> {
  run: (context: TriggerContext) => void;
}

/** / 使用命令。命令执行前，触发的那几个字已经去掉。 */
export function commandTrigger(commands: readonly Command[], label?: string): Trigger {
  return {
    char: "/",
    also: ["、"],
    at: "start",
    label,
    options: commands,
    onSelect: (option, context) => {
      context.store.eat(context.from);
      commands.find((command) => command.value === option.value)?.run(context);
    },
  };
}

/** 改段落样式与插入的现成命令，可以和自己的命令拼在一起。 */
export function blockCommands(words: Words): Command[] {
  const styles: [BlockType, string, FormIconName, string, string[]][] = [
    ["heading1", words.heading1, "heading1", "#", ["h1", "title", "biaoti"]],
    ["heading2", words.heading2, "heading2", "##", ["h2", "biaoti"]],
    ["heading3", words.heading3, "heading3", "###", ["h3", "biaoti"]],
    ["bullet", words.bulleted, "list", "-", ["list", "ul"]],
    ["number", words.numbered, "numbers", "1.", ["list", "ol"]],
    ["todo", words.todo, "checklist", "[]", ["task", "check", "daiban"]],
    ["quote", words.quote, "quote", ">", ["quote"]],
    ["code", words.codeBlock, "codeBlock", "```", ["code", "daima"]],
  ];
  return [
    ...styles.map(([type, label, icon, hint, keywords]): Command => ({
      value: `block:${type}`, label, icon: <Icon name={icon} />, end: <Kbd>{hint}</Kbd>, keywords, group: words.blockType,
      run: ({ store }) => store.setType(type),
    })),
    {
      value: "block:divider", label: words.divider, icon: <Icon name="rule" />, end: <Kbd>---</Kbd>, keywords: ["hr", "line"], group: words.insert,
      run: ({ store }) => store.divider(),
    },
  ];
}

interface Found {
  trigger: Trigger;
  from: Point;
  query: string;
  key: string;
}

export function findTrigger({ doc, span, focused }: RichState, triggers: readonly Trigger[]): Found | null {
  if (!triggers.length || !focused || !isCaret(span)) return null;
  const block = doc[span.focus.block];
  if (!block || block.type === "code") return null;
  const text = plainOf(block).slice(0, span.focus.offset);
  for (let at = text.length - 1; at >= 0 && text.length - at <= 40; at -= 1) {
    const char = text[at]!;
    const trigger = triggers.find((one) => one.char === char || one.also?.includes(char));
    if (trigger) {
      const lead = text[at - 1];
      const open = lead === undefined || /\s/.test(lead) || (trigger.at !== "start" && !/[\w@/]/.test(lead));
      return open ? { trigger, from: { block: span.focus.block, offset: at }, query: text.slice(at + 1), key: `${block.id}:${at}` } : null;
    }
    if (char === atom || /\s/.test(char)) return null;
  }
  return null;
}

export interface Suggest {
  open: boolean;
  /** 用掉了这次按键就返回 true */
  onKey: (event: KeyboardEvent) => boolean;
  /** 给可编辑区的读屏属性 */
  aria: { "aria-controls"?: string; "aria-activedescendant"?: string };
  layer: ReactNode;
}

export function useSuggest(store: RichStore, state: RichState, triggers: readonly Trigger[], measure: (from: Point) => Box | null): Suggest {
  const words = useWords();
  const id = useId();
  const [closed, setClosed] = useState<string | null>(null);
  const found = store.readOnly ? null : findTrigger(state, triggers);
  const key = found?.key ?? null;
  useEffect(() => {
    // 换了地方，或触发字符没了，之前按过的 Esc 就不算了
    if (key !== closed) setClosed(null);
  }, [key, closed]);
  const live = found !== null && key !== closed;
  const query = found?.query ?? "";
  const trigger = found?.trigger;
  const source = useSource({ options: trigger?.options, load: trigger?.load, query, open: live });
  const rows = useMemo(() => (live ? buildRows(source.options, query, trigger?.load ? false : true) : []), [live, source.options, query, trigger]);
  const walk = useWalk(rows, { id, reset: `${key}:${query}` });
  // 没有合适的就让开，不挡着继续写
  const open = live && (rows.length > 0 || (source.state === "loading" && query.length < 12) || source.state === "failed");
  const pick = (option: Option<string>) => {
    if (found && !option.disabled) found.trigger.onSelect(option, { store, from: found.from, query });
    store.takeFocus?.();
  };
  return {
    open,
    aria: open ? { "aria-controls": id, "aria-activedescendant": walk.active >= 0 ? walk.rowId(walk.active) : undefined } : {},
    onKey: (event) => {
      if (!open) return false;
      if (event.key === "Enter" || event.key === "Tab") {
        if (walk.row?.kind !== "option" || event.shiftKey || event.ctrlKey || event.metaKey) return false;
        event.preventDefault();
        pick(walk.row.option);
        return true;
      }
      if (event.key === "Home" || event.key === "End") return false;
      return walk.onKey(event);
    },
    layer: found ? (
      <Popup open={open} onClose={() => setClosed(key)} anchor={() => measure(found.from)} width={300} maxHeight={320} className="du-forms-picker">
        <OptionList
          walk={walk}
          source={source}
          query={query}
          label={found.trigger.label || (found.trigger.char === "/" ? words.commands : found.trigger.char === "@" ? words.mention : words.suggestions)}
          picked={() => false}
          onSelect={(row) => {
            if (row.kind === "option") pick(row.option);
          }}
        />
      </Popup>
    ) : null,
  };
}
