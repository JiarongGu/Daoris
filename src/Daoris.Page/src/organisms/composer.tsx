import { useState, type KeyboardEvent } from "react";
import type { RowAction } from "../gen/contract.ts";
import { composing } from "../core/keys.ts";
import { afterSend, formPayload, pickedOf, startingWords } from "../core/forms.ts";
import { addressOf } from "../core/router.ts";
import { say, show, ui } from "../core/translate.ts";
import { useFolderPicker } from "../core/dialogs.ts";
import { toast, toastNotice } from "../core/toasts.ts";
import { revealMade } from "../core/shown.ts";
import { usePress, useRow } from "../core/views.tsx";
import { Box } from "../atoms/box.tsx";
import { Button, Link } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Text } from "../atoms/text.tsx";
import { ActButton } from "../molecules/act-button.tsx";
import { Note } from "../molecules/note.tsx";
import { Pick } from "../molecules/pick.tsx";
import "./composer.css";

/// One box that takes the owner's words, laid out as the row's form says: the field its words fill (with its label and how many lines it grows to), a row under it
/// with the one of the row's children to pick (named by the payload key it fills) as chips, a folder press where the row takes a folder, and the form's act as the
/// send press, and any other act the row offers beside it (the account form's second home) sent with the same words through the same press and the same note. The row's unit judges every press; this only lays out where the owner's words are written. Enter sends and Shift+Enter breaks a line; a key pressed
/// while a composition (an input method's) is open never sends. The first of the row's children is the pick until the owner picks another (the ask composer's first door is the assistant). A refusal is said under the box and the words stay; accepted, the box clears. A titled form
/// (`titled`, which its unit sets) draws the row's title over the field, where the title is the one name of what the field is for. A confidential form's field is masked, starts empty, and is
/// emptied however the send ends, so what the owner gave never stays on the page; the browser's own eye shows it to the owner typing. Drawn `alone` (inside a card that draws
/// the row's acts and detail itself: an account's key), it draws its field, its send and its refusal, and no other act of the row.
export function Composer({ id, alone = false }: { id: string; alone?: boolean }) {
  const row = useRow(id);
  const press = usePress();
  const folders = useFolderPicker();
  const [values, setValues] = useState<Record<string, string>>({});
  const [refusal, setRefusalNow] = useState("");
  const [opens, setOpens] = useState("");   // the place a refusal names, where it names one: offered beside it
  const setRefusal = (text: string, place = "") => { setRefusalNow(text); setOpens(place); };
  const form = row?.form;
  if (!row || !form) return null;
  const set = (key: string, value: string) => { setValues((was) => ({ ...was, [key]: value })); if (refusal) setRefusal(""); };   // what was refused is mended or changed: the refusal is old
  const words = form.confidential ? values[form.field] ?? "" : startingWords(form, values[form.field]);
  const picked = pickedOf(form, row.children, values);   // until the owner picks another, the first door
  // The one press of every act of this form, the send and the others alike: a refusal is the one note. An act that takes the owner's words (the send, the urgent send, an account's second home) carries them and, accepted, clears them with the old refusal; any other act of the row (finish, stop) carries none and leaves them.
  const submit = async (act: RowAction) => {
    const takes = act.needs || act === form.send || act === form.urgent;
    try {
      const reply = await press(row.id, act.verb, row.version, takes ? formPayload(form, row.children, words, values) : undefined);
      setRefusal(reply.refusal ? ui("page.refused", { words: say(reply.refusal) }) : "", reply.refusal?.args?.opens ?? "");
      if (!reply.refusal && takes) {
        setValues(afterSend(form, values));
        if (reply.notice) toastNotice(reply.notice);
        else toast("ok", ui("composer.sent", { act: say(act.label) }));
      }
      if (!reply.refusal) revealMade(reply);   // what the send made (the session the words opened) is opened by the window: the one rule for every act that makes a place
    } catch { setRefusal(ui("page.refused", { words: ui("page.unreachable") })); }
    finally { if (takes && form.confidential) set(form.field, ""); }
  };
  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key !== "Enter" || e.shiftKey || composing(e.nativeEvent)) return;
    e.preventDefault();
    void submit(form.send);
  };
  const folder = form.folder;
  // A form that gathers a few words (a repository's) is steps in order, each with its visible label and a box to type in; the chat box (more than one line) keeps its words bare inside its one edge.
  const steps = form.lines === 1 && !form.titled && !form.confidential;
  const star = form.required ? " *" : "";
  const field = form.lines > 0 ? <Field bare={!steps} confidential={form.confidential} label={say(form.fieldLabel)} value={words} lines={form.lines} onChange={(v) => set(form.field, v)} onKeyDown={onKeyDown} invalid={steps && !!form.required && refusal !== "" && words.trim() === ""} /> : null;
  const pick = form.pick && form.pickLabel ? <Pick label={say(form.pickLabel)} ids={row.children} picked={picked} onPick={(v) => set(form.pick!, v)} /> : null;
  const inputs = form.fields?.map((input) => {
    const label = say(input.label);
    const onChange = (value: string) => set(input.field, value);
    return <Box key={input.field} className="composer-input">
      <Text tone="faint">{label}{input.required ? " *" : ""}</Text>
      {input.choices
        ? <Pick label={label} ids={input.choices} picked={pickedOf({ pick: input.field }, input.choices, values)} onPick={onChange} />
        : <Field label={label} value={values[input.field] ?? ""} onChange={onChange} onKeyDown={onKeyDown} />}
    </Box>;
  });
  const choose = folder && folders.can ? (
    <>
      <Button size="sm" onClick={async () => { const chosen = await folders.pick(); if (chosen) set(folder, chosen); }}>{ui("composer.choose-folder")}</Button>
      {values[folder] ? <Text tone="faint">{values[folder]}</Text> : null}
    </>
  ) : null;
  const send = (
    <Box className="composer-send">
      {alone ? null : row.acts.map((act) => <ActButton key={act.verb} act={act} primary={false} press={() => submit(act)} />)}
      {form.urgent ? <ActButton act={form.urgent} primary={false} press={() => submit(form.urgent!)} /> : null}
      <ActButton act={form.send} primary press={() => submit(form.send)} />
    </Box>
  );
  return (
    <Box as="section" className={`composer${steps ? " steps" : ""}`} label={show(row.title)}>
      {form.titled || (steps && !form.fields?.length) ? <Text>{show(row.title)}</Text> : null}
      {inputs}
      {steps ? (
        <>
          {pick ? <><Text tone="faint">{say(form.pickLabel!)}{star}</Text>{pick}</> : null}
          {field ? <><Text tone="faint">{say(form.fieldLabel)}{star}</Text>{field}</> : null}
          {choose ? <Box className="composer-row">{choose}</Box> : null}
          <Box className="composer-row">{send}</Box>
        </>
      ) : (
        <>
          {field}
          <Box className="composer-row">{pick ? <Text tone="faint">{say(form.pickLabel!)}</Text> : null}{pick}{choose}{send}</Box>
        </>
      )}
      {row.detail && !alone ? <Text tone="faint">{show(row.detail)}</Text> : null}
      <Note tone="fail">{refusal ? <>{refusal}{opens ? <> <Link href={addressOf(opens)}>{ui("composer.go", { place: opens === "settings/accounts" ? ui("place.accounts") : opens === "settings/repositories" ? ui("place.repositories") : opens })}</Link></> : null}</> : null}</Note>
    </Box>
  );
}
