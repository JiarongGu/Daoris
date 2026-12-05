type Form = { initial?: string | undefined; pick?: string | undefined; field?: string };

/// What a form's field holds before the owner types: the words they typed (even none, once they cleared it), else what the form was given to start from.
export function startingWords(form: Form, typed: string | undefined): string {
  return typed !== undefined ? typed : form.initial ?? "";
}

/// The choice a form's pick names: the one the owner made, else the first of the form's choices (the assistant, on the ask composer), so a fresh ask has a door. None where the form picks nothing.
export function pickedOf(form: Form, choices: readonly string[], values: Record<string, string>): string | undefined {
  return form.pick === undefined ? undefined : values[form.pick] ?? choices[0];
}

/// What the composer holds once a send is accepted: the words are cleared and the pick stays, so the next words go where the last went.
export function afterSend(form: Form, values: Record<string, string>): Record<string, string> {
  const key = form.pick;
  return key !== undefined && values[key] !== undefined ? { [key]: values[key] } : {};
}
