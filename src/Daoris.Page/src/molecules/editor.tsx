import { useLayoutEffect, useRef, useState, type ReactNode } from "react";
import { placeOf, written, type Operation } from "../core/press.ts";
import type { Store } from "../core/store.ts";
import { say, ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { EditorFrame, Quoted } from "../atoms/editor.tsx";
import { Field } from "../atoms/field.tsx";
import { Icon } from "../atoms/icon.tsx";
import { Text } from "../atoms/text.tsx";
import { AddFiles, fileInput, Picked, type Current } from "./materials.tsx";
import { OperationFeedback, TakeBack } from "./press.tsx";

/// Whether the words of a place can go: there are some, every file is read, and nothing sent from here is still waiting for its answer.
export function ready({ actions }: Store, row: string, verb: string) {
  return written(actions.draft(row)) && !actions.busy(row, verb);
}

/// The button that sends, at the end of an editor's tools. It names what sending does here.
export function Send({ command, children, disabled, onClick }: { command: string; children: ReactNode; disabled: boolean; onClick: () => void }) {
  return <Button command={command} variant="primary" disabled={disabled} onClick={onClick}><Icon name="send" />{children}</Button>;
}

// What became of words that were on their way when the last window closed: still here and not sent, or arrived and where they went.
function Departed({ store, operation }: { store: Store; operation: Operation }) {
  const { actions } = store, { request, reply, box, displaced } = operation;
  if (!reply || reply.unsent && !displaced && !written(actions.draft(box))) return null;
  const place = placeOf(reply), close = () => actions.dismiss(request.operationId);
  return <Box layout="split" role="status">
    <Text tone={reply.unsent ? "warning" : "soft"}>{ui(reply.unsent ? "editor.unsent" : "editor.arrived")}</Text>
    <Box layout="toolbar">
      <TakeBack actions={actions} operation={operation} />
      {!reply.unsent && place && place !== request.row &&
        <Button onClick={() => { close(); void store.open({ place }); }}>{ui("editor.openArrived")}</Button>}
      <Button variant="ghost" onClick={close}>{ui(displaced ? "discard" : "dismiss")}</Button>
    </Box>
  </Box>;
}

/// Where words are written beside a list: an answer to what waits, a few words to one member of a team. Each place keeps its own draft, so a person can
/// leave in the middle of a sentence and come back to it, after a restart too, and the box of that place's own page goes on with the same words.
///
/// `verb` names the press that sends. While it is under way and once it is taken the tools say so in their own line, so the page under the words does
/// not move. A refusal stands below with what can be done about it, and so do earlier words that did not arrive, until the person takes them back or lets
/// them go.
///
/// Enter sends and Shift+Enter makes a line. Opened wide, for writing at length, Enter makes the line and Ctrl+Enter sends. Without `submit` the
/// form around it sends. Files can be picked, dropped or pasted.
export function Editor({ store, row, label, hint, lines = 1, verb, submit, files = true, current, children }: {
  store: Store; row: string; label: string; hint?: string; lines?: number; verb?: string; submit?: () => void; files?: boolean;
  current?: readonly Current[]; children?: ReactNode;
}) {
  const { actions } = store;
  const draft = actions.draft(row), { quotes = [], roomy } = draft;
  const field = useRef<HTMLTextAreaElement>(null);
  const [over, hover] = useState(false);
  const input = fileInput(store, row);
  const focus = () => field.current?.focus();
  const send = submit && (() => { if (written(actions.draft(row))) submit(); });

  // A permission takes the editor's place for a while. When it gives the place back the person is still in the middle of their sentence.
  useLayoutEffect(() => {
    const box = field.current, reading = store.reading(row);
    if (reading.writing && document.activeElement === document.body) box?.focus();
    reading.writing = undefined;
    return () => { reading.writing = document.activeElement === box || undefined; };
  }, [store, row]);
  const widen = () => { actions.edit(row, { roomy: !roomy || undefined }); focus(); };
  const removing = ui("editor.unquote");
  const departed = actions.departed(row), operation = departed ?? (verb ? actions.operation(row, verb) : undefined), refused = !!operation?.reply?.refusal;
  const state = operation && !refused && (!operation.reply ? ui(departed ? "editor.checking" : "editor.sending")
    : !departed && operation.reply.outcome && say(operation.reply.outcome));
  const told = new Set([...departed ? [departed] : [], ...refused ? [operation!] : [], ...actions.returned(row)]);
  return <><EditorFrame over={over} roomy={roomy} tall={lines > 1} drop={ui("editor.drop")}
    onDragOver={files ? event => { if (input.carries(event.dataTransfer)) { event.preventDefault(); hover(true); } } : undefined}
    onDragLeave={event => { if (!event.currentTarget.contains(event.relatedTarget as Node | null)) hover(false); }}
    onDrop={files ? event => {
      hover(false);
      if (!input.carries(event.dataTransfer)) return;
      event.preventDefault();
      event.stopPropagation();
      input.drop(event.dataTransfer);
      focus();
    } : undefined}
    onPaste={files ? input.paste : undefined}
    tools={<>
      {files && <AddFiles store={store} row={row} done={focus} />}
      <Button variant="ghost" aria-pressed={!!roomy} title={ui(roomy ? "editor.narrow" : "editor.roomy")} aria-label={ui(roomy ? "editor.narrow" : "editor.roomy")}
        onClick={widen}><Icon name={roomy ? "shrink" : "expand"} /></Button>
      {verb && <Box as="span" role="status">{state && <Text tone="caption">{state}</Text>}</Box>}
      {submit && !state && <Text tone="caption">{ui(roomy ? "editor.chord" : "newLine")}</Text>}
    </>}
    actions={children}>
    {quotes.map(({ text, from }, i) => <Quoted key={i} from={from && say(from)} removing={removing} remove={() => {
      actions.edit(row, { quotes: quotes.length > 1 ? quotes.toSpliced(i, 1) : undefined });
      focus();
    }}>{text}</Quoted>)}
    <Field multiline lines={lines} input={field} chord={roomy} label={label} hint={hint} value={draft.text}
      edit={text => actions.edit(row, { text })} submit={send} />
    {files && <Picked store={store} row={row} current={current} done={focus} />}
  </EditorFrame>{[...told].map(operation => operation.reply?.refusal
    ? <OperationFeedback key={operation.request.operationId} actions={actions} operation={operation} />
    : <Departed key={operation.request.operationId} store={store} operation={operation} />)}</>;
}
