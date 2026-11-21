# Cooperative harpoons — 2026-11-21

- Base: upstream PRs 7–11, verified ancestors of a3900cf; previous local checkout saved as backup/before-upstream-20261121.
- User rule: each angler hits the same fish; large fish require two active reels pointing from the fish toward the same side. Initial alignment threshold: dot product 0.7.
- Capture uses distance to the primary angler (2.2 m), clear line and active pull; stamina affects resistance but never gates capture. Only one catch ID is awarded.
- Unsupported large fish pull anglers with a sine pulse during the existing burst window; release, death and disconnect remove each line independently.
- Root cause of wall penetration: direct transform displacement while hooked, point rays while roaming, and client interpolation from hidden/captured positions.
- [Unity physics queries](https://docs.unity.com/en-us/engine/6000.5/script-reference/unityengine/physics): sweep a body envelope before movement; point rays do not cover fins or fast displacement.
- [ComputePenetration](https://docs.unity.com/en-us/engine/6000.0/script-reference/unityengine/physics/computepenetration): resolve initial overlaps separately; sweeps alone do not recover invalid spawn positions.
- Server movement, spawn positions, released fish and client interpolation must respect solid geometry and excluded vessel/airlock volumes. Tank/cage presentation remains separate.
- Validation: existing EditMode suite, real movement against thin walls/interior/open hatch fixtures, editor host plus independent Windows client using owned harpoon RPCs. Human feel and external Steam remain manual.
