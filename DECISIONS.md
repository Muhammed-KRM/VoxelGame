# Stratocraft Architectural Decisions Log (Amendment-Only)

> **Purpose:** Prevents AI agents from silently reverting intentional rules or leaving zombie legacy code paths alive.
> **Rule:** Never silently delete a decision. Mark outdated rules as `SUPERSEDED` and add a dated amendment below.

---

### DEC-01 — Strict Single Crosshair Raycast (NO Proximity / Cone Guessing)
- **Status:** ACTIVE (2026-12-29)
- **SUPERSEDED:** Proximity-only `FindNearest*` fallbacks, `dist > 1.8f` look-at bypasses, and wide cone (`dot >= 0.82/0.88`) checks that trigger objects without the crosshair (`+`) directly hitting them.
- **Rule:** Every world interaction (`[E]`, `[K]`, `[RMB]`, molds, racks, kilns, doors, stations, loose bricks, dropped items) MUST hit the target via a central camera crosshair 3D raycast (`Collider`/OBB hit). If `+` is not on the object, interaction MUST NOT fire.

### DEC-02 — Physical-Only Carry for Heavy/Bulky Items (`[F4]` Creative Included)
- **Status:** ACTIVE (2026-12-29)
- **SUPERSEDED:** Placing bricks (`FiredBrick`, `AdobeBrick`), roof tiles (`RoofTile`), ashlar blocks (`AshlarBlock`), filled concrete/mortar buckets (`FreshConcreteBucket`, `GrobetonLevelingBucket`, `RomanPozzolanaConcreteBucket`, `HydraulicResonanceConcreteBucket`, `MortarBucket`), timber planks/logs, doors, or steel beams into hotbar/backpack item stacks.
- **Rule:** These items are NEVER pocket/hotbar inventory items in Survival. In `[F4]` Creative, selecting them spawns them directly into the player's **hands** (physical carry proxy), NOT as a hotbar stack.

### DEC-03 — Viscous Liquid Concrete Pouring (NO Legacy Solid-Cube Ghost)
- **Status:** ACTIVE (2026-12-29)
- **SUPERSEDED:** Legacy green solid-cube ghost placement (`TimberBuildPreviewKind.FreshConcreteBucket` / `"Taze Beton Dokumu"` cube preview in `Stage1TimberPlacementPreviewController.cs`) that intercepted `[RMB]` and skipped real liquid pouring.
- **Rule:** Filled concrete buckets pour viscous liquid concrete into formwork/rebar (with rising fill + compaction rod) or spill as a shallow puddle on open ground.

### DEC-04 — Material-Accurate `[K]` Dismantle
- **Status:** ACTIVE (2026-12-29)
- **SUPERSEDED:** Unconditionally turning any dismantled `RigidTimberBridge` piece into a shoulder wood log / fallen wooden log.
- **Rule:** `[K]` returns the piece's TRUE material (`MasonryBlock` -> brick/stone, `ConcreteElement` -> rubble chunks, `SteelHBeam/Deck` -> steel, wood -> timber).

### DEC-05 — 6 Frozen Fluid Files (`0 diff`)
- **Status:** ACTIVE (Locked)
- **Rule:** Never edit `Assets/_Stratocraft/Physics/Data/FluidCell16.cs`, `Assets/_Stratocraft/Physics/Systems/FluidSimulationSystem.cs`, `Assets/_Stratocraft/Physics/Jobs/FluidCellularAutomataJob.cs`, `Assets/_Stratocraft/Physics/Data/ChunkFluidActivityMask.cs`, `Assets/_Stratocraft/Voxel/Jobs/FluidSurfaceSkirtMesher.cs`, or `Assets/_Stratocraft/Rendering/Shaders/StratocraftFluidSurface.shader` unless the user explicitly unlocks them.
