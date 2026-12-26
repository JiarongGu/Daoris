/** 调用栈：自己的代码摆在明处，依赖与运行时的帧收成一行。 */
import { useMemo, useState } from "react";
import { Icon } from "../../foundation/Icon.tsx";
import { IconButton, CopyButton } from "../../foundation/Button.tsx";
import { cx, type RootProps } from "../../foundation/utils.ts";
import { splitPath } from "../core/text.ts";
import { parseStack, type StackFrame } from "../core/trace.ts";
import { FileLink, placeText, type OpenFile } from "../parts/Links.tsx";
import { useWords } from "../words.ts";
import "../styles/base.css";
import "../styles/code.css";

export interface StackTraceProps extends RootProps<HTMLElement> {
  value: string;
  onOpen?: OpenFile;
  /** 一开始就把依赖的帧也列出来。 */
  defaultOpen?: boolean;
}

type Group = { external: boolean; frames: StackFrame[]; key: number };

function grouped(frames: readonly StackFrame[]): Group[] {
  const groups: Group[] = [];
  frames.forEach((frame, index) => {
    const last = groups[groups.length - 1];
    if (last && last.external === frame.external) last.frames.push(frame);
    else groups.push({ external: frame.external, frames: [frame], key: index });
  });
  return groups;
}

export function StackTrace({ value, onOpen, defaultOpen = false, className, style, ref }: StackTraceProps) {
  const words = useWords();
  const sections = useMemo(() => parseStack(value), [value]);
  const [raw, setRaw] = useState(false);
  const [open, setOpen] = useState<ReadonlySet<string>>(() => new Set());
  const plain = raw || !sections.length;
  const first = sections[0]?.title || value.split(/\r?\n/, 1)[0];
  return (
    <section style={style} ref={ref} className={cx("du-developer-trace", className)} aria-label={words.stack}>
      <header>
        <Icon name="failure" size="md" />
        <strong title={first}>{first}</strong>
        <span className="du-developer-tools">
          {sections.length > 0 && <IconButton size="xs" icon="text" label={words.rawText} pressed={raw} onClick={() => setRaw(!raw)} />}
          <CopyButton value={value} size="xs" label={words.copyAll} />
        </span>
      </header>
      {plain ? <pre tabIndex={0}>{value}</pre> : sections.map((section, index) => (
        <div key={index} className="du-developer-trace-section">
          {index > 0 && <h4>{section.title}</h4>}
          {section.detail.length > 0 && <p>{section.detail.join("\n")}</p>}
          <ol>
            {grouped(section.frames).map((group) => {
              const key = `${index}:${group.key}`;
              const shown = !group.external || defaultOpen !== open.has(key);
              return shown ? (
                <li key={key}>
                  {group.external && (
                    <button type="button" className="du-developer-trace-fold" aria-expanded="true" onClick={() => setOpen((before) => flip(before, key))}>
                      <Icon name="chevronDown" size="xs" />{words.outsideFrames(group.frames.length)}
                    </button>
                  )}
                  <ol>{group.frames.map((frame, at) => <Frame key={at} frame={frame} onOpen={onOpen} />)}</ol>
                </li>
              ) : (
                <li key={key}>
                  <button type="button" className="du-developer-trace-fold" aria-expanded="false" onClick={() => setOpen((before) => flip(before, key))}>
                    <Icon name="chevronRight" size="xs" />{words.outsideFrames(group.frames.length)}
                  </button>
                </li>
              );
            })}
          </ol>
        </div>
      ))}
    </section>
  );
}

function flip(before: ReadonlySet<string>, key: string): ReadonlySet<string> {
  const next = new Set(before);
  if (!next.delete(key)) next.add(key);
  return next;
}

function Frame({ frame, onOpen }: { frame: StackFrame; onOpen?: OpenFile }) {
  const { place } = frame;
  return (
    <li className="du-developer-trace-frame" data-external={frame.external || undefined}>
      <span title={frame.name}>{frame.name}</span>
      {place && <FileLink place={place} onOpen={onOpen} title={placeText(place)}>{placeText({ ...place, path: splitPath(place.path).name })}</FileLink>}
    </li>
  );
}
