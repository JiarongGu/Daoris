# 203. The link that returns to a waiting program

A person with a fresh desktop can draft the first question, connect a maker and return to it. The composer
offers shortcuts into the existing Accounts editor for the first few available drivers, with the full list
beside them. It opens the editor once. Cancelling it or returning to the draft leaves the choice with the
person. The account still belongs to this computer and the maker's program still keeps the login. This
serves goals 1, 4, 5, 6 and 8 of [the purpose](../purpose.md).

## Two different links on the same start

On Windows, Claude Code 2.1.355 with an empty account printed one address and handed its browser another.
The latter included the callback on the waiting program's own port. Reading the first URL on the output
as the link to open gave the window no such return address. The distinction also appears in
Orca's `src/main/claude-accounts/sign-in/claude-sign-in-browser.ts`.

The installed host can also run as a single-use browser command. For a local login that asks for this,
[SignIn](../../src/Daoris.Driver/SignIn.cs) supplies the command and a pipe for the one attempt in the
login child's environment. The program invokes the command in its own tracked process group. The host
relays the link to the waiting window and exits before opening a desktop or reading a profile. The
person opens it from there. The command's other output is drained, so a printed alternative cannot
replace the active link. The pipe closes with the attempt. The subsequent account check has no relay.
There is no file of links, polling or change to the person's browser setting.

The native Claude driver requests it. On an empty account its command read a deliberately incomplete code
from a pipe and asked for the full code. Its prompt therefore accepts a code copied from the page.
The [example extension](../../examples/extensions/claude-acp/acp.json) uses `signInPaste` to opt into the
same input. It requests the browser relay separately with `signInBrowser` on its existing `signIn` command. Programs that just print a link,
programs running at another site and hosts without a relay retain the printed-link path. A driver with
a protocol for sign-in uses that protocol as before.

## Checks on the desktop

The [Claude check](../../tests/Daoris.Driver.Claude.Tests/CatalogueTests.cs) offers two different links on
one command and checks the environment of the next. The [description check](../../tests/Daoris.Driver.Grok.Tests/DescribedTests.cs)
rejects the switch without a command. The [first page](../../src/Daoris.Page/attention.test.ts) uses
makers supplied by the host.

On 24 December 2026 the Windows host started Claude Code directly and through a described ACP program
with empty folders. Both supplied the browser link, had a listener at the callback, withdrew the link
and closed the listener on cancel, and supplied a fresh link on retry. A simulated local denial on the
Claude and Codex callbacks cleared the prompt and permitted another attempt. Both live authorization
pages asked for a human check in an isolated browser. No identity was supplied and this run does not
establish a successful new web authorization.

## A question with material, through a real change of effort

A short schedule named a room and a randomly assigned room number. A first question asked for the only
time everyone could meet. Two further questions asked for the room and number, changing effort before
each. Each time the answer agreed with the file. Per-command observations below count the processes
and sessions that took prompts. The byte counts are for the serialized prompt field on the extension
and the whole input message on the native drivers, so compare only within a column.

| Run | Programs and sessions | Claude via ACP | Native Claude | Grok |
|---|---|---|---|---|
| Before | Three of each per measured driver | 436, 536, 632 | Unmeasured | 837, 1135, 1523 |
| With the driver adjustment | One of each per driver | 436, 72, 87 | 889, 291, 321 | 837, 239, 270 |

With 40 text attachments in one request to native Claude, the three messages measured 69,429, 291 and
321 bytes. Clearing the initial xhigh setting yielded medium, as read from this program. Setting xhigh
again kept the same process and session. The answer retained the room number.

The old follow-ups carried the schedule again. None of the six new follow-ups did. The numbers say
what Daoris sent to the programs. They say nothing about what those programs sent to their services
or how the services billed the work. Claude Opus 5.6 went from xhigh to high and back. Grok 4.6 went
from low to high and back. The ACP conversation answered after a host restart and after a deliberate
change to Sonnet 5.6. A separate Codex app-server check used a temporary thread with no paid turn.
It reported high and then medium through its settings notifications.

In the desktop window Ctrl+Shift+M opened the catalogue. A written draft survived the two adjustments
and a resize to 500 pixels. Sending it produced a notice with the time, room, number and group size.
On the first-account path the draft survived opening the form, asking for a fresh link and cancelling
the sign-in. The window ran on a separate Windows desktop with the built page on a development origin.

For messages with files the window used to show both the attachment cards and the framing the agent reads.
The existing material reader now identifies a complete trailing batch while reading it for the side pane.
Only when the cards account for the whole batch can the transcript stop at the end of the person's words.
The record retains the complete message for resending, and inline material followed by prose stays visible.
