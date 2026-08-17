# Ascend Climbing Repro

WIP extraction of the production climbing system for public analysis. The full climbing gym was transferred from the main private project; production geometry, sections, checkpoints, support IDs, patch IDs, normals, and collision authoring are preserved.

Known issues are intentionally not fixed here: grab-held reacquisition/automatic movement, teleport-like deltas, unreliable same-collider edge transfer, and inability to stably exit onto a horizontal surface. The simplified fixture did not reproduce transfer, so the complete gym is included for manual reproduction and external analysis.

Automated startup works (scene loads and the repro player is created). Negative smoke checks may still report `NOT_REPRODUCED`.

Environment: Godot 4.7.1 Mono, .NET 8.

Controls: WASD + mouse look, LMB/RMB hands, F3 compact HUD, F4 acquisition telemetry, R reset. F6–F10 move to authored checkpoints.

Run the interactive gym:

```powershell
godot --path .
```

For a headless startup smoke:

```powershell
godot --path . --headless --quit-after 2
```
