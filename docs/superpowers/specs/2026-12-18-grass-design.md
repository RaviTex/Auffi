# Orchard grass

Use Unity 6 Terrain Paint Details on the terrain shared by Level1 and the area blockout. Add three stretches on green ground near the apple trees. Keep the CC0 Kenney sprite in the prototyping folder. Camera-facing grass should part around the player, respond to dense low leaves from both trees and bushes, then recover.

## Approaches

The preferred native brush provides painting, erasing, Undo and terrain patch culling. Use an instanced mesh detail so a custom URP shader can bend the tips. A separate scene brush would isolate the paint but add maintenance. Only switch if native rendering proves too expensive. Avoid individual grass objects and additional per-frame particle reads.
