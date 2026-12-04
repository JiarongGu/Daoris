/// What a form's field holds before the owner types: the words they typed (even none, once they cleared it), else where the form says its pick names the field (an account's
/// name starts as its agent's) the picked choice's title, else what the form was given to start from.
export function startingWords(form: { initial?: string | undefined; pickNames?: boolean | undefined }, typed: string | undefined, pickedTitle: string | undefined): string {
  if (typed !== undefined) return typed;
  return form.pickNames ? pickedTitle ?? "" : form.initial ?? "";
}
