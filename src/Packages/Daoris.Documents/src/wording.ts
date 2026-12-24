/// What a reader has to say that a file holds only as its structure: which page this is, whose comment, who a letter is from. The document names it and whoever
/// shows the document words it, so the same file gives the same document in every language. The last five name a callout that has no title of its own.
export type Label = "page" | "comment" | "picture" | "letter" | "from" | "to" | "cc" | "date" | "attached" | "note" | "tip" | "important" | "warning" | "caution";
/// The words for a label. `value` is the number of a page or the author of a comment, where the file gives one.
export type Wording = (label: Label, value?: string) => string;

const names: Record<Label, string> = { page: "Page", comment: "Comment", picture: "picture not shown", letter: "Letter", from: "From", to: "To", cc: "Cc", date: "Date", attached: "Attached",
  note: "Note", tip: "Tip", important: "Important", warning: "Warning", caution: "Caution" };
/// The words used where a caller gives none: what is handed to an agent, or compared, stays the same whatever the window speaks.
export const english: Wording = (label, value) => names[label] + (!value ? "" : label === "comment" ? " by " + value : " " + value);
