# Repository continuity

This repository contains two separate applications: the Unity Forest Expedition game and the original Luminweave puzzle. Determine the active application from the user's request before editing.

For Forest Expedition work, read `docs/FOREST-HANDOFF.md` and `docs/FOREST-PLAN.md` before making changes. The handoff records the latest delivery state; the plan preserves the complete requested backlog. Resume unfinished acceptance work first and incorporate the user's playtest feedback. Do not replace the existing plan with a new idea or mark planned features as implemented.

Preserve the player's actual expedition and control saves. Native diagnostic sessions must remain isolated from ordinary progress. Never reset, delete or hand-edit those saves to make a check pass. Keep Unity builds and native game runs sequential; assign one agent ownership of Unity/GPU execution and use separate file ownership for concurrent work.

Judge visual changes from actual native captures as well as measured checks. Show images directly to the user. Record remaining defects honestly, update the handoff before a session ends, and leave an ordinary test session paused when handing the game back.
