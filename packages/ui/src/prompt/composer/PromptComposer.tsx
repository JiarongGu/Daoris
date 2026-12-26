/*
  拼好的一整条输入栏。每样能力是一个可选的属性：给了就出现，不给就没有这块界面，也没有它的快捷键。
  排法不合用时，直接用 Composer、ComposerBox、ComposerEditor、ComposerBar 自己摆，零件是同一批。
*/
import type { RootProps } from "../../foundation/utils.ts";
import { isValidElement, useEffect, useRef, useState, type ReactNode } from "react";
import { IconButton } from "../../foundation/Button.tsx";
import { GlyphDrawing } from "../../foundation/Icon.tsx";
import { AttachmentTray, type AttachmentTrayProps } from "../attach/AttachmentTray.tsx";
import { ContextGauge, type ContextGaugeProps } from "../../context/window/ContextGauge.tsx";
import { QuoteStrip, type QuoteStripProps } from "../attach/QuoteStrip.tsx";
import { Layer } from "../core/Layer.tsx";
import type { PromptEditorProps } from "../editor/PromptEditor.tsx";
import { PromptChip, type PromptChipProps } from "../parts/Chip.tsx";
import { BudgetPicker, type BudgetControlProps } from "../pickers/BudgetPicker.tsx";
import { RunPicker, type RunPickerProps } from "../pickers/ModelPicker.tsx";
import { PermissionPicker, type PermissionPickerProps } from "../pickers/PermissionPicker.tsx";
import { RecipientLine, type RecipientLineProps } from "../pickers/RecipientPicker.tsx";
import { ToolMenu } from "../pickers/ToolMenu.tsx";
import { PromptQueue, type PromptQueueProps } from "../queue/PromptQueue.tsx";
import { ComposerSwitch } from "../request/RequestDock.tsx";
import { PromptHistory, type PromptHistoryProps } from "../suggest/History.tsx";
import { PromptLibrary, type PromptLibraryProps } from "../suggest/Library.tsx";
import { ShortcutSheet } from "../suggest/ShortcutSheet.tsx";
import type { LevelSource, ToolEntry, VoiceState } from "../types.ts";
import { DictateButton, DictationPanel } from "../voice/Dictation.tsx";
import { VoiceCall, type VoiceCallProps } from "../voice/VoiceCall.tsx";
import { usePromptWords } from "../words.tsx";
import { Composer, ComposerBar, ComposerBox, ComposerEditor, ComposerFoot, ComposerMode, ComposerShelf, type ComposerEditorProps, type ComposerProps } from "./Composer.tsx";
import { useComposer, useComposerKey } from "./context.ts";
import { SendControl, type SendControlProps } from "./SendControl.tsx";
import "../styles/composer.css";

export interface DictationCapability {
  state: VoiceState;
  levels?: LevelSource;
  onStart: () => void;
  /** 给了就能按住说话。 */
  onRelease?: () => void;
  onDiscard: () => void;
  /** 采用的字会放到光标处，这里再通知一声，让应用把状态收回未开始。 */
  onAccept: (text: string) => void;
  onPause?: () => void;
  onResume?: () => void;
  onFinish?: () => void;
  onRetry?: () => void;
  unavailable?: string;
}

/** 通话按钮上的声波。只有这里用得上，笔画就留在这里。 */
const wave = "M3.5 8.5v3M7 5.5v9M10.5 3v14M14 6.5v7M17 8.5v3";

