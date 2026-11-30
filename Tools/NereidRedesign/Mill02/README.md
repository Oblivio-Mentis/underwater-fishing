# NEREID catch works, diving stores and companion berth

Open **Nereid catch works.blend** in Blender. Each scene is one reusable assembly. Collections divide the moving drives, service panels, replaceable tooling, bedding and stores. Each object's origin is its real attachment point or spindle axis. Coordinates are metres in the corresponding prefab. The pressure spouts, four treads, two independent presses, fraction gates and cargo travel remain bound to the existing game simulation.

## Editing

Move, reshape or recolour the appropriate objects in the Blender scene, then save the master. To publish the saved designs into their native Unity prefabs and meshes:

```powershell
blender -b -t 2 --python-exit-code 1 --python Tools/NereidRedesign/Mill02/source.py -- --publish
```

The fourteen prefabs are in `Assets/_Game/Nereid/Redesign/Revision02/Mill`. Keep the `unity_name` of a referenced part and the `nereid_swatch` of each material stable. Unity mesh, material and prefab GUIDs are stable. Publishing replaces generated mesh data. Mesh pivots on the two cutting shafts, the take-up drum and the motor impeller are functional. `--inspect` reopens the master and checks named objects, material assignments and triangles without writing to Unity. The separate `--build` option deliberately recreates the Blender master from the parametric source files.

In a stopped expedition scene run **RAID → NEREID Revision 02 → Install catch works and crew fittings** once, then save the scene. Existing first-pass installations are upgraded in place with the two tall separation heads, split drop chutes, raised crew identifiers and open upholstered alcove. The command is undoable and leaves installed scene edits in place on later runs. For automation call `Raid.Nereid.Editor.NereidMillRevision02.Install(vessel.transform)` and save explicitly. Four instances sit under the actual Fish landing anchors and two under the live press roots. Their cleats share the same native mesh and can be selected independently. The existing tread surfaces, roller contacts, gate/sample endpoints, colliders, stock and payouts remain in use. Fixed lighting at each press is aimed onto its working surfaces. The large draw rolls, the open flywheels and the motor impellers follow the active processing batch. Four individual numbered dressing assemblies live under the existing suits. The dispenser trim follows the original cabinet; the companion bedding follows the actual den anchor.

## Reviewing the operating mill

Use a **development build** with its normal local-host startup, an empty throwaway save, sound off and a rendering device. Append `-nereid-four-lane-review "E:/Development/Validation/Mill-run"`. The fixture loads eight identified catches through the server's normal reservoir deposit function, assigns them for processing and confirms one ordinary processing run. After that the game controls every part of their travel and discharge. The review uses the owned diver's camera, then exits.

- `N16.png` is the first instant that four distinct transported bodies occupy different physical belt segments together.
- `lanes.tsv` records the actual cargo ID, nearest physical belt, longitudinal progress and world-space position.
- `frames/frame-00000.jpg` onwards and `frames/timeline.tsv` record the preparation, drop, belt travel and cutting from the standing operator's view. Capture targets 24 fps. Use timeline timestamps to preserve real-time pacing on slower GPUs.
- `result.txt` includes the four simultaneous IDs and payout. The trial also checks that all eight fish leave the tank, that the same bodies travel, and that the first four advance along every belt.

For manual inspection, begin at vessel-local (-3.575, 0.48, -9.23) looking down the operator aisle toward (-3.575, 0.57, -12.59). In the companion berth, approach from (3.4, 0.48, 3.85) and look toward (5.03, 0.44, 3.03).
