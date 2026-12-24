# @daoris/documents

Reads and writes the documents people hand to one another: Word, Excel, PowerPoint, PDF, OpenDocument, e-books, rich text,
saved mail, notebooks and Markdown. Every format becomes one model, a `Paper`, and each use of it is written once: the words an
agent reads, a preview, a comparison, or a file saved in another format. It is also the one place that says what Markdown means,
in a message as in a file.

It runs in a browser and in Node 26. It has no dependencies, opens no network connection, starts no program and draws
nothing. It imports neither React nor anything else of Daoris.

## Give an agent the words of a document

```ts
import { readFile } from "node:fs/promises";
import { isDocument, readPaper, textOf } from "@daoris/documents";

const name = "prices.xlsx";
if (isDocument(name)) {
  const { paper, trouble } = readPaper(name, await readFile(name));
  if (paper) console.log(textOf(paper), paper.missing);
  else console.log(trouble);   // "locked", "damaged" or "older"
}
```

`readPaper` picks the reader by the name's extension and never throws for a bad file. `isDocument` is also true of formats only
their own program can read, such as `.doc` and `.key`. `readPaper` answers those with `older`.

`textOf` gives Markdown. Each page stands under its number, and each sheet under its name where there is more than one. Hidden sheets are
left out. `paper.missing` names what the reader could not show, such as a chart or rows past the first 50,000. Pass it along with
the words, so nobody takes a gap for the author's.

## What a `Paper` holds

| Part | From | Keeps |
| --- | --- | --- |
| `flow` | docx, odt, epub, rtf, eml, ipynb | A `DocumentContent`, as below: headings, lists, footnotes, comments, pictures, tracked changes as `added` and `removed`, and tables whose cells span rows and columns |
| `sheets` | xlsx, ods | Values as shown, numbers, formulas, merged cells, hidden sheets |
| `leaves` | pptx, pdf, odp | Each page's words in reading order, and the place of every part of it for drawing. Speaker notes from pptx and odp |

`title`, `author` and `missing` are there where the file gives them.

## Markdown

```ts
import { filed, parseMarkdown, spoken, toMarkdown } from "@daoris/documents";

parseMarkdown(message, spoken);   // what someone said: a line they broke is a line
parseMarkdown(file, filed);       // a file: its lines may only be wrapped
parseMarkdown(article);           // written for this package: formulas, highlights, citations and safe HTML too
```

Each gives a `DocumentContent`: its `blocks`, and the `footnotes` its words point at. Every heading, paragraph, cell and passage of code
has an id that stays the same while the text grows, so an outline, a comment and a search can name a place. `streaming` reads a text that
is still being written, and closes what its last line left open.

All three know the ordinals `1.`, `1)` and `1、`, task lists, tables, `> [!NOTE]` callouts, fences, reference links and footnotes. A footnote is
an inline `{ type: "footnote", id }` and an entry in `footnotes`. It is never a link and has no address. In `spoken` and `filed` words, a `[^x]`
that nobody defines stays the text it is, because it is as likely a pattern as a note.

`parseInline` reads one line, `plainText` and `markdownText` give the words without their marks, `previewText` gives how a text begins, and
`article` leaves out the settings some writers keep above a file. `toMarkdown` and `inlineMarkdown` write the model back. `mapLeaves` changes
its words and keeps every block it did not touch. `worded` puts what a reader says of the file into a language.

This package draws nothing. `@daoris/ui` draws a `DocumentContent` with React.

## In the reader's language

A document has things to say that its file holds only as structure: which page this is, whose comment, who a letter is from. The model
keeps these as `{ type: "label", label, value }` and never as words, so one file gives one model everywhere. Whoever shows or saves the
document may pass a `Wording`. Without one the words are English and never change. Use that for an agent and for comparing versions.

```ts
import { textOf, type Wording } from "@daoris/documents";

const chinese: Wording = (label, value) => label === "page" ? `第 ${value} 页` : label;
textOf(paper, chinese);
```

## Save in another format

| Function | Gives |
| --- | --- |
| `toWord(flowOf(paper), wording?)` | A `.docx` with real headings, lists, tables, footnotes and pictures, as bytes |
| `toExcel(paper.sheets)` | An `.xlsx` with numbers as numbers and the first row kept in sight, as bytes |
| `toCommas(values(sheet))` | One sheet as `.csv` text that a spreadsheet opens as UTF-8 |
| `toPage(flowOf(paper), title, wording?)` | A web page that stands alone |
| `textOf(paper, wording?)` | Markdown |

A tracked change is saved to Word as underlined or struck words, not as a change someone can accept.

`toWord` and `toPage` take any `DocumentContent`, so Markdown is saved the same way: `toWord(parseMarkdown(file, filed))`. `base64`, `unbase64`,
`imageType` and `column` are the helpers the readers themselves use.

## Work on it

Nothing else in the repository has to be built for this, and the tests need nothing installed.

```sh
node --test src
npm ci
npm run typecheck
npm run build
npm run test:package
```

`npm run build` writes the package others install to `dist`. Pack that folder, never this one: the manifest here names the TypeScript
source, which lets the desktop page use it with no build. Node loads TypeScript only from outside `node_modules`.

```sh
npm pack ./dist
```

A new format is one function from bytes to a `Paper` and one line in `src/formats.ts`. What a mark of Markdown means is decided in
`src/markdown.ts` and how it is written in `src/marked.ts`, and nowhere else.
