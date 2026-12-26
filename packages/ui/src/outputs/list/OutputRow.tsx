// 一样东西一行：名字、在哪里、改了几行、能做什么。对话里和面板里是同一行，交付和过程只差轻重。面板里最前面有得看的几件，同一行变成一张卡片。
import { createContext, use, useMemo, useState } from "react";
import { splitPath } from "../../developer/core/text.ts";
import { TextButton } from "../../foundation/Button.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { Highlight } from "../../foundation/Text.tsx";
import { Duration, Timestamp } from "../../foundation/Time.tsx";
import { useWords as useSharedWords } from "../../foundation/words.tsx";
import { describe, folderOf, isFileName, useLastLine } from "../core/facts.ts";
import { bundleKey, isChangeOnly, isDelivery, isLive, isTrouble, whyOutdated, type OutputBundle } from "../core/gather.ts";
import { ActProblem, OutputActs, useOutputActs } from "../parts/Acts.tsx";
import { ReviewableChanges } from "../parts/Changes.tsx";
import { Line } from "../parts/Line.tsx";
import { iconOf, OutputMark, OutputThumb } from "../parts/Mark.tsx";
import { FileName } from "../parts/FileName.tsx";
import { useOutputs } from "../OutputsProvider.tsx";
import type { OutputItem } from "../types.ts";
import { openApart, sourceBeside, tellApart, whereFrom } from "../shelf/names.ts";
import type { ShelfPeekSource } from "../shelf/PeekView.tsx";
import { useWords } from "../words.ts";
import "../styles/parts.css";

export interface OutputRowProps {
  /** 哪一样，连同它这次改了几行、先前有几份。由 `bundleOutputs` 给出。 */
  of: OutputBundle;
  /** reply 在对话里，动作一直看得见；list 在面板里，指到这一行才出现。 */
  variant?: "list" | "reply";
  /** 要标出来的词。 */
  query?: string;
  /** 一起列着的还有同名的，靠这一截分清：从哪里交来的，或者哪个文件夹。放在最外层的给空字符串。由 `useApart` 给出。 */
  apart?: string | undefined;
  /** 几段答复开头一样时，从不同的地方露起的那一截。由 `useOpens` 给出。 */
  opens?: string | undefined;
  /** 排在最前，有得看就画成卡片。只在 list 里用。 */
  peek?: ShelfPeekSource | undefined;
  onSteps?: () => void;
}

/** 刚读过的那一项。回到清单时认得出是哪一行，也不会又被收起。 */
export const LastRead = createContext<string | undefined>(undefined);

/** 一起列着的几件里同名的，各露分得清的那一截，按 bundleKey 找。 */
export function useApart(rows: readonly OutputBundle[]) {
  return useMemo(() => tellApart(rows.map((one) => {
    const path = splitPath(one.change?.path ?? ""), own = isChangeOnly(one);
    return { id: bundleKey(one), name: own ? path.name : one.item.title, place: own ? path.folder.slice(0, -1) : folderOf(one.item), from: own ? one.item.from : sourceBeside(one.item.from, one.item.title) };
  })), [rows]);
}

const saysOf = ({ kind, content, ...item }: OutputItem) => content?.type === "markdown" && isDelivery({ kind }) && !isFileName({ kind, content, ...item }) ? content.text : undefined;
/** 一起列着的几段答复，开头一样的各露不同的那一截，按 bundleKey 找。 */
export const useOpens = (rows: readonly OutputBundle[]) => useMemo(() => openApart(rows.map((one) => ({ id: bundleKey(one), says: saysOf(one.item) }))), [rows]);

