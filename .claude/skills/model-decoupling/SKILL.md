---
name: model-decoupling
description: Use when you build a feature that uses a language model, an embedding model or any AI service
---
# The model is a deployment choice, not part of the feature

Use models freely, and never let one into the definition of a feature. Specify what the feature does, take the provider
through a seam, and let the deployment decide which model serves it. A feature may depend on a model entirely; it must
not depend on which.

## Why

- The right model differs by deployment: beside a developer's session (a model already in the room, no round trip to
  afford) and as a shared service (throughput and cost) the constraints differ, so one hard-wired choice is wrong in one.
- Models turn over faster than the project. A feature welded to one ages at the speed of the fastest part of the stack.
- A feature must not become unavailable because one provider is absent. A model-first feature returns nothing without an
  endpoint, its author reports the endpoint as blocking, and a design decision gets treated as an external constraint.
  The dependency was never required by the problem, only by the implementation.

## How to apply

- **Write the definition with no model in it.** If you cannot say what the feature does without naming one, the model has
  become part of the specification.
- **Select the provider at the composition root**, by deployment: not inside the feature, and not from a default that
  assumes a runtime is installed.
- **Ask what the feature can do when the provider is absent**: exact matching, structural comparison, counting, ranking
  by overlap. Ship that; let the model raise the ceiling instead of being the floor.
- **Report which tier ran, on every result.** Disclosing only on an empty result is not enough: a caller with results
  reads them as complete.
- **A failure in the model half must not fail the whole.** Wrap it, carry the reason, continue with what works, and never
  swallow cancellation, which belongs to the caller.
- **Where a capability genuinely needs a model**, make its absence an explicit, informative message, not silence or a bare
  error.
- **Give the model only what it is better at.** Not exact comparison, counting or anything with a deterministic answer:
  there it is slower, costlier and less correct.
