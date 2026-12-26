import type { RootProps } from "../../foundation/utils.ts";
import { useState } from "react";
import { Button } from "../../foundation/button.tsx";
import { AttachmentTray } from "../attach/AttachmentTray.tsx";
import { draftOf, sameDraft } from "../core/draft.ts";
import type { Handled, PromptAttachment, PromptDraft, PromptSource, PromptSubmission } from "../types.ts";
import { usePromptWords } from "../words.tsx";
import { Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerFoot, ComposerShelf, type ComposerProps } from "./Composer.tsx";
import { useComposer } from "./context.ts";
import "../styles/composer.css";

export interface EditComposerProps extends Pick<RootProps, "className"> {
  /** 原来的内容。 */
  draft: string | PromptDraft;
  /** 上次改到一半的内容，接着改。不给就从原来的内容开始。 */
  defaultDraft?: string | PromptDraft;
  /** 每次改动都告诉应用，好让它留住改到一半的字。 */
  onDraftChange?: ComposerProps["onDraftChange"];
  attachments?: readonly PromptAttachment[];
  onAttachmentRemove?: (id: string) => void;
  /** 与 Composer 的 onSubmit 一样，没有收下就留着。 */
  onSave: (submission: PromptSubmission) => Handled;
  onCancel: () => void;
  /** 改过以后按 Esc：先收起来，改到一半的字留给下次的 defaultDraft。不给时 Esc 和取消一样。 */
  onPutAway?: () => void;
  sources?: readonly PromptSource[];
  saveLabel?: string;
  hint?: string;
}

function Acts({ unchanged, onCancel, label }: { unchanged: boolean; onCancel: () => void; label: string }) {
  const words = usePromptWords();
  const { submit, sending, blocked } = useComposer();
  return <><Button size="sm" variant="ghost" onClick={onCancel} disabled={sending}>{words.cancel}</Button><Button size="sm" variant="solid" busy={sending} disabled={unchanged || !!blocked} onClick={() => submit()}>{label}</Button></>;
}

/** 就地修改已经说过的一句。没有改动不能保存。取消放弃改动；Esc 只收起，应用给了 onPutAway 就能留住改动。 */
export function EditComposer({ draft: original, defaultDraft = original, onDraftChange, attachments = [], onAttachmentRemove, onSave, onCancel, onPutAway, sources = [], saveLabel, hint, className }: EditComposerProps) {
  const words = usePromptWords();
  const [start] = useState(() => draftOf(original));
  const [draft, setDraft] = useState(() => draftOf(defaultDraft));
  const [count] = useState(attachments.length);
  const unchanged = sameDraft(draft, start) && attachments.length === count;
  return (
    <Composer className={className} variant="inline" draft={draft} onDraftChange={(next, meta) => { setDraft(next); onDraftChange?.(next, meta); }} attachments={attachments} label={words.editing.title}
      onSubmit={submission => {
        // 保存以后这一块会被收走；清空只在它还留着时看得见，所以原样放回。
        const result = unchanged ? false : onSave(submission);
        return result;
      }}>
      <ComposerBox>
        {attachments.length > 0 && <ComposerShelf><AttachmentTray items={attachments} {...(onAttachmentRemove ? { onRemove: onAttachmentRemove } : {})} /></ComposerShelf>}
        <ComposerEditor autoFocus sources={sources} minLines={2} maxLines={16} onKeyDown={event => { if (event.key === "Escape") { event.preventDefault(); (unchanged ? onCancel : onPutAway ?? onCancel)(); } }} />
        <ComposerBar start={<small className="du-prompt-edit-hint">{hint ?? words.editing.hint}</small>} end={<Acts unchanged={unchanged} onCancel={onCancel} label={saveLabel ?? words.editing.save} />} />
      </ComposerBox>
      <ComposerFoot />
    </Composer>
  );
}
