# 233. A first start that says what is missing

Somebody unpacks [the archive](232-desktop-distribution.md) on a computer that never saw this repository. What the window
stands on may not be there: the WebView2 Runtime, or part of the folder. The person then needs one sentence they
can act on, and a program that has ended. This serves goals 6 and 8 of [the purpose](../purpose.md).

## What a person met, and meets now

Each row is a copy of the archive with one thing taken away, opened on a separate Windows desktop.

|What was wrong|Before|Now|
|---|---|---|
|No WebView2 Runtime in the folder `WEBVIEW2_BROWSER_EXECUTABLE_FOLDER` names|The library's English sentence, before a running host|The variable and its folder, to correct or remove|
|A damaged runtime there|"is not a valid Win32 application"|The same|
|No `page` folder, or no `index.html`|A paragraph for the programmer about resource prefixes|The file, and to unpack the whole archive again|
|No script|A blank window for good|The file, and to unpack again|
|No stylesheet|A page without its look|The file, and to unpack again|
|A script cut in half|A blank window for good|Three more loads, then to unpack again or update the runtime|
|A program file such as `Daoris.Work.dll`|"The type initializer for … threw an exception"|The file, and to unpack again|
|`DOTNET_ENVIRONMENT=Development` on the computer|A blank window for good|The page|
|`DAORIS_HOME` names a file|Two dialogs, one after the other|One|
|`Daoris.exe` alone, as when opened inside the zip|Nothing at all|Nothing at all. [The guide](../Start.md) says so|

Where the window was at fault, the program still ended with 0, as a success does. It ends with 1 now.

## Where it is decided

- **One way to end.** [MainForm](../../src/Daoris.Desktop/MainForm.cs) had two: a lost page closed the window and the caller
  told the person after the host had stopped, while a failed start opened a dialog of its own in front of the running
  host. The first now takes both. Whatever ends the window is its `Failure`, and [Program](../../src/Daoris.Desktop/Program.cs)
  passes it on once everything has stopped.
- **What to say.** `WindowLostException` carries its words, and [the catalogue](../../src/Daoris.Host/Catalogue.cs) translates
  them, as it does for an import. It also knows an assembly .NET could not find, for the desktop and the console alike.
- **When a page counts as lost.** [PageLife](../../src/Daoris.Desktop/PageLife.cs) already waited for a page
  [whose renderer was gone](212-words-kept-and-a-window-that-returns.md). The page beside the program, loaded and without its first message,
  waits in the same way. A file missing before that first message ends it at once. Each load says by its address whether it is
  that page.

Nothing is looked for ahead of time and no process was added. The start does what it did, and listens to what
WebView2 and Shenora say on the way. Until its first message the page draws nothing an agent wrote. After it, a
missing file is no longer counted, since an agent's text may ask for one that never was.

The page lies beside the program as files. Shenora calls the provider that serves them `EmbeddedResourceProvider`, and two descriptions
here had taken that for how Daoris ships. Nothing is embedded, which is why a file can be missing at all.

Development mode asks a page server on port 3920. When none answers, the window now takes the page beside the program, so the mode
stays usable for driving a built window and does no harm on a computer that sets it for other work. A server that answers
counts as the developer's own. Its page may be blank or an error for as long as the mistake in the code stands, and the window and
the agents go on. Only a renderer or a browser that is gone counts there, as it does for every page.

## What the person installs

Daoris names the runtime and Microsoft's page for it. It downloads nothing, starts no installer and changes no setting.

## Tried

On 25 December 2026, with WebView2 Runtime 159 installed.

- The archive was built before and after the change with `node tools/desktop.ts` and unpacked. Every row above was opened from a copy whose folder has a
  space and Chinese characters in its name, each with an empty home. A whole copy drew its page and ended with 0, also when it was
  closed the moment its window appeared.
- The [window tests](../../tests/Daoris.Desktop.E2E.Tests/WindowTests.cs) take away the runtime, the page and the script, and set
  development mode with its server out of reach. On the code before they ran into their bound, behind a dialog or a blank page.
- The [page tests](../../tests/Daoris.Desktop.Tests/PageLifeTests.cs) hold the silent page to a clock of their own. With the three new rules
  taken out, five of them failed. A page from the development server was held to the same rules at first: silent, it ended the
  window after three more loads, and without a file at once. The two checks for it failed until the load told where it came from.
- A whole copy was started six times in each build, in turn. The page was drawn after 2.7 seconds before and 2.6 after (median).
- The keyboard test that rereads a changed file failed now and then: 7 times in 15 before this change, 2 in 15 with it, side by side. The
  page was right. An article fetches its second page by itself, so the old version was refused only when the file changed before
  that. The test then came back to the window, which reads the file again and takes the refusal away, and waited to see it.
- That test now opens a file whose next page waits for the End key, so the old version is refused every time. It leaves the refusal
  once by Retry and once by coming back to the window with the keyboard on Retry. It passed 15 times in 15, five at a time. It failed
  with the page's rule for the keyboard taken out, and with the version left out of the request for the next page.

## Not covered

- No computer without any WebView2 Runtime was at hand. The variable gives the same exception, and the sentence for the
  computer itself, with Microsoft's address, was only read in the catalogue. So was the one for a runtime that is slow to start.
- A development server that answers with an error was not opened in a window. That its page stays in view rests on WebView2's description
  of the status it reports, which is 0 only when no answer came.
- A runtime chosen by a policy of the computer's administrator gets the general sentence.
- The archive is not signed. What Windows asks about a downloaded copy was not tried.