export interface PromptComposerProps extends Omit<ComposerProps, "children">, Pick<PromptEditorProps, "placeholder" | "sources" | "ghost" | "onGhostAccept" | "autoFocus" | "onTokenPress">, Pick<ComposerEditorProps, "onLongText" | "longText">, Pick<RootProps, "style" | "ref"> {
  /** 附件上的动作。附件本身用 attachments 给。 */
  attach?: Omit<AttachmentTrayProps, "items">;
  /** 引用上的动作。引用本身用 quotes 给。 */
  quote?: Omit<QuoteStripProps, "quotes">;
  to?: RecipientLineProps;
  /** 加号菜单里的内容。能收文件时，第一项自动是添加文件。 */
  tools?: readonly ToolEntry[];
  run?: RunPickerProps;
  budget?: BudgetControlProps;
  permission?: PermissionPickerProps;
  context?: ContextGaugeProps;
  dictation?: DictationCapability;
  /** 正在进行的通话，显示成输入框上面的一条。 */
  call?: VoiceCallProps;
  /** 没写东西时，发送的位置换成通话按钮。 */
  onCall?: () => void;
  send?: SendControlProps;
  queue?: PromptQueueProps;
  /** 上下键翻旧话，Ctrl+R 打开整个列表。 */
  history?: Omit<PromptHistoryProps, "onSelect">;
  library?: Omit<PromptLibraryProps, "onUse">;
  /** Ctrl+/ 看快捷键，默认有。 */
  shortcuts?: boolean;
  notice?: ReactNode;
  request?: ReactNode;
  requestKey?: string;
  /** 加在左边的几枚：任务字段、语气、自己的按钮。 */
  start?: ReactNode;
  /** 加在右边、发送前面的几枚：交给谁做。 */
  end?: ReactNode;
  /** 文字上面再放一行，例如任务字段。 */
  header?: ReactNode;
  footer?: ReactNode;
  /** 跟在 foot 后面的说明，放不下另起一行，总是写全。 */
  footNote?: ReactNode;
  footEnd?: ReactNode;
}

type Panel = "history" | "library" | "shortcuts";

