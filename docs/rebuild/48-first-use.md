# 48. First use with a signed-in Codex account

This is the manual run for [slice 7](#slices-to-first-use).
The [integration test](../../tests/Daoris.Desktop.Tests/FirstUseTests.cs) drives the host in process with the settings
example and a scripted app-server through both reopens. The [page tests](../../src/Daoris.Page/window.test.ts)
check the two receipt positions in English and Chinese. For a repeat, use an empty
working folder. Only Daoris doors wait for decisions. Native writes are still
[observed](45-codex-driver.md#when-an-act-is-proposed).

## Signed-in result

The signed-in desktop run passed with Codex CLI 0.177.4, `gpt-6.3-astra` and
high effort. Preview matched the settings. The first turn reported model,
effort and tokens. Interrupt kept the partial reply and the model read
**Unreported**. After Stop, the run read **Resumed**, context showed fill over the reported
capacity and the agent recalled `violet`. The refusal and later allowance
matched their receipts. Both reopens preserved the session and each close
left no processes running.

Five differences came out of that run. The first four have regression checks.

| Observed | Follow-up |
|---|---|
| A slow folder choice or cancellation showed a connection failure | Choose folder waits for the person. Cancel leaves the draft alone without a message. |
| One or two unreadable responses per turn | The driver validates [moderation metadata](45-codex-driver.md#reading-the-stream) and ignores its opaque value. Unknown notifications still show up. |
| Compiled JSON followed the settings | The preview shows the effective settings in words, including the answer time and limit policy. |
| Two cards shared the protocol kind and session number as a heading | Each card and receipt names its action and card number. Expand it for the kind and IDs. |
| A colour warning at startup | The image is not a Daoris asset. |

A separate desktop check with a temporary home held the picker open for 65 seconds
before confirming and again before cancelling. The folder appeared on the first
press and survived the second. Neither needed a retry. This check used no provider.
The [end-to-end test](../../tests/Daoris.Desktop.E2E.Tests/WindowTests.cs) also closes the
window while the native picker is visible and checks that both processes exit.

## Open the window and make one edit

1. Use Windows with WebView2, the .NET 10 SDK, Node 26 and the native Codex CLI
   (the driver's schema is from 0.177.4). Have a dedicated, already signed-in
   Codex home, a model ID available to that account with high reasoning effort,
   and the directory containing `codex.exe`. Leave the account's files alone.
   The [launch checks](45-codex-driver.md#checking-a-home-before-the-run-exists)
   reject extra instructions, hooks, MCP servers and permissive execution rules.
2. In PowerShell at the repository root, use a fresh Daoris home. Keep this shell
   for the second launch. The two printed paths are the settings file and the
   empty working folder. The GUID keeps each run separate.

   ```powershell
   $run = Join-Path $PWD "_fixtures/first-use-$([guid]::NewGuid())"
   $env:DAORIS_HOME = Join-Path $run "desktop"
   $env:DOTNET_ENVIRONMENT = "Production"
   $work = (New-Item -ItemType Directory -Path (Join-Path $run "work") -Force).FullName
   Join-Path $env:DAORIS_HOME "settings/machine.json"
   $work
   npm ci --prefix src/Daoris.Page
   dotnet run --project src/Daoris.Desktop
   ```

3. Wait for **Home** and **New session**. Create the printed file's `settings`
   folder if it is missing. In an editor create the printed
   `settings/machine.json` using [the complete JSON in note 46](46-thin-window.md#first-codex-turn).
   Replace `<signed-in home>` with the account directory, `<available model id>`
   with the exact model ID and `<tool directories>` with the directory containing
   the executable. The signed-in home can be reached through a junction.
   Use absolute paths with forward slashes and save as UTF-8 without a BOM.
   Daoris reloads the file while open. No second file, login or restart is needed.
4. Click **Choose folder**, wait longer than a minute, select the printed working
   folder and confirm. Its path appears beside **Folder**. Open the picker again,
   wait as long and cancel. The path stays, with no message or **Try again**.
   Type `builder` in **Role**, leave **Named scopes** empty and click
   **Preview role**. **Resolved cast** should
   show `codex`, your model, `high` and `day`. Look for `hand_back` beside
   **Ask before use**, the 300-second answer time and the steps under
   **On limit**. Expand **Settings and origins**.
   Check the account home, launch path and `hand_back` set to `ask`. If any
   value differs, correct the same file and preview again.

## Ask and keep the session open

1. In **What should the agent do?** paste the following and click **Start**.

   > Remember the word violet. Call hand_back once with the result violet. If refused, reply only “Kept violet” and wait. Use no other tools.

   The new session opens under its brief. Check its folder and open **Session
   evidence** to note the **Session ID**. A turn summary updates when the
   provider confirms the input. The permission card can arrive first.
2. When **Hand back** replaces the composer, note the number next to it.
   Expand the heading to check the request kind and session ID. Check that the card shows `violet` and
   click **Refuse** before the displayed deadline (five minutes by default).
   To change the wait, set `askSeconds` inside `roles.builder` before the ask.
   Leave **Always allow** untouched so the next call also asks. The receipt should
   keep that number and settle to **Refused**. The action should also read **Refused**. Look for
   the reply and **Waiting for you**. If the card expired, send the same prompt again.
3. Expand the turn containing the **Refused** action. This is **Turn 1** if
   the first card was answered in time. Each retry has its own turn.
   Compare **Requested** with **Actually ran**, **Model** and
   **Effort**. Record the observed values even if they differ from your request.
   A missing field reads **Unreported**. With neither field the summary says
   **Model and effort unreported**. The session header shows the cast.
4. In **Write a message**, enter the following and click **Send**.

   > Count from 1 to 500, one number per line. Use no tools.

   The message appears as **You**. Click **Interrupt** while the turn is
   working. The turn should end **Interrupted**. Unfinished text, if any,
   remains as **Partial response**. If it finished first, send the prompt again
   and interrupt as soon as the button appears.
5. Click **Stop**. Wait for **Stopped** in **Earlier**, then click **Resume**.
   When **Send** returns, send the following.

   > Reply with the word I asked you to remember. Use no tools.

   Check for the remembered word in the same conversation and wait for **Waiting
   for you**. Expand the new run to check whether Codex resumed its thread or
   the runtime sent the conversation again. A refused resume or compaction can
   require a fresh thread. Record any compaction and the reported token counts.

## Reopen and finish

1. Close the window with **×**. Once the command returns, run
   `dotnet run --no-build --project src/Daoris.Desktop` in the same shell.
   The last selected place opens. If needed, use **Ctrl+K** to find the session
   by its original brief and press **Enter**.
2. Check the session ID, folder, earlier messages, interrupted turn, reported
   model and effort, and refusal receipt. The old card has no answer buttons.
3. Send the following and click **Allow once** on the new **Hand back** card.
   Its number should differ from the refusal's.

   > Call hand_back now with the result violet. Use no other tools.

   The receipt settles to **Allowed once**. The action reads **Done**, the
   session moves to **Earlier** and the composer goes away. Open **Context** beside
   the title and check **Output** under **Session evidence** for `violet`. Reopen once more and select the same
   brief to confirm the result and both receipts. **Allowed once** stays at the
   foot of the session. **Session evidence**, at the end of **Context**, shows
   **Refused** above the session fields. Close the window.

If a turn's tools fail, check the launch environment first. The CLI gets
[what the person's own programs find](211-programs-as-in-direct-use.md), and the account's
settings go over it. The single directory above therefore replaces the person's whole
search path: leave `PATH` out of the account, or name every directory its tools need.
When the signed-in run was made the CLI got only `SystemRoot`, `CODEX_HOME` and that
one-directory `PATH`. The steward verified `codex --version` and `codex login status`
in that environment, and the turns used only `hand_back`. No signed-in run has been
made with the environment of today.

If a turn fails to open, expand its run, and **Session evidence** in **Context**, for the exit
and reason. Record the CLI version and the first step that differed. Keep
machine paths, account data and raw provider traffic out of tracked files.

## Slices to first use

1. Added the window member, ordered reader and renewable asks against configuration in memory.
2. Shared the public fold. [Replay and live changes](../../tests/Daoris.Views.Tests/RestartTests.cs)
   now produce the same snapshot at the same record position.
3. Recorded the selected folder and exposed session verbs. The [helper tests](../../tests/Daoris.Runtime.Tests/HelperTests.cs)
   check inherited folders after restart. The [row tests](../../tests/Daoris.Views.Tests/SnapshotTests.cs)
   compare offered acts with the runtime's decisions.
4. Host composed the services in process with shared Windows and scripted startup.
   The generator supplied the [page contract](46-thin-window.md#the-page-contract).
5. Added Home, the grouped list and live transcript. The [contract test](../../tests/Daoris.Desktop.Tests/DesktopTests.cs)
   checks the three Shenora replies and two events against TypeScript. The
   [window tests](../../tests/Daoris.Desktop.E2E.Tests/WindowTests.cs) check seeded history, activation from a
   second process and release of the home lock. Include them with `node tools/rebuild-checks.ts --e2e`.
6. Added the composer, permission answers, receipts and limit card.
   [Host tests](../../tests/Daoris.Host.Tests/LifetimeTests.cs) cover shutdown and replay order.
   Runtime tests cover [competing wakes](../../tests/Daoris.Runtime.Tests/LimitTests.cs)
   and [direct recovery](47-run-settlement.md#5-shutdown-and-restart-checks).
   [Headless Edge](../../src/Daoris.Page/capture.test.ts) checks Earlier, retry, disclosure,
   draft restoration and Enter during composition.
7. The [scripted journey](../../tests/Daoris.Desktop.Tests/FirstUseTests.cs) uses the
   [settings example](46-thin-window.md#first-codex-turn) with Codex's app-server stub.
   It checks folder, account, requested and reported tiers, a refused hand-back, Send,
   Interrupt without a report, Stop and warm Resume. Across two reopens it sends again,
   allows the next hand-back once and checks both receipts. The
   [signed-in result](#signed-in-result) records the manual proof and follow-up fixes.

The remaining [Codex capture work](45-codex-driver.md#slices-and-proof) follows first use.
