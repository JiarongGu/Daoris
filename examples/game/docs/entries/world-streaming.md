---
name: world-streaming
when: you load or unload world chunks
---
# World streaming

Hydrate neighbours first, so a player turning the camera never sees an unhydrated seam, and never evict the anchor chunk
the player stands in, whatever the memory pressure says.
