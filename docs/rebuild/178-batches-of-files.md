# 178. A batch of files

A librarian sends a set of catalogues and asks for the two with a missing date. A colleague who joins the chat, or one who
opens a new conversation from it, needs the names and how to read the catalogues as much as the first reader did. The
list itself used to say many of those names twice. This serves goals 1, 4 and 8 in [the purpose](../purpose.md).

[Window.WithFiles](../../src/Packages/Daoris.Runtime.Context/Window.cs) writes the paths relative to their common directory
in the agent's folder. It stops at a directory boundary, preserves the order, puts each extracted text beside its original
and spells out a name that differs from the path. One file still gets its full path. For example, two versions of a table
and a file given another name might read

```text
[Files under .daoris/attachments/]
a/price list.xlsx
b/price list.xlsx
[file April] b/price list.xlsx
```

The [chat](../../src/Daoris.Runtime/Circle.cs) uses the same listing when telling someone what they missed. Everything is
already in the words the driver receives. Reading a separate index to find out what came with a message would add a tool
round trip. The files, the places an agent opens and the [record of the originals](103-materials.md) stay as they are.

A brief can already name a file. Both the window and [Work](../../src/Packages/Daoris.Work.Facts/Board.cs) used to look
through the text again for each file. A mention of `plan.xlsx.old` could hide `plan.xlsx`. They now use
[KeptFile.NamedIn](../../src/Daoris.Runtime.Protocol/KeptFile.cs) to collect whole paths at line ends once. Work also
looks up material blocks by their opening instruction once per batch.

## What travels with a question

[NamedFile](../../src/Packages/Daoris.Runtime.Context/NamedFile.cs) reads and writes the versioned materials that
Work, the host and a [question](168-asking-on.md) use. They share the context package with the reader that shows
them to an agent. The record keeps the whole message, including its material blocks. Only when every file in order
accounts for the complete suffix can the agent see the shorter list. A single file, mixed inline material, quoted
blocks in prose and incomplete lists keep their original form. The window preserves each revision and giver, even
where two files share a name.

```text
[Files under .daoris/attachments/]
[version 1, from person] a/map.pdf
[version 3, from studio] b/map.pdf
  [Extracted text, may be incomplete] b/map.txt
```

On the [exchange card](../../src/Daoris.Views/Exchanges.cs), these are the sent files. Matching the entire delivered
text against the original question used to lose the connection once a list travelled with it. The view separates
the same suffix, keeps the person's question on the card and shows each file where it went. A file can answer the
question on its own. Opening it uses the immutable path that came with that particular reply.

## Measurement

The same entry before and after, using plain windows. The words were `核对这组材料。` and the 480 names ran from
`图版 0001 号-夜航手册（修订）.md` through 0480. Each attachment had its own 32-digit content directory. Each extracted
text was `提取-0001.txt` and so on in its original's directory. The returned files shared `results/27/807/`.

| Listing | Bytes before | Bytes now | Estimated tokens before | Estimated tokens now |
|---|---:|---:|---:|---:|
| Attachments | 71,220 | 37,175 | 17,805 | 9,294 |
| Attachments with extracted texts | 144,180 | 78,935 | 36,045 | 19,734 |
| Returned files accompanying a message | 56,820 | 21,338 | 14,205 | 5,335 |
| Versioned attachments on a question | 123,061 | 49,176 | 30,766 | 12,294 |
| The same with extracted texts | 201,816 | 90,936 | 50,454 | 22,734 |

The last two rows use version 2 from the same giver on every material. Joining each directory and path recovered
every original and reading. The same measurements at 48 files recovered all of them too. A single file took the
same room as before. These numbers cover the list and its message, by the window's UTF-8 estimate. Images, the cost
of opening a file and what the provider charges are outside this measurement.

In a live run, 48 attachments with Chinese names totalled 857,655 bytes. The first conversation checked random
marks on line 73 of two lists and read a separate 280-line register. After a restart and a change to the register
on disk, a branch checked another two lists and gave all four marks correctly by file number. It also found the
fifth mark on line 242 of the old register. The retained beginning did not contain it. The [original](177-going-back-to-the-original.md)
was read by line and by word through `read_source`. No second copy of it appeared in the working folder.
A second run used 480 attachments (4,699,788 bytes). The first conversation read 7, 239 and 480. After a restart
the branch read 301 and 479. All five marks matched by file number. Reading lines 240 to 244 of the old
register recovered the sixth mark on line 242, outside the retained beginning. Both runs used the Claude driver,
Opus 5.6 at xhigh. The second run's request with its list was estimated at 9,382 tokens. The driver reported
68,997 in use after the first answer and 71,731 after the follow-up, in a window of 1,000,000.
Those totals include instructions, tools, reads and conversation. They do not measure the list in isolation.

[PlacingTests](../../tests/Daoris.Runtime.Tests/PlacingTests.cs) checks aliases, overlapping names and different bytes under
one name. [BoardTests](../../tests/Packages/Daoris.Work.Facts.Tests/BoardTests.cs) checks that the longer name on an earlier
hand-back leaves the new file on the request.
