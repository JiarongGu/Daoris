# 221. Work across makers and file systems

## One change through the window

On build `290d90a` the desktop staffed a task, ran the project's checks, sent the work to
a different maker for review and landed the reviewed change. A script operated the real
window on a separate Windows desktop. It loaded the shipped page over loopback in the
desktop's development mode so the script could operate the controls. The home was new.
The accounts were already signed in and the project and roles were registered in settings
before launch. This covers the work between sign-in and delivery in [S1](../../ROADMAP.md#s1-the-loop-passes-once-for-real).
It leaves the person's first sign-in, their run and the fresh install for that step.

The test project was a local Git repository with its own `main`. It held a function that
added up minutes, a failing test for grouping them by project and a declaration with a
command check, one wide reading and a manual land. The land command compared the checked
candidate, tree, original head and destination with Git before fast-forwarding a clean
checkout. This was a project choice. Work without a repository still needs none of it.

1. From the project's new conversation, the script chose the team and sent one request.
   It asked for totals per project in descending order with ties in first-seen order,
   keeping zeroes, leaving the input and the old function alone and testing a name
   that also names a property of JavaScript objects.
2. Task 279 ran the builder on `claude-opus-5-6` (requested effort `xhigh`). It implemented
   the function and added the case for `__proto__` on its own copy. The command passed.
   The reader on `gpt-6.3-astra` (requested effort `medium`) reviewed the implementation
   and tests and returned a pass. No one had to relay the change or repeat the request.
3. The script requested and confirmed landing in the window. Delivery reused both results.
   The second display of the passing checks involved no second reading. The window showed
   the work landed. Git on the project confirmed the move from `b810339` to `9e2b0b5`,
   the exact commit made on the copy. The tests passed on the destination, and only
   the main checkout and branch remained.

The builder's earlier message said it had committed without merging. That message is a
record of the builder's turn. The later outcome of the task tells whether the change landed.
