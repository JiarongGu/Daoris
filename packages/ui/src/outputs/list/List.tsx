/*
  面板里的清单，三组：还在后台的、交出来的、做过的事。交付新的在前，有得看的几件先露出自己的开头；做过的事跟着提问走，最近一次展开，先前的各收成一行。
  每组只先列几行。正在进行的和没成的不收，出了什么事不会被折叠藏起来。
*/
import type { RootProps } from "../../foundation/utils.ts";
import { use, useMemo, useRef, useState, type ReactNode } from "react";
import { useActing } from "../../foundation/act.ts";
import { IconButton, TextButton } from "../../foundation/Button.tsx";
import { Empty } from "../../foundation/Empty.tsx";
import { InlineMessage } from "../../foundation/Feedback.tsx";
import { Icon } from "../../foundation/Icon.tsx";
import { Timestamp } from "../../foundation/Time.tsx";
import { bundleKey, isLive, isTrouble, outlineOf, type OutputBundle, type OutputGroup } from "../core/gather.ts";
import { Few } from "../parts/Few.tsx";
import { Heading } from "../parts/Heading.tsx";
import { useOutputParts, useOutputs } from "../OutputsProvider.tsx";
import { leadingPeeks } from "../shelf/PeekView.tsx";
import { Waiting } from "../shelf/Shelf.tsx";
import type { OutputSection } from "../types.ts";
import { useWords } from "../words.ts";
import { LastRead, OutputRow, useApart, useOpens } from "./OutputRow.tsx";
import { useStops } from "./stops.ts";
import "../styles/parts.css";
import "../styles/desk.css";
import "../styles/shelf.css";

const FILES = 8, STEPS = 6, REPLIES = 5;
const none: readonly OutputBundle[] = [];

/** 哪几件排在最前做成卡片。前后翻也照这个次序。 */
export function useLeads() {
  const { peeks } = useOutputParts();
  return useMemo(() => (rows: readonly OutputBundle[]) => leadingPeeks(rows.map((one) => ({ one, peek: peeks.get(one.item) }))), [peeks]);
}

/** 交出来的几样：有得看的排两列在最前，其余一样一行。 */
function Handed({ of }: { of: readonly OutputBundle[] }) {
  const leads = useLeads(), apart = useApart(of), opens = useOpens(of);
  const { cards, rows } = useMemo(() => { const { cards, rows } = leads(of); return { cards, rows: rows.map(({ one }) => one) }; }, [leads, of]);
  return <>
    {cards.length > 0 && <ul className="du-outputs-cards">{cards.map(({ one, peek }) => <OutputRow key={bundleKey(one)} of={one} peek={peek} apart={apart.get(bundleKey(one))} opens={opens.get(bundleKey(one))} />)}</ul>}
    {rows.length > 0 && <OutputRows of={rows} most={FILES} apart={apart} opens={opens} />}
  </>;
}

/** 几样东西，一样一行，多了先收着。 */
export function OutputRows({ of, most, last, query, apart, opens, className, style, ref }: {
  of: readonly OutputBundle[]; /** 先列几行。 */ most: number; /** 先列最后几行。 */ last?: boolean; query?: string;
  /** 同名的几件各用哪一截文件夹分清，按 bundleKey 找。 */ apart?: ReadonlyMap<string, string>;
  /** 开头一样的几段答复各从哪里露起，按 bundleKey 找。 */ opens?: ReadonlyMap<string, string>;
} & RootProps<HTMLUListElement>) {
  const { current } = useOutputs(), read = use(LastRead);
  return <ul className={className} style={style} ref={ref}><Few all={of} most={most} {...(last ? { last } : {})} keep={({ item }) => isLive(item) || isTrouble(item) || item.id === (current?.id ?? read)}>
    {(one) => <OutputRow key={bundleKey(one)} of={one} apart={apart?.get(bundleKey(one))} opens={opens?.get(bundleKey(one))} {...(query ? { query } : {})} />}
  </Few></ul>;
}

function Section({ id, count, children }: { id: OutputSection; count: number; children: ReactNode }) {
  const words = useWords();
  const { view: { folded }, change } = useOutputs();
  const open = !folded.includes(id);
  return (
    <section className="du-outputs-section" aria-label={words.sections[id]}>
      <Heading title={words.sections[id]} count={count} open={open} onTurn={() => change({ folded: open ? [...folded, id] : folded.filter((one) => one !== id) })} />
      {open && children}
    </section>
  );
}

