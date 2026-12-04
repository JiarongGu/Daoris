type Form = { initial?: string | undefined; pickNames?: boolean | undefined; pick?: string | undefined; field?: string };

/// What a form's field holds before the owner types: the words they typed (even none, once they cleared it), else what the form was given to start from. A pick's title
/// is never put here: it is a default the box shows (`defaultWords`), so what the owner types is never added to it.
export function startingWords(form: Form, typed: string | undefined): string {
  if (typed !== undefined) return typed;
  return form.pickNames ? "" : form.initial ?? "";
}

/// The default of a field where the form says its pick names it (an account's name is its agent's until the owner gives one): the picked choice's title, shown as the
/// box's placeholder and sent when the box is left empty.
export function defaultWords(form: Form, pickedTitle: string | undefined): string {
  return form.pickNames ? pickedTitle ?? "" : "";
}

/// The words a send carries for the field: what the owner typed, else the default.
export function sentWords(form: Form, typed: string | undefined, pickedTitle: string | undefined): string {
  const words = startingWords(form, typed);
  return words.trim() === "" ? defaultWords(form, pickedTitle) : words;
}

/// What the composer holds once a send is accepted: the words are cleared and the pick stays, so the next words go where the last went.
export function afterSend(form: Form, values: Record<string, string>): Record<string, string> {
  const key = form.pick;
  return key !== undefined && values[key] !== undefined ? { [key]: values[key] } : {};
}
