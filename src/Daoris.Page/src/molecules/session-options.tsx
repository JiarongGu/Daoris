import { useState } from "react";
import type { Row } from "../gen/views.ts";
import { sessionEdits, type Actions } from "../core/press.ts";
import { ui } from "../core/translate.ts";
import { Box } from "../atoms/box.tsx";
import { Button } from "../atoms/button.tsx";
import { Field } from "../atoms/field.tsx";
import { Feedback } from "./press.tsx";

const optionEdits = sessionEdits.filter(name => name !== "seen");

export function SessionOptions({ row, actions }: { row: Row; actions: Actions }) {
  const nav = row.navigation!;
  const button = (verb: "pin" | "unpin" | "archive" | "unarchive" | "mute" | "unmute" | "unread" | "seen") =>
    <Button disabled={actions.busy(row.id, verb)}
      onClick={() => void actions.run(row.id, nav.position, verb, { mark: nav.marked })}>{ui(`press.${verb}`)}</Button>;
  return <Box layout="panel">
    <Box layout="toolbar">
      {button(nav.pinned ? "unpin" : "pin")}
      {button(nav.unread ? "seen" : "unread")}
      {button(nav.archived ? "unarchive" : "archive")}
      {button(nav.muted ? "unmute" : "mute")}
    </Box>
    <Edit key={"name/" + nav.name} row={row} actions={actions} name="rename" value={nav.name} />
    <Edit key={"group/" + nav.group} row={row} actions={actions} name="group" value={nav.group} />
    <Feedback actions={actions} row={row.id} names={optionEdits} />
  </Box>;
}

function Edit({ row, actions, name, value = "" }: { row: Row; actions: Actions; name: "rename" | "group"; value?: string }) {
  const [text, edit] = useState(value);
  const save = () => { if (text !== value) void actions.run(row.id, row.version, name, { text }); };
  return <Box layout="toolbar">
    <Field label={ui(`press.${name}`)} value={text} edit={edit} submit={save} />
    <Button disabled={text === value || actions.busy(row.id, name)} onClick={save}>{ui("save")}</Button>
  </Box>;
}
