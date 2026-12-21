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

Two independent proposals started from [the purpose](../purpose.md). Fable separated the shared
work from the agent's private working history. DeepSeek proposed keeping the request, the delegation
and the return together while letting each project keep its knowledge. Both give the role authority
to choose collaborators. A mandatory planning step and a separate challenge to every plan would
add work even when one agent could answer directly.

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
