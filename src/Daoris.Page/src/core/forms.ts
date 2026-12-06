type Input = { field: string; choices?: readonly string[] };
type Form = { initial?: string | undefined; pick?: string | undefined; field?: string; fields?: readonly Input[] };

/// What a form's field holds before the owner types: the words they typed (even none, once they cleared it), else what the form was given to start from.
export function startingWords(form: Form, typed: string | undefined): string {
  return typed !== undefined ? typed : form.initial ?? "";
}

/// The choice a form's pick names: the one the owner made, else the first of the form's choices (the assistant, on the ask composer), so a fresh ask has a door. None where the form picks nothing.
export function pickedOf(form: Form, choices: readonly string[], values: Record<string, string>): string | undefined {
  return form.pick === undefined ? undefined : values[form.pick] ?? choices[0];
}

/// The fields a composer sends, including the first choice where the owner has yet to pick one.
export function formPayload(form: Form & { field: string }, choices: readonly string[], words: string, values: Record<string, string>): Record<string, string> {
  const payload = { ...values, [form.field]: words };
  const picked = pickedOf(form, choices, values);
  if (form.pick !== undefined && picked !== undefined) payload[form.pick] = picked;
  for (const input of form.fields ?? []) {
    const value = input.choices ? pickedOf({ pick: input.field }, input.choices, values) : values[input.field] ?? "";
    if (value !== undefined) payload[input.field] = value;
  }
  return payload;
}

/// What the composer holds once a send is accepted: the words are cleared and the picks stay, so the next words go where the last went.
export function afterSend(form: Form, values: Record<string, string>): Record<string, string> {
  const kept: Record<string, string> = {};
  const picks = [form.pick, ...(form.fields ?? []).filter((field) => field.choices).map((field) => field.field)];
  for (const key of picks) if (key !== undefined && values[key] !== undefined) kept[key] = values[key];
  return kept;
}
