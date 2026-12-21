# 63. A meeting notice and the website it depends on

The [purpose](../purpose.md) gives one person a team across projects. Under [D48](../decisions/D48.md) the
activities team knows the wet-weather route and the editor can publish it. Either can
receive the original request. The person should be able to ask once, change the plan
and see which text was actually published. This exercises goals 1, 2, 3, 6 and 10.

## What failed

At `2d6452c`, the console refused the editor's repository in the writer's list of
colleagues. Work always gave a delegated colleague an empty room. In the other direction
the editor could only split off work on the same line. A relationship inferred from an
empty repository also left the board unable to link a publication to its request.

## What a project supplies

A role that has the `split` tool describes who can help in its existing settings.
For example, the following entries belong to the activities writer.

```json
{
  "delegates": [
    { "role": "guide", "workspace": "routes" },
    { "role": "editor", "repository": "site" }
  ]
}
```

The site registration supplies the folder, main line and default workspace. The editor
can in turn name the guide in its own list. Each duty comes from the receiving role's
description. Only the colleague receives that role's private instructions. A role's
authority to delegate gives it no tools for working in the other project.

## Following the work

[Work](../../src/Daoris.Work/Dependencies.cs) records the relationship when opening the
assignment. A child on a branch of the current project can still depend on its siblings.
A delegated assignment has its own brief and place. Its parent waits. The board links
the assignment back to the request even before there is a result. The same record lets
the lead resume with the replies, and lets the person see each contributor's role and
workspace. See [D48](../decisions/D48.md) and [note 49](49-layer-5.md#splits-waits-and-steering).
[Record version 35](36-microkernel.md#store-compatibility) has one shape under [D2](../decisions/D2.md). Older builds over
a purged store are unsupported.

An ordinary reply is evidence for the final reader. A submitted change is subject to
the website's own declaration. Its checks, readings and landing decision apply only
to that project. When the line explicitly waits for a landing decision, the lead still waits.
If checks cannot run or the submission is stale, the lead gets the failure instead of being
left waiting for someone to clear it. Copies retains the unlanded branch. A check that asks
for fixes still sends the work to its writer under the project's settings.

A redirect can cross a landing already under way. The assignment records both the commit
that really landed and the change that missed it. Its reply carries that warning to the
lead and reader. Asking for that outstanding change again is valid. The Work tests cover
these cases, pausing during checks, changing the request at the landing decision and
reopening with work still out.

## Removing the parallel implementation

The final unbuilt driver tree and its matching tests left together. The [harvest](02-agents-harvest.md#remaining-evidence-from-the-last-version)
keeps the evidence for the assistant, account monitoring and other providers. Current
sessions use Runtime and the individual Claude and Codex drivers. The old projects had
no reference from the solution. Their retirement changes the source census by 5,415
production and 5,645 test lines. It changes no running provider.

## Through the console

The production host ran a fresh local site and a separate activities workspace. The
site required a check of the place and phrase, an independent reading, then a verified
fast-forward to its local main. The site chose automatic landing. No public service was
updated. The recorded makers were Claude Sonnet 5.5 for the writer and editor and GPT-6.3
Astra high for the guide and readers. Claude was asked for medium effort and reported
only the model. The console stood in for the person. No one relayed an answer.

| Request | Evidence on the site | Time |
|---|---|---|
| The activities writer received the Saturday request. It asked the guide and then the editor. | `8804276` recorded 石洞 and 灯塔. The writer's reply contained the landing and the reader checked it. | 124 s |
| The editor received Sunday's request. The console opened and claimed the root as the window's start action does. | The editor asked the guide itself, continued in its checkout, and submitted 钟楼 and 琥珀. The checked change landed at `5a88c1c`. | 87 s |
| After reopening, the person changed the original Saturday request to Monday. | A new answer and a new publication on the same request gave 东亭 and 雾松 at `51090de`. Both earlier commits remained in history. | 110 s |

The first writer added an internal explanation to the one-sentence notice. Its reader
passed that draft. Before the correction the activities project made the intended audience
and format explicit for writer and reader and allowed the reader to return a draft for
revision. The Monday reply was one sentence and the reader checked that it contained
no delivery notes. The product imposes no format on other projects. These are console
runs on a disposable site. They leave the earlier full desktop run open.
