---
name: fresh-design-pass
description: you plan a foundational redesign, new ideas keep bending to old mechanisms, or a whole-product review is due
---
# The fresh-design pass

Write two designs from a short purpose brief alone, with no code, documents or decisions in hand, survey the prior art,
then have one reader compare all of it with the current product. The value is the comparison, never either design.

Months of context make every new idea arrive shaped like the mechanisms that exist. A design from the purpose alone
cannot inherit those shapes, so it names the gaps the history hides.

## Steps

1. **The purpose brief**: one page, without architecture, names, files, decisions or constraints: what the product is
   for and the goals it must reach, in the owner's words, as the owner confirmed them. What a user must be able to do or
   see bounds a design and is never its purpose; constraints come back at the comparison. It is everything a designer is
   handed.
2. **Independent designs.** Two makers of different model families where two are ready, otherwise two strong models, each
   at its highest reasoning setting, each in its own session, each writing one file from the brief alone. Each design
   records its maker, what it read (the brief by a digest) and whether it saw another answer. Where independence failed
   (one family, a shared session, a glimpse of the other design), the record says so and the pair counts as one view.
3. **The prior-art survey.** One reader lists how comparable products solve the same purpose. Mark each claim
   **confirmed** (read at a cited source now), **from knowledge** (remembered, not read) or **not read**. A route argued
   from an unconfirmed claim says so beside it.
4. **The comparison.** One reader, who may read the code, sets the designs and survey beside the product and writes:
   where the product is worse, ranked by value over effort; the route (evolve, rebuild a part, or adopt from prior art)
   and its reasons; the observations that would flip the route, each checkable; the trial (the one area tried first, the
   baseline recorded before it starts, keep and retire criteria written before it begins); the questions only the owner
   can answer. Its output is a route and a sorted list of requests, never a decision.
5. **The owner's closed questions**: each says what it is, what yes changes, what no changes and where to look, so one
   line answers it. Record each answer as a decision stating the choice and its reason, not the owner's words. An
   unanswered question keeps the recommended default and says so.
6. **Adoption by trial.** Try a structural idea on one area, measure it against the baseline (what a change reads before
   its first edit, time and tokens per change, the main line's red rate, owner interventions) and keep or retire it by
   the criteria of step 4. A retired design stays in the library as reference.

## Limits

- It cannot see live constraints (permissions, data flows, records already written); the comparison brings them back.
- It costs a full design per model: for a foundation or a periodic review, not a feature.
- Adopting one design whole throws away what the comparison found: take the parts it ranks.
- A survey made mostly from knowledge is a starting list, not evidence.
