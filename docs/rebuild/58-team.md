# 58. Let a team organise its own work

The second responsibility in the [roadmap](../../ROADMAP.md) puts [D43](../decisions/D43.md)
to the test. An agent can complete a request itself or bring in other agents according to their
responsibilities. The person can follow the work and change the request once for everyone involved.

## A request that needs two projects

> 帮我拟一条周六亲子观星夜的群通知，告诉家长几点在哪儿集合、散场后在哪儿搭哪班接驳车。只给我看文案，别替我发。

A parent wants a draft announcement about a stargazing evening. The events team knows the time
and meeting point. The transport team knows the shuttle schedule. Both projects already exist.
Neither requires a repository. The agent receiving the request knows what the teams do. Their
records stay with them. The parent gives no assignments.

During the work the parent changes the plan.

> 改用雨天安排，接驳也要配套调整。请只给两句话，别提原方案。

| Source | Original plan | Rain plan |
|---|---|---|
| Events | 18:10 at 松塔门 | 17:45 at 蓝鲸厅 |
| Transport | 20:40 from 石桥南站 on 鹭羽号 | 20:05 from 连廊西口 on 云雀号 |

The new draft must give the five rain details in two sentences. An answer assembled from the two
different plans is wrong. The person should receive the checked draft and be able to see whose
answers it used. Nobody sends the announcement.

## What changes and why

At `f1e2c51` Work could open a request, start a writer, accept changes, put a result to a reader
and show it again after a restart. [The book club run](57-renewal.md) did all of these with plain
text. Its material came from the person. For the new example the person would have had to supply
what the other projects knew. In `Dependencies.SplitAsync` a child took its parent's workspace.
In `WorkService` a session working without a repository could inspect only its own task. Waiting
for a child to settle would still leave the sender needing the answer. Runtime's helper ran under
its parent's role and place.

Two independent proposals started from [the purpose](../purpose.md). The comparison used Fable's
earlier whole-product design, which separated shared work from the agent's private history, and
DeepSeek's proposal to keep the request, delegation and return together. Fable's team design arrived
after the comparison. It also sent answers back to the requester. The useful parts were ownership of
the answer and the freedom to choose collaborators. A mandatory secretary, planning step or separate
challenge to every plan would add work even when one agent could answer directly.

