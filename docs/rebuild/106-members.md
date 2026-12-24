# 106. The members of the team

A person who hands work to a team of agents wants to know who is on it. [96](96-team-experience.md) answered that for one
task and listed whoever is at work now. It said nothing of the team itself: which members there are, which maker stands
behind each, who is free, who cannot work and who has too much. This note adds that, on the components of
[99](99-independent-ui.md), for the whole team and for one piece of work.

## A member

A member is a role. The makers behind it can change from one day to the next, and what the role is for stays. So a member
has a name, the maker that would take its next work, the ones that take over after it, and everything it has in hand.

| What is told | Where it comes from |
| --- | --- |
| Which members there are, what each is for, who takes over, who it may hand work to | The role settings the window holds |
| A role nobody set up | The record, when such a role is or was at work |
| Which maker can work now | The accounts, by the rule the opening uses |
| Work waiting for the person, under way, held up or finished | The rows of its conversations |
| Work waiting to be taken up | Tasks of that role that nobody holds, that do not move and that wait for no decision |

Nothing of this is kept anywhere else. `roster` in [team.ts](../../src/Daoris.Page/src/core/team.ts) works it out from
the rows and settings on screen, so a change of either is seen at once.

A member whose first maker has no account ready is not simply off. The line names the maker that takes its place. Only
when none of them can work does it say so, and then it leads to the accounts.

## The whole team

The sidebar’s *Members* and *Team now* on Home open the same view. **By members** has one line for each role, with one square for each piece
of work in hand. Opening a member shows each piece and leads to its conversation, then the work that waits for it, what
it finished and where it is set up. The pen beside a member begins new work with it, in the opening on Home, and keeps
what was already typed there. **By work** keeps the list of 96: everyone at work, under the request they work for.

How the team is listed and who is open last as long as the window, so a look at a conversation comes back to the same line.

## One piece of work

*Who is on it* names each agent by its role, the maker and model that really run it, and what it is there for: it has the
work, it reviews, or it helps. A helper names who called it. An agent that went on where another left off names that one.

Once a task has been in more than one agent's hands, *From hand to hand* tells whose, in order. A review that asked for a
fix is marked as sent back. If nobody has the task now, the last line is the role it waits for, and leads to the act that
starts an agent. Helpers are left out, since they work inside another's turn, and a part tells its own way on its own page.

Stepping in uses the box every conversation uses, with the same draft, files, notices and rules about when words can go.
Escape puts it away and never stops the agent.

## Where it lives

| What | Where |
| --- | --- |
| Members, duties, where work came from, the way of a task | [core/team.ts](../../src/Daoris.Page/src/core/team.ts) |
| Naming one agent for the opening | `address` in [core/opening.ts](../../src/Daoris.Page/src/core/opening.ts) |
| `Team`, `Holds`, `Tally`, `Everyone` | [organisms/team.tsx](../../src/Daoris.Page/src/organisms/team.tsx) |
| `CrewLine`, `LoadBar`, and `BatonTrack` from top to bottom | [operations/crew](../../src/Daoris.UI/src/operations/crew/line.tsx) in the library |
| Settings opened at one role | `role/<name>` as the target of a visit |

The library had four ways to draw people already. `Workload` and `Participants` speak only Chinese and draw a share of a
capacity no agent has. `CrewBoard` is for arranging a crew, which the settings do here. `MemberList` is for people in an
organisation, with invitations. So the crew family gained one line, and it serves both a member and an agent at work.

## Not done

- Roles are read at the scope the settings were last opened on. A project with roles of its own shows them after that scope
  has been chosen there.
- Only the last review of a task is on its row, so an earlier one that was sent back reads as finished. The story has all.
- A change of maker inside one conversation is told in the story and in [that conversation](173-another-model.md), not in the
  way from hand to hand.
