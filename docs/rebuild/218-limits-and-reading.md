# 218. One time to try an account again, and a reader on Codex with no sandbox

An account that had met its limit stayed *Limited* on the page after the runtime had begun to use it again. A Codex account with no Windows sandbox could not review
anything. This serves goals 3, 4, 7 and 8 in [the purpose](../purpose.md).

## When an account is tried again

A provider does not always say when a limit ends. The runtime then [tries again](44-limits.md#hold-and-wake-once) after 15 minutes, and after twice as long each time that
fails. The window treated the same limit as one with no end, until a new reading or a turn that went well.

Both now fold the same facts through [AccountLimits](../../src/Daoris.Runtime/AccountLimits.cs), which used to be private to the runtime's session table. It counts what every
session met on an account, so the window has the runtime's own next time to the second. [LimitRetry](../../src/Packages/Daoris.Accounts/LimitRetry.cs) holds the two constants.

| What is known | Limited until |
|---|---|
| a turn stopped at the limit | the runtime's next try |
| a full window with a reset | the reset |
| a full window with no reset, on an account where a turn stopped | the runtime's next try, if it is after the reading |
| a full window with no reset, and no turn stopped there | 15 minutes after the reading |

The last row is an estimate for display. The runtime leaves out no account on a reading alone. `AccountView.hold` carries the latest of these times and whether the provider
named it. The page says *Limited until* for a time the provider named and *Can be tried again from* for the others. The row paints itself again when the time comes.

## A reader on Codex with no sandbox

A [reader](45-codex-driver.md#when-an-act-is-proposed) runs in a read-only thread that asks nobody. On Windows the read-only mode rests on `windows.sandbox`, which an account need
not have set. `disabled` is not a value Codex accepts there: an account has none when the setting is absent.

Measured on Codex 0.180.0-alpha.5.1, with a home that had no sign-in and a model service on the same computer that asked for fixed commands. Each row ran 13 commands: eleven
file and Git reads, a Node program and a write.

| Sandbox | Approvals | Reads and Node | Write |
|---|---|---|---|
| none | never, as a reader | every one `rejected: blocked by policy` | rejected |
| none | asked, as any other role | run once allowed | runs once allowed |
| `unelevated` in the account | never | run | denied by the sandbox |
| none in the account, `unelevated` for the thread | never | run | denied by the sandbox |

The refusal in the first row was the same with the variables Hal supplies and with a person's usual ones, for a model that calls commands from code and for one that calls
them directly. The last row was run with both sets of variables, for a model that calls them from code.

So a reader on such an account [brings `unelevated`](../../src/Daoris.Driver.Codex/Home.cs) in its own `thread/start` and `thread/resume`. It needs no administrator and no set-up. The account's
`config.toml` is not written, and the work folder got no permission entries of its own. The resume mark names the level the thread runs at.

| Left as it is | Why |
|---|---|
| an account with any level of its own | the person chose it, and reading works |
| every role that is not a reader | its commands ask and then run |
| other systems | the setting is Windows' alone |

An older line refused such an account and passed the review to the next model. That would lose the second maker for a review that can be done.

## Looking at what a server offers

A reader that could read no file was [seen to call](55-own-work.md#the-third-run) Codex's `list_mcp_resources`. It was classed as *other*, which no reader may do, and ended the session. It and
`list_mcp_resource_templates` and `read_mcp_resource` are now reads. Codex names itself as the server, or the server it was asked about, and then the arguments name that server too.
A server's own tool that happens to have one of these names is still *other*.

## Saving a plugin

Claude Code's `SavePlugin` uploads a plugin's folder to the person's account. It is a write, as `PublishPlugin` is. While the driver did not know it, a role that has to be asked was
not offered it at all, and a role that runs free had it recorded as *other*.
