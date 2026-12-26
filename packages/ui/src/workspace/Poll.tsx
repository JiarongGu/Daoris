import { cx } from "../foundation/utils.ts";
import type { RootProps } from "../foundation/utils.ts";
import { fullTime, toTime } from "../foundation/format.ts";
import { useWords } from "../foundation/words.tsx";
import { relativeTime } from "../foundation/time.tsx";
import { useWorkspaceWords } from "./words.ts";
import { Input } from "../foundation/input.tsx";
import { useEffect, useId, useRef, useState } from "react";
import { Icon } from "../foundation/icon.tsx";
import { Button } from "../foundation/button.tsx";
import type { Awaitable, Person, TimeInput } from "./types.ts";
import type { PollOption } from "./pollModel.ts";
import { tallyPoll } from "./pollModel.ts";
import { AvatarStack } from "./People.tsx";
import { useAction, useNow } from "./internal/hooks.ts";
import { isComposing } from "./internal/util.ts";
import "./styles/base.css";
import { SkeletonRows } from "../foundation/loading.tsx";
import { Callout } from "../foundation/feedback.tsx";
import "./styles/lists.css";

export interface PollProps extends Pick<RootProps<HTMLElement>, "className" | "style"> {
  question: string;
  description?: string;
  options: readonly PollOption[];
  mode?: "single" | "multiple";
  maxChoices?: number;
  /** 我已经投给了谁；空数组表示还没投。票数由外面更新，组件不自行加一。 */
  value: readonly string[];
  onVote?: (ids: string[]) => Awaitable<unknown>;
  author?: Person;
  anonymous?: boolean;
  /** 什么时候能看到票数。默认投完可见，免得先看结果再跟票。 */
  reveal?: "always" | "after-vote" | "after-close";
  closesAt?: TimeInput;
  closed?: boolean;
  onClose?: () => Awaitable<unknown>;
  /** 投过票的人数，匿名多选时需要。 */
  voterCount?: number;
  /** 应投人数。 */
  eligible?: number;
  /** 至少几人投票才算数。 */
  quorum?: number;
  onAddOption?: (text: string) => Awaitable<unknown>;
  loading?: boolean;
  now?: TimeInput;
}