/** 一次回复做的事。只有一次时不另写标题。 */
function Reply({ group, latest }: { group: OutputGroup; latest: boolean }) {
  const words = useWords();
  const { reveal, current } = useOutputs();
  const { handlers } = useOutputParts();
  const act = useActing(words.failed);
  const [chosen, choose] = useState<boolean>();
  const open = chosen ?? (latest || group.live > 0 || group.process.some(({ item }) => item.id === current?.id));
  const { turn, process, failed } = group, first = process[0]!.item;
  return (
    <li>
      <div className="du-outputs-row-line du-outputs-reply-head">
        <button type="button" className="du-outputs-row-open" data-outputs-stop aria-expanded={open} onClick={() => choose(!open)}>
          <Icon name="chevronRight" size="xs" />
          <span className="du-outputs-ellipsis">{turn?.ask ?? words.unknownTurn}</span>
          <small>{words.steps(process.length)}{failed > 0 && <b data-trouble>{words.trouble(failed)}</b>}</small>
        </button>
        <span className="du-outputs-shelf-end">{turn?.at !== undefined && <span className="du-outputs-row-time"><Timestamp at={turn.at} hint={false} /></span>}
        {turn && handlers.onReveal && <span className="du-outputs-acts"><IconButton size="xs" icon="chat" label={words.reveal} busy={act.busy === "reveal"}
          onClick={() => void act.run("reveal", async () => { if (!await reveal({ ...first, entry: turn.id, call: undefined })) throw new Error(words.notLoaded); })} /></span>}</span>
      </div>
      {act.error && <InlineMessage tone="danger" className="du-outputs-problem">{act.error}</InlineMessage>}
      {open && <OutputRows of={process} most={STEPS} last />}
    </li>
  );
}

/** 放在 OutputsProvider 里，按当前会话的查找和所选回复显示。 */
export function OutputList({ empty }: { empty?: ReactNode }) {
  const words = useWords();
  const { items, turns, view: { query, turn }, change, current } = useOutputs();
  const { waiting } = useOutputParts();
  const root = useRef<HTMLDivElement>(null);
  const { found, background, deliveries, replies } = useMemo(() => outlineOf(items, turns, { query, ...(turn === undefined ? {} : { turn }) }), [items, turns, query, turn]);
  const asked = !found && turns.find((one) => one.id === turn), alike = useApart(found ?? none);

  const stops = useStops(root, current?.id);
  const [read, keep] = useState(current?.id);
  if (current && current.id !== read) keep(current.id);

  if (!items.length && waiting) return <div className="du-outputs-list" aria-busy><Waiting rows={0} /></div>;
  // 宿主只给一句话时，照样画成空着的样子。
  if (!items.length) return <div className="du-outputs-list">{empty === undefined || typeof empty === "string" ? <Empty art="inbox" title={words.none} description={empty ?? words.noneHint} /> : empty}</div>;
  return (
    <LastRead value={read}><div ref={root} className="du-outputs-list" {...stops}>
      {asked && <p className="du-outputs-only"><span className="du-outputs-ellipsis" title={asked.ask}>{words.onlyTurn(asked.ask)}</span><TextButton onClick={() => change({ turn: undefined })}>{words.anyTurn}</TextButton></p>}
      {found && (found.length ? <section className="du-outputs-section"><p className="du-outputs-heading" role="status">{words.found(found.length)}</p><OutputRows of={found} most={50} query={query} apart={alike} /></section>
        : <Empty art="search" title={words.notFound(query.trim())} description={words.notFoundHint} actions={<TextButton onClick={() => change({ query: "" })}>{words.clearSearch}</TextButton>} />)}
      {background.length > 0 && <Section id="background" count={background.length}><OutputRows of={background} most={FILES} /></Section>}
      {deliveries.length > 0 && <Section id="delivery" count={deliveries.length}><Handed of={deliveries} /></Section>}
      {replies.length > 0 && (
        <Section id="process" count={replies.reduce((sum, group) => sum + group.process.length, 0)}>
          {replies.length === 1 ? <OutputRows of={replies[0]!.process} most={STEPS} last />
            : <ul className="du-outputs-replies"><Few all={replies} most={REPLIES} keep={(group) => group.live + group.failed > 0}>{(group) => <Reply key={group.id} group={group} latest={group === replies[0]} />}</Few></ul>}
        </Section>
      )}
    </div></LastRead>
  );
}
