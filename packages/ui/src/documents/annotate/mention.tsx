import { useId, useLayoutEffect, useRef, useState, type KeyboardEvent, type RefObject } from "react";
import { Avatar } from "../../foundation/avatar.tsx";
import { Person as PersonName } from "../../foundation/person.tsx";
import { fold, pinyinInitials } from "../../foundation/search.ts";
import type { Person } from "../core/people.ts";
import { Popup } from "../parts/popup.tsx";
import { useDocumentWords } from "../words.tsx";
import "./comments.css";

interface Query {
  from: number;
  to: number;
  text: string;
}

/** 光标前最近的“@…”。前面紧挨字母数字的是邮箱之类，不算。 */
function queryAt(text: string, caret: number): Query | null {
  const match = /(^|[^A-Za-z0-9._%+-])@([^\s@，。；：！？,;:!?]{0,24})$/.exec(text.slice(0, caret));
  return match ? { from: caret - match[2]!.length - 1, to: caret, text: match[2]! } : null;
}

/** 在一个多行框里用 @ 叫人：打出 @ 就列出能叫的，上下键选，回车或 Tab 写进去。 */
export function useMentions(field: RefObject<HTMLTextAreaElement | null>, text: string, setText: (text: string) => void, people: readonly Person[]) {
  const words = useDocumentWords(), id = useId(), caret = useRef<number>(undefined);
  const [query, setQuery] = useState<Query | null>(null), [active, setActive] = useState(0);
  const typed = fold(query?.text ?? "");
  const found = query ? people.filter((person) => fold(person.name).includes(typed) || pinyinInitials(person.name).startsWith(typed)).slice(0, 8) : [];
  const at = Math.min(active, found.length - 1);
  useLayoutEffect(() => {
    if (caret.current !== undefined) field.current?.setSelectionRange(caret.current, caret.current);
    caret.current = undefined;
  }, [text, field]);

  const track = () => {
    const node = field.current;
    if (!node || people.length === 0) return;
    const next = node.selectionStart === node.selectionEnd ? queryAt(node.value, node.selectionStart) : null;
    if (next?.from !== query?.from || next?.text !== query?.text) setActive(0);
    setQuery(next);
  };
  const insert = (person: Person) => {
    if (!query) return;
    const name = `@${person.name} `;
    caret.current = query.from + name.length;
    setText(text.slice(0, query.from) + name + text.slice(query.to));
    setQuery(null);
  };
  /** 列表开着时先归它用，用掉了返回 true。 */
  const press = (event: KeyboardEvent): boolean => {
    if (found.length === 0 || event.ctrlKey || event.metaKey) return false;
    if (event.key === "ArrowDown" || event.key === "ArrowUp") setActive((at + (event.key === "ArrowDown" ? 1 : -1) + found.length) % found.length);
    else if (event.key === "Enter" || event.key === "Tab") insert(found[at]!);
    else if (event.key === "Escape") setQuery(null);
    else return false;
    event.preventDefault();
    event.stopPropagation();
    return true;
  };
  return {
    track, press,
    close: () => setQuery(null),
    named: (said: string) => people.filter((person) => said.includes(`@${person.name}`)).map((person) => person.id),
    field: found.length > 0 ? { "aria-controls": id, "aria-activedescendant": `${id}-${at}` } : {},
    list: found.length > 0 && (
      <Popup id={id} role="listbox" aria-label={words.mention} anchor={field.current} align="start" stay onClose={() => setQuery(null)} className="du-documents-mentions" onMouseDown={(event) => event.preventDefault()}>
        {found.map((person, index) => (
          <div key={person.id} id={`${id}-${index}`} role="option" aria-selected={index === at} onPointerMove={() => { if (index !== at) setActive(index); }} onClick={() => insert(person)}>
            <PersonName name={person.name} avatar={<Avatar name={person.name} src={person.avatar} kind={person.kind} size="xs" decorative />} details={[person.role]} />
          </div>
        ))}
      </Popup>
    ),
  };
}
