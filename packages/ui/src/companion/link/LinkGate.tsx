import type { RootProps } from "../../foundation/utils.ts";
import { useId, useState, type ReactNode } from "react";
import { Button, Checkbox, cx, Icon, InlineMessage, Spinner, useActing } from "../base.ts";
import type { LinkReading } from "../core/link.ts";
import type { Handled, SessionRef } from "../types.ts";
import { useCompanionWords } from "../words.tsx";
import { SessionFace } from "./SessionReturn.tsx";
import "./link.css";

export interface LinkGateProps extends RootProps<HTMLElement> {
  /** 宿主读出来的结果。读不懂时直接说是哪一种不对。 */
  reading: LinkReading;
  /** checking 正在找；ask 找到了，等人答应；missing 没有；elsewhere 在另一台设备上；opening 正在打开。 */
  state?: "checking" | "ask" | "missing" | "elsewhere" | "opening";
  /** 找到的会话。标题一定用自己这边存着的，不用链接里写的。 */
  session?: SessionRef;
  /** 会话在哪里，例如另一台设备的名字。 */
  place?: string;
  /** 答应打开。draft 是要放进输入框的文字，不要就是 null；由宿主放进去，不能替人发送。 */
  onOpen: (choice: { draft: string | null }) => Handled;
  /** 会话不在时，拿链接里的文字新开一个。 */
  onNew?: (draft: string) => Handled;
  /** 会话不在时，去找别的。 */
  onFind?: () => void;
  onCancel: () => void;
}

/**
 * 从别的应用来的链接，先问一声。谁都能写一个链接，所以来源只算自称，带来的文字全部摆出来，
 * 并且只进输入框。放在小窗的正文或对话框里用。
 */
export function LinkGate({ reading, state = "ask", session, place, onOpen, onNew, onFind, onCancel, className, style, ref }: LinkGateProps) {
  const words = useCompanionWords();
  const id = useId();
  const acting = useActing(words.failed);
  // 换了一个链接，上次的选择不能带过来。
  const [without, setWithout] = useState<LinkReading>();
  const link = reading.ok ? reading.link : undefined;
  const draft = link?.draft;
  const bring = without !== reading;
  const opening = state === "opening" || acting.busy !== undefined;
  const cancel = <Button size="sm" variant="ghost" onClick={onCancel}>{reading.ok ? words.cancel : words.close}</Button>;
  let title: string;
  let body: ReactNode;
  let acts: ReactNode;
  if (!link) {
    title = words.link.faults[reading.ok ? "malformed" : reading.fault];
    acts = cancel;
  } else if (state === "checking") {
    title = words.link.checking;
    acts = cancel;
  } else if (state === "missing" || state === "elsewhere") {
    title = state === "missing" ? words.link.missing : words.link.elsewhere;
    body = <p className="du-companion-link-note">{state === "missing" ? words.link.missingDetail : place}</p>;
    acts = (
      <>
        {draft && onNew && <Button size="sm" variant="solid" icon="plus" busy={acting.busy === "new"} onClick={() => { void acting.run("new", () => onNew(draft)); }}>{words.link.newInstead}</Button>}
        {onFind && <Button size="sm" icon="search" onClick={onFind}>{words.link.find}</Button>}
        {cancel}
      </>
    );
  } else {
    title = words.link.asking;
    body = session && <SessionFace session={session} />;
    acts = (
      <>
        <Button size="sm" variant="solid" busy={opening} busyLabel={words.link.opening} onClick={() => { void acting.run("open", () => onOpen({ draft: draft && bring ? draft : null })); }}>{words.link.open}</Button>
        {!opening && cancel}
      </>
    );
  }
  return (
    <section style={style} ref={ref} aria-labelledby={id} aria-busy={state === "checking" || opening || undefined} data-state={link ? state : "invalid"} className={cx("du-companion-link", "du-companion-link-gate", className)}>
      <header>
        {link && state === "checking" ? <Spinner size="lg" /> : <Icon name={link && (state === "ask" || state === "opening") ? "link" : "alert"} size="lg" />}
        <div role="status"><h3 id={id}>{title}</h3>{link && <span>{link.from ? words.link.from(link.from) : words.link.outside}</span>}</div>
      </header>
      {body}
      {draft && state !== "checking" && (
        <div className="du-companion-link-draft">
          <span id={`${id}-draft`}>{words.link.draft}</span>
          <blockquote tabIndex={0} aria-labelledby={`${id}-draft`}>{draft}</blockquote>
          {(state === "ask" || state === "opening") && <Checkbox checked={bring} disabled={opening} onChange={(on) => setWithout(on ? undefined : reading)} label={words.link.withDraft} description={words.link.draftNote} />}
        </div>
      )}
      <div className="du-companion-link-acts">{acts}</div>
      {acting.error && <InlineMessage tone="danger">{acting.error}</InlineMessage>}
    </section>
  );
}