export function Poll({
  question, description, options, mode = "single", maxChoices, value, onVote, author, anonymous = false, reveal = "after-vote",
  closesAt, closed = false, onClose, voterCount, eligible, quorum, onAddOption, loading = false, now, className, style,
}: PollProps) {
  const { list: listed } = useWords();
  const w = useWorkspaceWords(), common = useWords(), { locale } = common;
  const id = useId();
  const at = useNow(now);
  const root = useRef<HTMLElement>(null);
  const refocus = useRef(false);
  const [changing, setChanging] = useState(false);
  const [draft, setDraft] = useState<readonly string[]>(value);
  const [adding, setAdding] = useState(false);
  const [text, setText] = useState("");
  const [asking, setAsking] = useState(false);
  const action = useAction();

  const over = closed || (closesAt !== undefined && toTime(closesAt) <= at);
  const voted = value.length > 0;
  const choosing = !over && onVote !== undefined && (!voted || changing);
  const open = reveal === "always" || over || (reveal === "after-vote" && voted);
  const tally = tallyPoll(options, mode, voterCount);
  const picked = choosing ? draft.filter((item) => options.some((option) => option.id === item)) : value;
  const full = mode === "multiple" && maxChoices !== undefined && picked.length >= maxChoices;
  const valid = quorum === undefined || tally.voters >= quorum;
  const same = picked.length === value.length && picked.every((item) => value.includes(item));

  useEffect(() => {
    if (!refocus.current) return;
    refocus.current = false;
    // 合写成一个选择器会按文档顺序取第一个，所以逐个找
    const find = (selector: string) => root.current?.querySelector<HTMLElement>(selector);
    (find("[data-poll-focus]") ?? find("fieldset input:checked") ?? find("fieldset input"))?.focus();
  }, [choosing]);

  const toggle = (option: string) => {
    if (mode === "single") setDraft([option]);
    else setDraft(picked.includes(option) ? picked.filter((item) => item !== option) : [...picked, option]);
  };
  const submit = async () => {
    if (!onVote || picked.length === 0) return;
    // 外面可能在 onVote 里就更新了 value，那时投票按钮已经消失，所以先记下要接住焦点
    refocus.current = true;
    if (await action.run("vote", () => onVote([...picked]))) setChanging(false);
    else refocus.current = false;
  };
  const addOption = async () => {
    const next = text.trim();
    if (!next || !onAddOption) return;
    if (await action.run("add", () => onAddOption(next))) {
      setText("");
      setAdding(false);
    }
  };

  const outcome = !over ? null
    : tally.votes === 0 ? w.noVotes
    : !valid ? w.tooFewVotes(tally.voters, quorum)
    : tally.leaders.length > 1 ? w.tie(listed(tally.leaders.map((option) => option.text)))
    : w.chosenOption(tally.leaders[0]?.text ?? "");

  if (loading) {
    return <section style={style} className={cx("du-workspace-root du-workspace-panel du-workspace-poll", className)}><SkeletonRows rows={4} label={w.loadingPoll} /></section>;
  }

  return (
    <section style={style} ref={root} className={cx("du-workspace-root du-workspace-panel du-workspace-poll", className)} aria-labelledby={`${id}-question`} data-over={over || undefined}>
      <header className="du-workspace-poll-head">
        <h3 id={`${id}-question`}>{question}</h3>
        {description && <p>{description}</p>}
        <div className="du-workspace-facts">
          {author && <span>{author.name} {w.startedBy}</span>}
          <span>{mode === "single" ? w.single : maxChoices ? w.chooseUpTo(maxChoices) : w.multiple}</span>
          {anonymous && <span><Icon name="eyeOff" size="sm" />{w.anonymous}</span>}
          {over ? <span data-strong="">{w.closed}</span> : closesAt !== undefined && <span title={fullTime(closesAt, locale)}>{relativeTime(closesAt, at, common)} {w.closes}</span>}
        </div>
      </header>
      {outcome && <p className="du-workspace-outcome" data-tone={valid && tally.leaders.length === 1 ? "success" : "warning"}>{outcome}</p>}
      <fieldset className="du-workspace-poll-options" disabled={action.pending === "vote"}>
        <legend className="du-foundation-hidden">{question}</legend>
        {tally.results.map(({ option, votes, share, leading }) => {
          const mine = picked.includes(option.id);
          const percent = Math.round(share * 100);
          const blocked = choosing && full && !mine;
          const inner = (
            <>
              {open && <span className="du-workspace-poll-bar" style={{ inlineSize: `${share * 100}%` }} aria-hidden="true" />}
              {choosing ? (
                <input
                  type={mode === "single" ? "radio" : "checkbox"}
                  name={`${id}-choice`}
                  checked={mine}
                  disabled={blocked}
                  onChange={() => toggle(option.id)}
                />
              ) : <span className="du-workspace-poll-mine">{mine && <Icon name="check" size="sm" />}</span>}
              <span className="du-workspace-poll-text">
                <span>{option.text}{mine && !choosing && <span className="du-foundation-hidden">{w.myVote}</span>}</span>
                {option.note && <small>{option.note}</small>}
              </span>
              {open && !anonymous && option.voters && option.voters.length > 0 && !choosing && <AvatarStack people={option.voters} max={3} size="xs" label={w.voters} />}
              {open && <span className="du-workspace-poll-votes"><b>{percent}%</b><span>{votes} {w.votes}</span></span>}
            </>
          );
          const shared = { className: "du-workspace-poll-option", "data-mine": mine || undefined, "data-leading": (over && leading && valid) || undefined };
          return choosing
            ? <label key={option.id} {...shared} data-choosing="" title={blocked ? w.chooseUpTo(maxChoices) : undefined}>{inner}</label>
            : <div key={option.id} {...shared}>{inner}</div>;
        })}
        {options.length === 0 && <p className="du-workspace-hint">{w.noOptions}</p>}
      </fieldset>
      {!over && onAddOption && (adding ? (
        <div className="du-workspace-row">
          <Input
            autoFocus
            value={text}
            aria-label={w.newOption}
            placeholder={w.writeOption}
            readOnly={action.pending === "add"}
            onChange={setText}
            onKeyDown={(event) => {
              if (isComposing(event)) return;
              if (event.key === "Enter") {
                event.preventDefault();
                void addOption();
              } else if (event.key === "Escape") {
                event.stopPropagation();
                setAdding(false);
              }
            }}
          />
          <Button size="sm" busy={action.pending === "add"} disabled={!text.trim()} onClick={() => void addOption()}>{w.addOption}</Button>
          <Button size="sm" variant="ghost" onClick={() => setAdding(false)}>{w.cancel}</Button>
        </div>
      ) : <Button size="sm" variant="ghost" icon="plus" className="du-workspace-start" onClick={() => setAdding(true)}>{w.addAnOption}</Button>)}
      {action.error && <Callout size="sm" tone="danger" live onDismiss={action.clear}>{action.error}</Callout>}
      <footer className="du-workspace-poll-foot">
        <span className="du-workspace-hint" role="status">
          {open || reveal !== "after-close"
            ? w.votedSoFar(tally.voters, eligible !== undefined ? `/${eligible}` : "", quorum !== undefined && !over && !valid ? w.neededMore(quorum - tally.voters) : "")
            : w.shownAfter}
          {mode === "multiple" && open && w.over100}
        </span>
        {asking && !over ? (
          <span className="du-workspace-row du-workspace-push" role="group" aria-label={w.confirmClose}>
            <span className="du-workspace-hint">{w.noVotesAfter}</span>
            <Button size="sm" variant="ghost" onClick={() => setAsking(false)}>{w.notYet}</Button>
            <Button size="sm" variant="solid" tone="danger" busy={action.pending === "close"} onClick={() => void action.run("close", () => onClose?.()).then((ok) => ok && setAsking(false))}>{w.closePoll}</Button>
          </span>
        ) : (
          <span className="du-workspace-row du-workspace-push">
            {!over && onClose && <Button size="sm" variant="ghost" onClick={() => setAsking(true)}>{w.closePoll}</Button>}
            {choosing && voted && <Button size="sm" variant="ghost" onClick={() => { refocus.current = true; setChanging(false); }}>{w.keepVote}</Button>}
            {choosing && <Button size="sm" variant="solid" busy={action.pending === "vote"} disabled={picked.length === 0 || (voted && same)} onClick={() => void submit()}>{voted ? w.changeVote : w.vote}</Button>}
            {!choosing && !over && onVote && (
              <Button size="sm" data-poll-focus="" onClick={() => { refocus.current = true; setDraft(value); setChanging(true); }}>{w.voteInstead}</Button>
            )}
          </span>
        )}
      </footer>
    </section>
  );
}