/** 整行按下去在旁边打开，行数按下去审阅。正在进行的跟着末行走，没成的直接写原因，不用点开才知道。 */
export function OutputRow({ of, variant = "list", query = "", apart, opens, peek, onSteps }: OutputRowProps) {
  const { item, change, review, earlier } = of;
  const words = useWords();
  const { locale } = useSharedWords();
  const { items, view, current, shown, unseen, open } = useOutputs();
  const [wide, setWide] = useState(false), read = use(LastRead);
  const acting = useOutputActs(item);
  const last = useLastLine(item);
  const alone = isChangeOnly(of), list = variant === "list";
  const live = isLive(item), delivery = isDelivery(item), trouble = isTrouble(item);
  const reviewing = !!change && current?.id === review?.id && (view.file ?? review?.changes?.[0]?.path) === change.path;
  const here = shown && (reviewing || !alone && current?.id === item.id);
  const path = splitPath(change?.path ?? ""), folder = alone ? path.folder.slice(0, -1) : folderOf(item), named = apart === undefined ? undefined : "";
  const from = alone ? item.from : sourceBeside(item.from, item.title), where = named ?? (folder === undefined && !from ? undefined : whereFrom(from, folder));
  const detail = alone ? where : delivery || query ? describe(item, words, locale, items, where) : undefined;
  const under = alone ? undefined : live ? last ?? words.states[item.state] : item.state !== "done" ? item.error ?? words.states[item.state] : undefined;
  const time = live && item.startedAt !== undefined ? <Duration since={item.startedAt} />
    : list && (delivery ? item.endedAt !== undefined && <Timestamp at={item.endedAt} hint={false} /> : item.startedAt !== undefined && item.endedAt !== undefined && <Duration since={item.startedAt} until={item.endedAt} />);
  const file = alone || isFileName(item), full = file ? whereFrom(item.from, alone ? change?.path : item.place ?? item.title) : undefined;
  const told = [whyOutdated(item, items, words.outdated), detail].filter(Boolean).join(" · ");
  // 一段答复光看名字认不出说了什么。文件的开头由卡片和阅读区去露，这里不念。
  const says = list && !alone ? saysOf(item) : undefined;
  const acts = (list || !alone || onSteps) && <OutputActs acting={acting} size="xs" reveal={list} whole={!alone} few={list}
    more={onSteps ? [{ id: "steps", label: words.allOfReply, icon: "terminal", onSelect: onSteps }] : []} />;
  return (
    <Line id={item.id} variant={delivery ? "delivery" : "process"} state={item.state} current={here} last={list && !current && read === item.id} title={full} still={!list} onOpen={() => open(item.id, alone ? change?.path : undefined)}
      peek={list ? peek : undefined} icon={(card) => card ? <Icon name={iconOf(item)} size="md" /> : item.state === "done" ? <OutputThumb item={item} {...(alone ? { icon: "fileEdit" } : {})} /> : <OutputMark item={item} />}
      name={file ? <FileName query={query}>{alone ? path.name : item.title}</FileName>
        : <span className="du-outputs-ellipsis" data-command={!alone && item.kind === "command" && item.title === item.command || undefined}><Highlight query={query}>{alone ? path.name : item.title}</Highlight></span>}
      badge={unseen.has(item.id) && <i className="du-outputs-dot" role="img" aria-label={words.unseen} />}
      apart={apart} told={told} says={says} opens={opens} query={query} below={apart !== undefined || !!from || !!says}
      second={under && <small className="du-outputs-ellipsis" data-trouble={trouble || undefined} data-command={live && last !== undefined && last !== item.now || undefined}>{under}</small>}
      time={time} actions={acts} marks={<>
        {change && <ReviewableChanges named={!list} added={change.added} removed={change.removed} path={change.path} onReview={() => open(review!.id, change.path)} />}
        {list && earlier.length > 0 && <TextButton tone="neutral" icon="history" className="du-outputs-earlier" aria-label={words.earlier(earlier.length)} hint={words.earlier(earlier.length)} aria-expanded={wide} onClick={() => setWide(!wide)}>{earlier.length}</TextButton>}
      </>}>
      <ActProblem acting={acting} />
      {wide && <ul className="du-outputs-nest">{earlier.map((one) => <OutputRow key={bundleKey(one)} of={one} />)}</ul>}
    </Line>
  );
}
