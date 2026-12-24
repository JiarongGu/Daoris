import { Unreadable, type Trouble } from "./bytes.ts";
import { excel } from "./excel.ts";
import { book, letter, notebook, open, rich } from "./other.ts";
import type { Paper } from "./paper.ts";
import { pdf } from "./pdf.ts";
import { slides } from "./slides.ts";
import { word } from "./word.ts";

/// Every document the window lays out itself. Another format is one more line: the names it goes by and what turns its bytes into a paper.
const formats: [RegExp, (data: Uint8Array) => Paper][] = [
  [/\.(docx|docm|dotx)$/i, word], [/\.(xlsx|xlsm|xltx)$/i, excel], [/\.(pptx|pptm|ppsx)$/i, slides], [/\.pdf$/i, pdf],
  [/\.(odt|ods|odp|ott|ots|otp)$/i, open], [/\.epub$/i, book], [/\.rtf$/i, rich], [/\.eml$/i, letter], [/\.ipynb$/i, notebook],
];
/// Formats only the program that made them reads. The person is told what to do with one instead of being shown its bytes.
const older = /\.(doc|xls|ppt|wps|et|dps|pages|numbers|key|msg|xlsb|vsdx?|mpp|one)$/i;

const readerOf = (name: string) => formats.find(([names]) => names.test(name))?.[1];
export const isDocument = (name: string) => !!readerOf(name) || older.test(name);

export function readPaper(name: string, data: Uint8Array): { paper?: Paper; trouble?: Trouble } {
  const read = readerOf(name);
  if (!read) return { trouble: "older" };
  try { return { paper: read(data) }; }
  // A file can be broken in more ways than a reader names, and each of them means the same to the person.
  catch (error) { return { trouble: error instanceof Unreadable ? error.key : "damaged" }; }
}
