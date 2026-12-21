# 64. Who takes the reading club's request?

“把星光场的读书会通知按最新排期发布到馆内活动页，给我一句能转发给读者的通知，带上时间和集合地。”

The club wants its notice on the library's activities page and a sentence to forward to
readers. It gives no time, place, role, workspace, repository or order of work. The team
has the schedule and the means to update the page. Can it find both, check the result and
report what actually happened? This exercises [goals 1, 2, 3, 6 and 10](../purpose.md).

## What the last run left to a person

In [the meeting notice](63-across.md), the writer's instructions supplied an order of
work. The console operator opened and claimed the editor's task. In the old console the
same request to start on the site in one press failed with `arguments.start is not allowed`.
Omitting that field gave `Name the role to run in site.` Even with a role, the window had
to stay around for the reply to send a second request.

Two designers in separate rooms saw the purpose alone. DeepSeek Flash proposed a record of
intent, a planner, a dispatcher and a project manifest. OpenAI's designer proposed one
responsible agent working back from a checkable outcome, finding existing projects and
calling on specialists. It reported GPT-6. The request specified GPT-6.3 Astra high and
the adapter did not confirm the exact variant. Claude Opus 5.5 compared the proposals
against the existing roles and the previous run. The project's brief, assignments, contacts
and acceptance records already cover the work. Removing the prescribed order gives us
a direct test of what the agents can judge. If they repeatedly miss the right colleague,
inspect the duties they actually see before introducing more machinery.

## One opening

Under [D49](../decisions/D49.md) an ordinary request goes to the configured `writer`. A
request addressed to a registered repository uses its `builder` unless a role is named.
Both are role names in settings. No model chooses a role on the person's behalf before the
first agent runs. The receiving agent uses the existing list of colleagues and their public
descriptions. It can ask for an answer, delegate a change, or finish the work itself.

The window sends one opening. On a repository Start work, Host carries the person's
start on that opening and Work commits the opening and the request for staffing together.
The ordinary staffing path takes it from there. Retrying the same operation returns the
same task. Open task still leaves a repository task ready for a later claim. A late reply
respects a change of view. The [console](51-surface.md) and window use the same press.
The agent's open door has no new permission. [D48](../decisions/D48.md) already lets a
colleague ask the editor for a result.

## Three requests on one local site

A stand-in created a disposable site with a single notice, connected the accounts, set
the roles and supplied the library schedule to the keeper. The site's `builder` was its
editor. The writer could consult the keeper, the illustrator and the editor. The editor
could consult the keeper and the illustrator. Instructions described the editor's file and commit
duties. They gave no order of delegation. The stand-in sent one console press per row,
waited for the recorded outcome and compared the reply and the site's main line.
Elapsed times run from the opening reply to the checked outcome, rounded to seconds.

| Request | What the team did | Elapsed |
| --- | --- | ---: |
| Update the 松果 notice, addressed to the site with Start work | The editor asked the keeper, updated the page to 14:20 at 槐花庭 and handed it to a reader. The site accepted `153474f`. | 58 s |
| Give me a draft for 云朵, without publishing | The writer asked the keeper, returned 16:40 at 海棠廊 and received a passing reading. The site's tip stayed at `153474f`. | 60 s |
| Put 星光 on the activities page and return a sentence to forward | The writer asked the keeper, then sent the confirmed details to the editor. The page passed its reading and landed once at `de65399`. The final sentence matched the page, 19:15 at 月桂厅. | 126 s |

Claude Sonnet 5.5 wrote and edited. Medium effort was requested and the provider left
effort unreported. GPT-6.3 Astra high supplied the schedule and read the results in separate
sessions. The site reader checked the change before landing. The final reader caught the
writer attributing a claim of public visibility to the editor. The writer corrected its
account and the reader passed it. The page needed no second change. Neither a public
deployment nor its visibility was tested. The draft and the final response included
explanatory notes outside the sentence.

No one chose a role, sent a follow-up claim, repeated a decision, intervened to unblock the
work or found a further defect in these trials. Only the first request named a repository.
The last two exercise existing delegation with the scripted order removed. They show what
this configured team did on these requests. [The first issue](65-origin.md) takes up the case
where the team has no repository yet. [The outstanding surface run](../../ROADMAP.md) remains open.
