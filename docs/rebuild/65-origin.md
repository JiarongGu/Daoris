# 65. The first issue of 柳岸鸟讯

A birdwatching club wants to start a local bulletin. It needs a separate archive with
version history, a first issue and a sentence to forward to the readers. The club supplies
the time and meeting place. It has no archive, registration, branch name or technical brief
to hand the team. When the editor corrects the meeting place, readers must be able to find
the first version too.

This takes [goal 2](../purpose.md) beyond [the reading club](64-initiative.md). The stand-in
for that trial had already prepared a site. At `9419bb1`, asking Settings to let an editor
take on projects within one workspace failed at `roles.writer.delegates[0].projects`. The
person could name the editor and an existing site. A missing site still called for someone
to create a repository, make its first commit, register it and configure the assignment.
Running `git init` alone leaves no commit for the editor's copy.

## Who decides what to create?

DeepSeek Flash and Claude Opus 5.5 each read the complete purpose in a separate empty
room. DeepSeek proposed assignments for provisioning and a project ledger. Claude proposed
a creation record, a key for retries and a lease on each resource. Both wanted to check
for existing projects and resume incomplete work. A fresh OpenAI reader compared the two
with the current system. It reported GPT-6. GPT-6.3 Astra high was requested and the
adapter did not confirm the variant.

The [Orca index](../entries/orca-index.md) documents preparation and cleanup for worktrees.
Those are useful for temporary copies. We found no evidence there of a way to decide which
requests need a permanent home. Work already has a record, a contact list, a way to wait for
a colleague and a way to deliver the result. We kept that relationship and gave the team
a way to fill the missing destination ([D50](../decisions/D50.md)). The role decides what
the work needs. A plain request can already name a fresh workspace. It needs no Git setup.

## Giving a team this responsibility

In the existing role settings, a writer with access to `split` can be given this contact.

```json
{
  "delegates": [
    { "role": "editor", "workspace": "library", "projects": true }
  ]
}
```

The contact supplies the public duty of the editor even before the first issue. The writer
can also see the names and editor duties of repositories registered in `library`. The
workspace setting covers those repositories and allows a new one. Naming an individual
repository in a contact keeps the authority limited to that target. A workspace override on
an assignment cannot move a repository under the wider grant.

The person can also give a colleague responsibility for work across projects with
`{ "role": "editor", "projects": "any" }`. The assignment then names the destination.
The person can request a new repository directly in the same form. Its workspace and
the new repository name are both required. [Note 134](134-projects-at-the-left.md) follows
a request through two new workspaces without a repository.

For example, the writer can give `split` the following assignment.

```json
{
  "children": [{
    "title": "柳岸鸟讯创刊号",
    "brief": "写明早上 07:40 在芦苇湾集合，归档第一期并交回正文。",
    "role": "editor",
    "workspace": "library",
    "repository": "willow",
    "create": true
  }]
}
```

The example uses a possible name. The writer chooses the actual name. A missing repository
without `create` is reported to the writer. An existing one keeps its registration and
project requirements. The lead receives the result through the original assignment.

## What survives a restart

Work checks the proposed assignments together and records each part, its start and the
lead's wait in the same commit. For a new repository it owes two things before the first
checkout.

1. Copies creates the repository under the local home's `projects/` directory. A folder
   keyed by the workspace name keeps histories apart, even on a disk that folds case.
   Removing a registration leaves the publication in its original workspace. The first
   commit on `main` contains just the opening `daoris.json`. It asks for a reading by
   `reader` and selects [local delivery](49-layer-5.md#land-after-all-pass) with
   `{"land":"git:local","autoLand":true}`. After a pass, the checked version goes into
   that project's own history. The project can change the declaration. The index is
   prepared before the branch is published. A retry can finish an interrupted
   initialisation or recognise the original declaration at the first commit without
   resetting later work.
2. Work records the folder and asks Configuration to create a repository setting in the
   named workspace. The empty replacement hash expects an absent file. An existing
   registration has to agree with the assignment. Once registered, the editor gets an
   ordinary checkout. Delivery reads the receiving project's declaration. Returning the
   working copy leaves the publication in place.

[Record version 36](36-microkernel.md#store-compatibility) carries the creation request and
progress. Opening an older home requires a purge. The trial used fresh homes.

## What happened

On 2026-12-22 a stand-in used the Host console. Before the first request it configured the
accounts, a writer, a publication editor in `library`, an illustrator in `art`, and a reader.
The editor knew where to write the text (`notice.md`) and how to commit. There was no
publication, registered path or assigned repository name. The writer and editor ran
Claude Sonnet 5.5 (medium requested, effort unreported). The reader ran GPT-6.3 Astra high.

Two rehearsals found problems in the first delivery. A review alone left a finished
issue waiting for a landing program. The first implementation of local delivery set
`updateInstead` on the sending Git process. The receiver refused the update, and the
same text went back through writing and reading. Reproducing that refusal in a separate
clone showed where to put the setting. A Delivery test also checks that refusal at an
unchanged destination keeps the candidate for a retry.

On a fresh desktop the stand-in made three requests. Each started from a new console.

- Start a local versioned bulletin and archive its first issue. The writer chose
  `liuan-bird-news`. The stand-in closed the Host when the editor started. Reopening
  the desktop and watching task 156 brought part 216.1 back with a new editor session.
  The reader caught “明早” in the first draft. The request specified a time of day
  (“早上”), leaving the date open. The corrected sentence with 07:40 and 芦苇湾 reached
  `main` at `cbb33e1`, and the writer returned the sentence and its receipt.
- Change the meeting place to 青石桥. The request named only the publication. The team
  used the same registration. At `4516587` the new place and unchanged time were in
  the returned text and the file. The previous issue was still readable at `cbb33e1`.
- Write a private sentence about 秋沙鸭 at 北湾 in an ordinary `fieldnotes` workspace.
  The first attempt stayed out of the archive but stopped for the person. The writer
  had explained the previous review in the result. The independent second reader could
  not confirm that history. We changed the correction brief to explain what the new
  reader can see and where review history belongs. A fresh request with the same words
  went through a correction for invented details. The independent reading passed
  “【内测稿】观鸟社快讯：北湾出现秋沙鸭。” There was still just one registration and
  the publication stayed at `4516587`.

The first check of the trial expected exactly two commits on the line. The reader's
correction made three. We reopened the completed task, checked the actual text and
verified ancestry across the amendment. No request to start the publication was sent
again on that desktop. This was a console trial with configured roles. The outstanding
[window run](../../ROADMAP.md) remains open.

A later review found that removing a registration allowed the same name in a second
workspace to pick up the first one's files. A Windows test reproduced this with
`library` and `Library`. It now checks that the second publication starts empty and
that the first one's history survives. The console trial above preceded this fix.