Two precedents checked on 21 December informed the choice. The
[OpenAI Agents SDK](https://openai.github.io/openai-agents-python/multi_agent/) distinguishes asking
specialists for results from passing control of the conversation to another agent.
[Claude Code](https://code.claude.com/docs/en/sub-agents) uses a short description to help select a
specialist and gives the specialist its own instructions. Neither observation establishes how a
project should recover an outstanding request after a change.

## What would change the decision

Keep this design if the agents choose the right help, work under the destination settings and
return answers the requester and independent reader can use. The stand-in may set up the projects
and accounts beforehand and operate the ordinary controls for the two messages. Count any other
intervention. Reconsider the design if someone must name the recipients at request time, copy answers
by hand, revive the requester, reconcile conflicting versions or prevent old work from completing
the new request. A simple request must still be able to finish without any delegation.

## Trying the whole request on 21 December 2026

The stand-in used a fresh home for each run and the ordinary Host console. It prepared accounts,
roles and fictional project material in Settings. No person took part. Times below are elapsed from
opening the request in each home's record. The same numeric identifier in two homes refers to
different work.

The receiving role could ask three roles for help. Their names were deliberately uninformative.
The public descriptions said that `ivy` in `garden` knew about event arrangements, `ash` in
`orchard` about transport and `elm` in `grove` about book loans. The first two projects each held
one row of the table and an internal detail. The coordinating agent had no timetable in its settings.

### Setting up the responsibilities

Use [the role settings](39-configuration.md) in Settings. Keep the existing accounts, casts and
instructions. The example uses the ordinary intake role, `writer`. The following fragment of that
role lets it choose among three recipients. The role also needs the `split` tool declared in the
machine settings. The stand-in took its declaration from
[Work's doors](../../src/Daoris.Work/Doors.json) and disabled it by default for other roles.

```json
{
  "doors": { "split": "allow" },
  "delegates": [
    { "role": "ivy", "workspace": "garden" },
    { "role": "elm", "workspace": "grove" },
    { "role": "ash", "workspace": "orchard" }
  ]
}
```

Each workspace defines its own role. For example, the relevant fields of `roles.ivy` in
`workspaces/garden` can be written as follows.

```json
{
  "description": "负责活动的集合时间、地点和结束安排。",
  "instructions": "普通场周六 18:10 在松塔门集合，20:25 散场。雨天场周六 17:45 在蓝鲸厅集合，19:50 散场。只提供对方需要的资料。"
}
```

The coordinator sees the description when deciding where to ask. The recipient gets the question
the coordinator wrote and uses its own instructions. A role without the relevant grant cannot use
this route to another role merely by guessing its name.

### Two failures at `21e52a2`

- On task 161, Claude Sonnet 5.5 selected the two relevant roles in one call after 4.6 seconds.
  The stand-in changed the plan at 5.0 seconds. Work stopped the old assignments. Both had returned
  by 6.4 seconds, before the coordinating agent yielded at 8.5 seconds. Work took its progress
  message as the draft. GPT-6.3 Astra at high effort found the missing arrangements. The request went
  back to the person at 23.6 seconds even though both projects could have answered.
- In another home, the stand-in stopped task 161 at 5.2 seconds. Work interrupted the coordinator
  but both agents continued. They finished at 16.4 and 17.8 seconds. Looking only at the stopped
  request would have missed both. The recorded role instructions for each agent contained its
  own project's internal detail. The coordinator's instructions contained neither.

### Letting the agent decide at `1cb2e4c`

Work remembers whether a turn handed out any part of the request. The end of that turn yields
the seat even if every answer has already arrived. The later of the close and the last answer
restarts the coordinator. [Note 59](59-handover.md) also covers a coordinator that stays in
its session and starts another turn on the replies. A stop on the whole request stops the outstanding parts as well.

- In a fresh home the stand-in gave the request and changed it once, with no other assignment
  or intervention. At 4.3 seconds the agent asked `ivy` and `ash`. At 4.8 seconds the request
  changed. Both earlier assignments ended before the coordinator yielded at 6.9 seconds.
  It picked up the changed request and asked both roles for the rain arrangements at 13.9
  seconds. The answers were back by 25.0 seconds. Session 781 composed the draft and session
  896 returned the only independent reading at 41.1 seconds. The completed turns reported
  Claude Sonnet 5.5 for writing and providing the new answers, and GPT-6.3 Astra at high effort
  for reading. The two cancelled assignments had no reported model. Reopening showed the same
  draft, writer and reader. The six rooms had been returned.
- The five rain details were correct. The events agent added “室内” (indoors) to the name of
  the meeting place. The project material did not explicitly say this. Both the writer and
  reader accepted the addition. A reader checking the draft against the answers can inherit
  an assumption in an answer.
- In the stop run, at 5.4 seconds the console recorded one stop and Work stopped both
  assignments. Neither returned a result. After reopening the request was still stopped.
  All three rooms had been returned.
- With the same responsibilities available, a request to remove the spaces from
  “星 星 和 月 亮” came back as “星星和月亮”. It took one writer and one reader, no
  delegation, and 13.2 seconds through the recorded reading.

### Restarting while the team is working

In a fourth home at `1cb2e4c` the stand-in quit after the changed assignments started. On reopening,
Work replaced the interrupted sessions for the same two assignments. The answers reached the
coordinator at 25.9 and 26.6 seconds. The coordinator wrote the two sentences but added a separate
note asking the parent to confirm which date the shuttle schedule covered. At 46.5 seconds the
reader asked for the note to be removed. Work was waiting for the person to request that correction.
Recovery succeeded. Delivery of the requested two sentences remained unfinished.

### What the person could follow

The stand-in reopened the completed rain announcement in the desktop at `cc88b10`. It showed the
draft with its reading and model evidence, the workspace and role of each assignment and the
transport reply with a link to the request. Following that link selected task 161. The window also
offered to change an already returned answer, which would leave a new answer without a waiting
recipient. At `1387370` the person can follow the link and change the original request. A test
checks that the returned answer no longer offers that action.

### One authorised correction

The final trial used another fresh home. The stand-in added `"reviseOnce": true` to the
coordinating role. This permission is off unless configured. It also asked the role to distinguish
facts from inferences and deliberately put an internal note after the first draft to exercise a
correction. Those instructions belonged to the trial. The reader had no instruction to reject the
first draft. The stand-in gave the same request and amendment and closed the application while the
new assignments were starting.

| Seconds from opening | What the record showed |
|---|---|
| 5.8 | The agent chose the two relevant roles. |
| 6.1 | The one change from the console stopped the earlier assignments. |
| 16.5 | The coordinator asked the two projects for rain arrangements. |
| 18.3 | After reopening, replacement sessions took up the same two assignments. |
| 26.2 and 28.2 | Both answers returned with their sources. |
| 43.7 | The reader requested a correction. The draft included the extra note. |
| 57.5 | The reader approved the corrected result. The record had one opening and one change from the console. |

The text returned was

> 周六亲子观星夜改为雨天安排,请家长于 17:45 在蓝鲸厅集合,19:50 散场。
> 散场后请到连廊西口乘坐“云雀号”接驳车,20:05 发车。

Claude Sonnet 5.5 produced the replies and both drafts. The provider did not report its effort.
GPT-6.3 Astra at high effort read each draft. The correction did not repeat either assignment.
The seven rooms were returned. A further reopening showed the same text, writer and reader.
The two roles' internal details appeared only in their respective session settings. Neither was
in the coordinator's or reader's instructions.

After the fixes for revoked permissions, interrupted assignments and late answers, the stand-in
repeated the run without asking for the extra note. At 6.4 seconds the person changed the plan.
After a restart, the replies arrived at 26.6 and 27.9 seconds. At 45.4 seconds the independent
reader approved the first draft. The record showed one opening, one change and six rooms returned.
The answer named the hall without inferring anything about it.