function Inside(props: PromptComposerProps) {
  const { attach, quote, to, tools, run, budget, permission, context, dictation, call, onCall, send, queue, history, library, shortcuts = true, notice, start, end, header, footer, footNote, footEnd, placeholder, sources, ghost, onGhostAccept, autoFocus, onTokenPress, onLongText, longText } = props;
  const words = usePromptWords();
  const composer = useComposer();
  const { variant, attachments, quotes, disabled, pickFiles, editor, box, mode } = composer;
  const [panel, setPanel] = useState<Panel>();
  const [tall, setTall] = useState(false);
  const compact = variant === "compact";
  const calling = call !== undefined && call.state.phase !== "off";
  const speaking = dictation !== undefined && dictation.state.phase !== "off";
  const long = composer.length > 420 || composer.draft.some(part => typeof part === "string" && part.split("\n").length > 7);

  useComposerKey("mod+r", history ? () => setPanel("history") : undefined);
  useComposerKey("mod+/", shortcuts ? () => setPanel("shortcuts") : undefined);
  // 听写收起以后接着打字。
  const spoke = useRef(speaking);
  useEffect(() => { if (spoke.current && !speaking) editor.current?.focus(); spoke.current = speaking; }, [speaking, editor]);

  const extra: ToolEntry[] = [
    ...(library ? [{ id: "du-library", label: words.library.title, icon: "bookmark", onSelect: () => setPanel("library") } as const] : []),
    ...(history ? [{ id: "du-history", label: words.history.title, icon: "history", shortcut: "mod+r", onSelect: () => setPanel("history") } as const] : []),
  ];
  const own: ToolEntry[] = pickFiles ? [{ id: "du-files", label: words.attach.pick, icon: "attach", onSelect: () => pickFiles() }] : [];
  const given = tools ?? [];
  const entries: ToolEntry[] = [...own, ...given, ...(extra.length && (own.length || given.length) ? [{ type: "line", id: "du-line" } as const] : []), ...extra];
  const shut = () => { setPanel(undefined); editor.current?.focus(); };
  const shelf = !!to || !!header || quotes.length > 0 || attachments.length > 0 || !!mode;
  const compactStart = !start || (isValidElement<PromptChipProps>(start) && start.type === PromptChip && start.props.bare);

  return (
    <>
      {notice}
      {queue && <PromptQueue {...queue} />}
      {calling && <div className="du-prompt-call-slot"><VoiceCall variant="bar" {...call} /></div>}
      <ComposerBox data-speaking={speaking || undefined}
        data-line={variant === "dock" && !speaking && !long && !tall && compactStart && !permission && !budget && !run && !end || undefined}>
        {shelf && (
          <ComposerShelf>
            {to && <RecipientLine {...to} />}
            {header}
            {quotes.length > 0 && <QuoteStrip quotes={quotes} {...quote} />}
            {attachments.length > 0 && <AttachmentTray items={attachments} {...attach} />}
            <ComposerMode />
          </ComposerShelf>
        )}
        <ComposerEditor {...{ sources: sources ?? [], ghost, history: history?.records ?? [], ...(placeholder === undefined ? {} : { placeholder }), ...(onGhostAccept ? { onGhostAccept } : {}), ...(onTokenPress ? { onTokenPress } : {}), ...(onLongText ? { onLongText } : {}), ...(longText ? { longText } : {}), ...(autoFocus ? { autoFocus } : {}), ...(tall ? { minLines: 12, maxLines: 24 } : {}) }} />
        {(long || tall) && !speaking && !compact && <span className="du-prompt-enlarge"><IconButton size="xs" icon={tall ? "shrink" : "expand"} label={tall ? words.editor.shrink : words.editor.enlarge} onClick={() => { setTall(!tall); editor.current?.focus(); }} /></span>}
        <ComposerBar
          start={<>
            {entries.length > 0 && <ToolMenu entries={entries} disabled={disabled} />}
            {permission && <PermissionPicker {...permission} disabled={permission.disabled ?? disabled} />}
            {budget && <BudgetPicker {...budget} disabled={disabled} />}
            {start}
          </>}
          end={<>
            {context && <ContextGauge {...context} />}
            {run && <RunPicker {...run} disabled={run.disabled ?? disabled} />}
            {end}
            {dictation && <DictateButton onStart={dictation.onStart} {...(dictation.onRelease ? { onRelease: dictation.onRelease } : {})} unavailable={disabled ? words.voice.problems.unsupported : dictation.unavailable} />}
            <SendControl {...send} {...(onCall && !calling && !disabled ? { idle: <IconButton round variant="solid" tone="neutral" icon={<GlyphDrawing glyph={wave} size="lg" />} label={words.voice.call} onClick={onCall} /> } : {})} />
          </>} />
        {speaking && <DictationPanel state={dictation.state} {...(dictation.levels ? { levels: dictation.levels } : {})} onDiscard={dictation.onDiscard} onAccept={text => { editor.current?.insert(text, "voice"); dictation.onAccept(text); }}
          {...(dictation.onPause ? { onPause: dictation.onPause } : {})} {...(dictation.onResume ? { onResume: dictation.onResume } : {})} {...(dictation.onFinish ? { onFinish: dictation.onFinish } : {})} {...(dictation.onRetry ? { onRetry: dictation.onRetry } : {})} />}
        <Layer open={panel !== undefined} onClose={() => setPanel(undefined)} anchor={box} label={panel ? words[panel].title : ""} width="anchor" maxHeight={420}>
          {panel === "history" && history ? <PromptHistory {...history} onSelect={draft => { composer.setDraft(draft, "recall"); shut(); }} />
            : panel === "library" && library ? <PromptLibrary {...library} onUse={text => { editor.current?.insert(text); shut(); }} />
            : panel === "shortcuts" ? <ShortcutSheet sendKey={composer.sendKey} has={{ sources: (sources ?? []).map(source => source.trigger), history: !!history, permission: !!permission, stop: !!composer.stop }} /> : null}
        </Layer>
      </ComposerBox>
      <ComposerFoot description={footNote} end={footEnd}>{footer}</ComposerFoot>
    </>
  );
}

export function PromptComposer(props: PromptComposerProps) {
  const { request, requestKey, attach, quote, to, tools, run, budget, permission, context, dictation, call, onCall, send, queue, history, library, shortcuts, notice, start, end, header, footer, footNote, footEnd, placeholder, sources, ghost, onGhostAccept, autoFocus, onTokenPress, onLongText, longText, ...composer } = props;
  const whole = <Composer {...composer}><Inside {...props} /></Composer>;
  return <ComposerSwitch style={props.style} ref={props.ref} request={request} {...(requestKey === undefined ? {} : { requestKey })}>{whole}</ComposerSwitch>;
}
