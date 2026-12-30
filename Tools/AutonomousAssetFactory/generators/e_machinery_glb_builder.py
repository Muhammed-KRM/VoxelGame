"""Stratocraft Otonom 3B Fabrika - BOLUM E Buharli Makine, Ekskavator ve Run Taslari (26 World + 26 FP GLB).

UV-Free COLOR_0 (Color32: R=MaterialID, G=BlackbodyGlow, B=Sharpness/WorkHardening, A=Vertex AO),
0 gomulu doku (+0.0 MB VRAM), BottomCenter_Zero pivot, 1800'ler Viktorya endustriyel pirinc, dovme demir,
percinli kazan celigi, ahsap ve isiyan run kristali siluetleriyle Headless Blender 4.2.16 LTS uzerinde
52 .glb dosyasi (Assets/Art/Generated/Machinery_E/) ve 4-acili/toplu PNG kontrol kartlari uretir.
"""

from __future__ import annotations

import json
import math
import struct
import subprocess
import sys
from dataclasses import dataclass
from pathlib import Path
from typing import Any, Callable

SCRIPT_DIR = Path(__file__).resolve().parent
FACTORY_DIR = SCRIPT_DIR.parent
REPO_ROOT = FACTORY_DIR.parents[1]
if str(FACTORY_DIR) not in sys.path:
    sys.path.insert(0, str(FACTORY_DIR))

# Kanonik MaterialIdCatalog / bake_material_lut.py ID'leri (1..255, 0=Air yasak)
MAT_STONE = 1
MAT_BASALT = 7
MAT_LIMESTONE = 20
MAT_COPPER = 30
MAT_IRON_CAST = 32
MAT_BRASS = 35
MAT_MITHRIL = 37
MAT_ORICHALCUM = 38
MAT_DIVINE_METAL = 40
MAT_COAL = 44
MAT_BRONZE = 50
MAT_STEEL = 51
MAT_SAPPHIRE = 55
MAT_RUBY = 57
MAT_DIAMOND = 58
MAT_DAMASCUS = 60
MAT_OAK = 70
MAT_IRONWOOD = 71
MAT_LEATHER = 75
MAT_PHOENIX_GOLD = 78
MAT_WOOD_PLANK = 121
MAT_STEEL_DARK = 122
MAT_IRON_GRATING = 125
MAT_ASHLAR = 126
MAT_MARBLE = 127
MAT_FIRED_BRICK = 128
MAT_WROUGHT_IRON = 134
MAT_GLASS = 135
MAT_WET_CONCRETE = 146
MAT_CURED_CONCRETE = 147
MAT_STEEL_HBEAM = 148
MAT_STEEL_DECK = 149
MAT_ROPE = 150
MAT_FORMWORK = 152
MAT_WALNUT = 163
MAT_MAGMA = 11


@dataclass(frozen=True)
class MachineryAssetSpec:
    item_id: int
    canonical_name: str
    world_glb: str
    fp_glb: str
    world_dims: tuple[float, float, float]
    fp_dims: tuple[float, float, float]
    poly_budget: int
    fp_mode: str  # "same" | "kit" | "lever"
    sockets: tuple[str, ...]
    kit_accent_mat: int = MAT_BRASS


# BOLUM E (Satir 3582..3607) kanonik 26 varlik tablosu
MACHINERY_SPECS: tuple[MachineryAssetSpec, ...] = (
    MachineryAssetSpec(148, "SteamRockDrill", "steam_rock_drill_world.glb", "steam_rock_drill_fp.glb",
                       (0.42, 0.88, 0.30), (0.20, 0.44, 0.14), 1600, "same",
                       ("Socket_Grip_Main", "Socket_Grip_Offhand", "Socket_DrillTip", "Socket_SteamExhaust")),
    MachineryAssetSpec(149, "CoalChunk", "coal_chunk_world.glb", "coal_chunk_fp.glb",
                       (0.22, 0.16, 0.20), (0.14, 0.10, 0.13), 400, "same",
                       ("Socket_Grip_Main",)),
    MachineryAssetSpec(150, "SteelIngot", "steel_ingot_world.glb", "steel_ingot_fp.glb",
                       (0.28, 0.08, 0.12), (0.22, 0.065, 0.095), 400, "same",
                       ("Socket_Grip_Main",)),
    MachineryAssetSpec(151, "ForgedIronPlate", "forged_iron_plate_world.glb", "forged_iron_plate_fp.glb",
                       (0.66, 0.05, 0.46), (0.34, 0.032, 0.24), 700, "same",
                       ("Socket_Grip_Main", "Socket_Grip_Offhand")),
    MachineryAssetSpec(152, "MachinedShaftAxle", "machined_shaft_axle_world.glb", "machined_shaft_axle_fp.glb",
                       (0.96, 0.15, 0.15), (0.48, 0.08, 0.08), 900, "same",
                       ("Socket_Grip_Main", "Socket_Grip_Offhand", "Socket_AxisCenter")),
    MachineryAssetSpec(153, "RivetFastenerSet", "rivet_fastener_set_world.glb", "rivet_fastener_set_fp.glb",
                       (0.26, 0.11, 0.20), (0.19, 0.085, 0.15), 1100, "same",
                       ("Socket_Grip_Main",)),
    MachineryAssetSpec(154, "GearWheel", "gear_wheel_world.glb", "gear_wheel_fp.glb",
                       (0.64, 0.64, 0.15), (0.30, 0.30, 0.075), 1800, "same",
                       ("Socket_Grip_Main", "Socket_ShaftHub")),
    MachineryAssetSpec(155, "SteamPiston", "steam_piston_world.glb", "steam_piston_fp.glb",
                       (0.36, 0.72, 0.30), (0.20, 0.40, 0.17), 1300, "same",
                       ("Socket_Grip_Main", "Socket_PistonHead", "Socket_CrankPin")),
    MachineryAssetSpec(156, "PressureSafetyValve", "pressure_safety_valve_world.glb", "pressure_safety_valve_fp.glb",
                       (0.26, 0.40, 0.22), (0.18, 0.28, 0.15), 1300, "same",
                       ("Socket_Grip_Main", "Socket_SteamVent", "Socket_GaugeFace")),
    MachineryAssetSpec(157, "MechanicalRelayCoil", "mechanical_relay_coil_world.glb", "mechanical_relay_coil_fp.glb",
                       (0.24, 0.26, 0.20), (0.18, 0.20, 0.15), 1300, "same",
                       ("Socket_Grip_Main", "Socket_WireTerminalL", "Socket_WireTerminalR")),
    MachineryAssetSpec(158, "SteamBoiler", "steam_boiler_world.glb", "steam_boiler_kit_fp.glb",
                       (1.56, 2.25, 1.98), (0.30, 0.24, 0.24), 2600, "kit",
                       ("Socket_Interact", "Socket_FireboxDoor", "Socket_SmokeStack", "Socket_SteamOutlet", "Socket_GaugeFace"),
                       MAT_BRASS),
    MachineryAssetSpec(159, "SteamEngineBlock", "steam_engine_block_world.glb", "steam_engine_kit_fp.glb",
                       (2.05, 1.62, 1.56), (0.30, 0.24, 0.24), 2800, "kit",
                       ("Socket_Interact", "Socket_FlywheelHub", "Socket_SteamIntake", "Socket_TorqueOutput"),
                       MAT_COPPER),
    MachineryAssetSpec(160, "TrackedChassisKit", "tracked_chassis_world.glb", "tracked_chassis_kit_fp.glb",
                       (2.48, 0.94, 3.16), (0.32, 0.22, 0.28), 3200, "kit",
                       ("Socket_TurntableRing", "Socket_EngineMount", "Socket_CabMount"),
                       MAT_STEEL_HBEAM),
    MachineryAssetSpec(161, "ExcavatorBoomAndBucket", "excavator_boom_bucket_world.glb", "excavator_boom_kit_fp.glb",
                       (1.24, 2.08, 3.36), (0.30, 0.24, 0.24), 2600, "kit",
                       ("Socket_BoomPivot", "Socket_BucketTip", "Socket_HoistPulley"),
                       MAT_ORICHALCUM),
    MachineryAssetSpec(162, "SteamExcavatorKit", "steam_excavator_world.glb", "steam_excavator_lever_fp.glb",
                       (2.68, 3.92, 5.20), (0.28, 0.36, 0.26), 4400, "lever",
                       ("Socket_Interact", "Socket_DriverSeat", "Socket_BoilerHatch", "Socket_SmokeStack", "Socket_BucketTip", "Socket_BoomPivot"),
                       MAT_BRASS),
    MachineryAssetSpec(163, "SteamTowerCraneKit", "steam_tower_crane_world.glb", "steam_tower_crane_kit_fp.glb",
                       (2.90, 5.80, 4.40), (0.30, 0.25, 0.24), 3400, "kit",
                       ("Socket_Interact", "Socket_BoilerHatch", "Socket_HookBlock", "Socket_JibTip"),
                       MAT_BRASS),
    MachineryAssetSpec(164, "SteamConcretePumpKit", "steam_concrete_pump_world.glb", "steam_concrete_pump_kit_fp.glb",
                       (1.52, 1.82, 2.48), (0.30, 0.24, 0.24), 2600, "kit",
                       ("Socket_Interact", "Socket_HopperPour", "Socket_PipeOutlet", "Socket_SmokeStack"),
                       MAT_WET_CONCRETE),
    MachineryAssetSpec(165, "RopeSiteHoistKit", "rope_site_hoist_world.glb", "rope_site_hoist_kit_fp.glb",
                       (1.94, 3.08, 1.62), (0.30, 0.24, 0.24), 2200, "kit",
                       ("Socket_Interact", "Socket_WinchCrank", "Socket_HoistHook", "Socket_PulleyApex"),
                       MAT_ROPE),
    MachineryAssetSpec(166, "DryingRuneStone", "drying_rune_stone_world.glb", "drying_rune_stone_fp.glb",
                       (0.50, 0.84, 0.44), (0.20, 0.34, 0.18), 1100, "same",
                       ("Socket_Grip_Main", "Socket_RuneCore"),
                       MAT_PHOENIX_GOLD),
    MachineryAssetSpec(167, "FlameTimeRuneStone", "flame_time_rune_stone_world.glb", "flame_time_rune_stone_fp.glb",
                       (0.50, 0.84, 0.44), (0.20, 0.34, 0.18), 1100, "same",
                       ("Socket_Grip_Main", "Socket_RuneCore"),
                       MAT_RUBY),
    MachineryAssetSpec(168, "CoolingRuneStone", "cooling_rune_stone_world.glb", "cooling_rune_stone_fp.glb",
                       (0.50, 0.84, 0.44), (0.20, 0.34, 0.18), 1100, "same",
                       ("Socket_Grip_Main", "Socket_RuneCore"),
                       MAT_MITHRIL),
    MachineryAssetSpec(169, "BoilerRepairPatchKit", "boiler_repair_patch_kit_world.glb", "boiler_repair_patch_kit_fp.glb",
                       (0.52, 0.28, 0.36), (0.30, 0.18, 0.22), 1400, "same",
                       ("Socket_Grip_Main", "Socket_PatchPlate")),
    MachineryAssetSpec(170, "LatheAndAnvilStation", "lathe_anvil_station_world.glb", "lathe_anvil_kit_fp.glb",
                       (2.24, 1.48, 1.08), (0.30, 0.24, 0.24), 2800, "kit",
                       ("Socket_Interact", "Socket_WorkSurface", "Socket_LatheChuck", "Socket_AnvilHorn", "Socket_TorqueInput"),
                       MAT_STEEL),
    MachineryAssetSpec(171, "MechanicalAssemblyBench", "mechanical_assembly_bench_world.glb", "mechanical_assembly_kit_fp.glb",
                       (2.14, 1.56, 1.04), (0.30, 0.24, 0.24), 2800, "kit",
                       ("Socket_Interact", "Socket_WorkSurface", "Socket_ViseJaw", "Socket_ToolBoard"),
                       MAT_BRONZE),
    MachineryAssetSpec(172, "HeavyMachineryYardBay", "heavy_machinery_yard_bay_world.glb", "heavy_machinery_bay_kit_fp.glb",
                       (3.80, 2.95, 3.30), (0.32, 0.24, 0.26), 2800, "kit",
                       ("Socket_Interact", "Socket_BuildPad", "Socket_GantryHook", "Socket_Console"),
                       MAT_STEEL_HBEAM),
    MachineryAssetSpec(173, "CopperWireSpool", "copper_wire_spool_world.glb", "copper_wire_spool_fp.glb",
                       (0.36, 0.38, 0.36), (0.20, 0.22, 0.20), 1400, "same",
                       ("Socket_Grip_Main", "Socket_WireLead")),
)

HERO_PREVIEW_NAMES: tuple[str, ...] = (
    "SteamExcavatorKit",
    "SteamBoiler",
    "SteamEngineBlock",
    "LatheAndAnvilStation",
    "MechanicalAssemblyBench",
    "DryingRuneStone",
    "FlameTimeRuneStone",
    "CoolingRuneStone",
    "SteamTowerCraneKit",
    "SteamConcretePumpKit",
    "SteamRockDrill",
    "GearWheel",
)

OUTPUT_DIR = REPO_ROOT / "Assets" / "Art" / "Generated" / "Machinery_E"
PREVIEWS_DIR = REPO_ROOT / "BuildLogs" / "Previews"


def _pack_rgba(r: int, g: int, b: int, a: int) -> int:
    u32 = ((r & 0xFF) << 24) | ((g & 0xFF) << 16) | ((b & 0xFF) << 8) | (a & 0xFF)
    return u32 - 0x100000000 if u32 >= 0x80000000 else u32


def _unpack_rgba(packed: int) -> tuple[int, int, int, int]:
    u32 = packed & 0xFFFFFFFF
    return ((u32 >> 24) & 0xFF, (u32 >> 16) & 0xFF, (u32 >> 8) & 0xFF, u32 & 0xFF)


# ==============================================================================
# BLENDER 4.2 BMESH PRIMITIF YARDIMCILARI (0 UV, %100 COLOR_0)
# ==============================================================================


def _m_box(
    bm: Any,
    layer: Any,
    center: tuple[float, float, float],
    size: tuple[float, float, float],
    rgba: tuple[int, int, int, int],
    bevel_amt: float = 0.0,
    rot_euler: tuple[float, float, float] = (0.0, 0.0, 0.0),
) -> None:
    import bmesh  # type: ignore[import-not-found]
    from mathutils import Euler, Vector  # type: ignore[import-not-found]

    packed = _pack_rgba(*rgba)
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    for v in verts:
        v.co.x *= sx
        v.co.y *= sy
        v.co.z *= sz
    min_d = min(sx, sy, sz)
    if bevel_amt > 0.002 and min_d > 0.006:
        edges = list({e for v in verts for e in v.link_edges})
        bev = bmesh.ops.bevel(
            bm,
            geom=list(verts) + edges,
            offset=min_d * bevel_amt,
            offset_type="OFFSET",
            segments=1,
            profile=0.5,
            affect="EDGES",
        )
        all_v = list(bev["verts"])
    else:
        all_v = list(verts)

    rot_m = Euler(rot_euler, "XYZ").to_matrix()
    c_vec = Vector(center)
    seen = set()
    for v in all_v:
        v.co = (rot_m @ v.co) + c_vec
        for f in v.link_faces:
            seen.add(f)
    for f in seen:
        if f[layer] == 0:
            f[layer] = packed


def _m_cyl(
    bm: Any,
    layer: Any,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    r0: float,
    r1: float | None,
    sides: int,
    rgba: tuple[int, int, int, int],
    cap_start: bool = True,
    cap_end: bool = True,
) -> None:
    """p0 -> p1 dogrultusunda keyfi egimli/konik silindir veya kovan uretir."""
    from mathutils import Vector  # type: ignore[import-not-found]

    if r1 is None:
        r1 = r0
    v0 = Vector(p0)
    v1 = Vector(p1)
    axis = v1 - v0
    length = axis.length
    if length < 1e-6 or sides < 3:
        return
    z_dir = axis / length
    ref = Vector((0.0, 1.0, 0.0)) if abs(z_dir.y) < 0.92 else Vector((1.0, 0.0, 0.0))
    u_dir = z_dir.cross(ref).normalized()
    w_dir = z_dir.cross(u_dir).normalized()

    packed = _pack_rgba(*rgba)
    ring0 = []
    ring1 = []
    for i in range(sides):
        ang = 2.0 * math.pi * i / sides
        ca, sa = math.cos(ang), math.sin(ang)
        dir_r = u_dir * ca + w_dir * sa
        ring0.append(bm.verts.new(v0 + dir_r * r0))
        ring1.append(bm.verts.new(v1 + dir_r * r1))

    for i in range(sides):
        ni = (i + 1) % sides
        try:
            f = bm.faces.new((ring0[i], ring0[ni], ring1[ni], ring1[i]))
            f[layer] = packed
        except ValueError:
            pass
    if cap_start and r0 > 1e-5:
        c0 = bm.verts.new(v0)
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((c0, ring0[ni], ring0[i]))
                f[layer] = packed
            except ValueError:
                pass
    if cap_end and r1 > 1e-5:
        c1 = bm.verts.new(v1)
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((c1, ring1[i], ring1[ni]))
                f[layer] = packed
            except ValueError:
                pass


def _m_tube_spine(
    bm: Any,
    layer: Any,
    pts: list[tuple[tuple[float, float, float], float]],
    sides: int,
    rgba: tuple[int, int, int, int],
    cap: bool = True,
) -> None:
    from mathutils import Vector  # type: ignore[import-not-found]

    if len(pts) < 2 or sides < 3:
        return
    packed = _pack_rgba(*rgba)
    rings = []
    prev_u: Any = None
    for idx, (pt, rad) in enumerate(pts):
        p = Vector(pt)
        if idx == 0:
            tan = (Vector(pts[1][0]) - p).normalized()
        elif idx == len(pts) - 1:
            tan = (p - Vector(pts[-2][0])).normalized()
        else:
            tan = (Vector(pts[idx + 1][0]) - Vector(pts[idx - 1][0])).normalized()
        if tan.length < 1e-6:
            tan = Vector((0.0, 1.0, 0.0))
        if prev_u is None:
            ref = Vector((0.0, 0.0, 1.0)) if abs(tan.z) < 0.9 else Vector((1.0, 0.0, 0.0))
            u = tan.cross(ref).normalized()
        else:
            u = prev_u - tan * prev_u.dot(tan)
            if u.length < 1e-5:
                ref = Vector((0.0, 0.0, 1.0)) if abs(tan.z) < 0.9 else Vector((1.0, 0.0, 0.0))
                u = tan.cross(ref).normalized()
            else:
                u.normalize()
        prev_u = u
        w = tan.cross(u).normalized()
        ring = []
        for i in range(sides):
            ang = 2.0 * math.pi * i / sides
            ring.append(bm.verts.new(p + (u * math.cos(ang) + w * math.sin(ang)) * rad))
        rings.append(ring)

    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
                f[layer] = packed
            except ValueError:
                pass
    if cap:
        cs = bm.verts.new(pts[0][0])
        ce = bm.verts.new(pts[-1][0])
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f0 = bm.faces.new((cs, rings[0][ni], rings[0][i]))
                f0[layer] = packed
                f1 = bm.faces.new((ce, rings[-1][i], rings[-1][ni]))
                f1[layer] = packed
            except ValueError:
                pass


def _m_dome(
    bm: Any,
    layer: Any,
    center: tuple[float, float, float],
    radius: float,
    height: float,
    axis: str,
    sign: float,
    sides: int,
    rings_n: int,
    rgba: tuple[int, int, int, int],
) -> None:
    """Yarikure / percin basi / kazan bombeli kapagi."""
    packed = _pack_rgba(*rgba)
    cx, cy, cz = center
    rings = []
    for ri in range(rings_n):
        t = (ri / rings_n) * (math.pi * 0.5)
        r_cur = radius * math.cos(t)
        h_cur = height * math.sin(t) * sign
        ring = []
        for i in range(sides):
            a = 2.0 * math.pi * i / sides
            ca, sa = math.cos(a) * r_cur, math.sin(a) * r_cur
            if axis == "Y":
                pt = (cx + ca, cy + h_cur, cz + sa)
            elif axis == "X":
                pt = (cx + h_cur, cy + ca, cz + sa)
            else:
                pt = (cx + ca, cy + sa, cz + h_cur)
            ring.append(bm.verts.new(pt))
        rings.append(ring)

    tip_pt = (
        (cx, cy + height * sign, cz) if axis == "Y"
        else ((cx + height * sign, cy, cz) if axis == "X" else (cx, cy, cz + height * sign))
    )
    vt = bm.verts.new(tip_pt)
    for ri in range(len(rings) - 1):
        r0, r1 = rings[ri], rings[ri + 1]
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]) if sign > 0 else (r0[ni], r0[i], r1[i], r1[ni]))
                f[layer] = packed
            except ValueError:
                pass
    tr = rings[-1]
    for i in range(sides):
        ni = (i + 1) % sides
        try:
            f = bm.faces.new((vt, tr[i], tr[ni]) if sign > 0 else (vt, tr[ni], tr[i]))
            f[layer] = packed
        except ValueError:
            pass


def _m_rivets_ring(
    bm: Any,
    layer: Any,
    center: tuple[float, float, float],
    radius: float,
    count: int,
    axis: str,
    rivet_r: float,
    rgba: tuple[int, int, int, int],
) -> None:
    cx, cy, cz = center
    for i in range(count):
        a = 2.0 * math.pi * i / count
        ca, sa = math.cos(a) * radius, math.sin(a) * radius
        if axis == "Z":
            pos = (cx + ca, cy + sa, cz)
        elif axis == "X":
            pos = (cx, cy + ca, cz + sa)
        else:
            pos = (cx + ca, cy, cz + sa)
        _m_box(bm, layer, pos, (rivet_r * 1.8, rivet_r * 1.8, rivet_r * 1.8), rgba, bevel_amt=0.25)


def _m_wheel(
    bm: Any,
    layer: Any,
    center: tuple[float, float, float],
    outer_r: float,
    inner_r: float,
    width: float,
    spokes: int,
    axis: str,
    rim_rgba: tuple[int, int, int, int],
    hub_rgba: tuple[int, int, int, int],
    sides: int = 16,
) -> None:
    """Delikli ve kollu Viktorya volan / kasnak / disli cark kasnagi."""
    from mathutils import Vector  # type: ignore[import-not-found]

    cx, cy, cz = center
    half_w = width * 0.5
    packed_rim = _pack_rgba(*rim_rgba)

    def _pt(r: float, ang: float, w: float) -> tuple[float, float, float]:
        ca, sa = math.cos(ang) * r, math.sin(ang) * r
        if axis == "X":
            return (cx + w, cy + ca, cz + sa)
        if axis == "Y":
            return (cx + ca, cy + w, cz + sa)
        return (cx + ca, cy + sa, cz + w)

    ro_f, ro_b, ri_f, ri_b = [], [], [], []
    for i in range(sides):
        ang = 2.0 * math.pi * i / sides
        ro_f.append(bm.verts.new(_pt(outer_r, ang, half_w)))
        ro_b.append(bm.verts.new(_pt(outer_r, ang, -half_w)))
        ri_f.append(bm.verts.new(_pt(inner_r, ang, half_w)))
        ri_b.append(bm.verts.new(_pt(inner_r, ang, -half_w)))

    for i in range(sides):
        ni = (i + 1) % sides
        for quad in (
            (ro_f[i], ro_f[ni], ro_b[ni], ro_b[i]),
            (ri_b[i], ri_b[ni], ri_f[ni], ri_f[i]),
            (ri_f[i], ri_f[ni], ro_f[ni], ro_f[i]),
            (ro_b[i], ro_b[ni], ri_b[ni], ri_b[i]),
        ):
            try:
                f = bm.faces.new(quad)
                f[layer] = packed_rim
            except ValueError:
                pass

    # Merkez gobek + kollar
    hub_r = max(inner_r * 0.28, outer_r * 0.16)
    _m_cyl(bm, layer, _pt(0.0, 0.0, -half_w * 1.25), _pt(0.0, 0.0, half_w * 1.25), hub_r, hub_r, 10, hub_rgba)
    for si in range(spokes):
        ang = 2.0 * math.pi * si / spokes
        p0 = Vector(_pt(hub_r * 0.72, ang, 0.0))
        p1 = Vector(_pt(inner_r * 1.03, ang, 0.0))
        _m_cyl(bm, layer, tuple(p0), tuple(p1), width * 0.24, width * 0.18, 6, rim_rgba)


def _m_beam_truss(
    bm: Any,
    layer: Any,
    p0: tuple[float, float, float],
    p1: tuple[float, float, float],
    w: float,
    h: float,
    bays: int,
    rgba: tuple[int, int, int, int],
    strut_r: float = 0.025,
) -> None:
    """4 kose kirisli ve capraz destekli Viktorya kafes (lattice) bom/kule."""
    from mathutils import Vector  # type: ignore[import-not-found]

    v0, v1 = Vector(p0), Vector(p1)
    axis = v1 - v0
    length = axis.length
    if length < 1e-4:
        return
    d = axis / length
    ref = Vector((1.0, 0.0, 0.0)) if abs(d.x) < 0.85 else Vector((0.0, 1.0, 0.0))
    u = d.cross(ref).normalized() * (w * 0.5)
    v = d.cross(u).normalized() * (h * 0.5)

    corners = (u + v, -u + v, -u - v, u - v)
    # 4 ana kose kirişi
    for off in corners:
        _m_cyl(bm, layer, tuple(v0 + off), tuple(v1 + off), strut_r * 1.35, strut_r * 1.35, 6, rgba)
    # Bolmeli halkalar ve capraz X cubuklar
    for bi in range(bays + 1):
        t = bi / max(1, bays)
        base = v0.lerp(v1, t)
        for ci in range(4):
            c0 = base + corners[ci]
            c1 = base + corners[(ci + 1) % 4]
            _m_cyl(bm, layer, tuple(c0), tuple(c1), strut_r * 0.85, strut_r * 0.85, 4, rgba)
        if bi < bays:
            t2 = (bi + 1) / bays
            nxt = v0.lerp(v1, t2)
            for ci in range(4):
                ni = (ci + 1) % 4
                _m_cyl(bm, layer, tuple(base + corners[ci]), tuple(nxt + corners[ni]), strut_r * 0.72, strut_r * 0.72, 4, rgba)


def _m_crystal_cluster(
    bm: Any,
    layer: Any,
    base: tuple[float, float, float],
    main_r: float,
    main_h: float,
    rgba_main: tuple[int, int, int, int],
    rgba_sub: tuple[int, int, int, int],
) -> None:
    """Fasetli ana run kristali + 4 egimli yan kristal dis."""
    bx, by, bz = base
    _m_cyl(bm, layer, (bx, by, bz), (bx, by + main_h * 0.70, bz), main_r * 0.82, main_r, 6, rgba_main)
    _m_cyl(bm, layer, (bx, by + main_h * 0.70, bz), (bx, by + main_h, bz), main_r, 0.002, 6, rgba_main, cap_start=False)
    for i in range(4):
        ang = i * (math.pi * 0.5) + 0.35
        ox, oz = math.cos(ang) * main_r * 0.78, math.sin(ang) * main_r * 0.78
        sh = main_h * (0.48 + 0.14 * (i % 2))
        tip = (bx + ox * 1.9, by + sh, bz + oz * 1.9)
        mid = (bx + ox * 1.45, by + sh * 0.65, bz + oz * 1.45)
        _m_cyl(bm, layer, (bx + ox * 0.5, by, bz + oz * 0.5), mid, main_r * 0.38, main_r * 0.44, 5, rgba_sub)
        _m_cyl(bm, layer, mid, tip, main_r * 0.44, 0.002, 5, rgba_sub, cap_start=False)


# ==============================================================================
# 26 BENZERSIZ BOLUM E HEYKEL FONKSIYONU
# ==============================================================================


def _sculpt_steam_rock_drill(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 200, 240)
    steel = (MAT_STEEL, 0, 240, 250)
    brass = (MAT_BRASS, 0, 232, 248)
    copper = (MAT_COPPER, 0, 224, 242)
    leather = (MAT_LEATHER, 0, 140, 230)
    # Alt sivri kaya delgi ucu + altigen sap
    _m_cyl(bm, layer, (0.0, 0.0, 0.0), (0.0, 0.14, 0.0), 0.008, 0.030, 6, steel)
    _m_cyl(bm, layer, (0.0, 0.14, 0.0), (0.0, 0.32, 0.0), 0.030, 0.032, 6, steel)
    # Alt mandren / yay bilezigi
    _m_cyl(bm, layer, (0.0, 0.31, 0.0), (0.0, 0.38, 0.0), 0.068, 0.058, 10, iron)
    # Ana buhar silindir govdesi + sogutma kanatcilari
    _m_cyl(bm, layer, (0.0, 0.38, 0.0), (0.0, 0.72, 0.0), 0.072, 0.072, 12, iron)
    for ry in (0.43, 0.49, 0.55, 0.61, 0.67):
        _m_cyl(bm, layer, (0.0, ry, 0.0), (0.0, ry + 0.022, 0.0), 0.088, 0.088, 12, (MAT_STEEL_HBEAM, 0, 215, 245))
    # Iki yan gergi cubugu
    for sx in (-0.095, 0.095):
        _m_cyl(bm, layer, (sx, 0.34, 0.0), (sx, 0.74, 0.0), 0.013, 0.013, 6, steel)
    # Ust buhar dagitim kafasi + egzoz pirinc kubbesi
    _m_box(bm, layer, (0.0, 0.75, 0.0), (0.18, 0.07, 0.15), brass, bevel_amt=0.18)
    _m_dome(bm, layer, (0.0, 0.785, 0.0), 0.065, 0.06, "Y", 1.0, 12, 3, brass)
    # Yan buhar manifoldu + bakir spiral hortum + manometre
    _m_cyl(bm, layer, (0.07, 0.60, 0.0), (0.16, 0.60, 0.0), 0.036, 0.036, 8, brass)
    _m_cyl(bm, layer, (0.16, 0.56, 0.02), (0.16, 0.56, 0.065), 0.042, 0.042, 12, brass)
    _m_cyl(bm, layer, (0.16, 0.56, 0.065), (0.16, 0.56, 0.075), 0.032, 0.032, 12, (MAT_GLASS, 0, 245, 250))
    _m_tube_spine(bm, layer, [
        ((0.15, 0.58, -0.02), 0.016), ((0.18, 0.48, -0.06), 0.016),
        ((0.13, 0.39, -0.08), 0.016), ((0.06, 0.40, -0.05), 0.016),
    ], 6, copper)
    # T-tutma kollari + deri kılıf + pirinc tetik
    _m_cyl(bm, layer, (-0.21, 0.75, 0.0), (0.21, 0.75, 0.0), 0.018, 0.018, 8, iron)
    for sx in (-0.17, 0.17):
        _m_cyl(bm, layer, (sx - 0.04, 0.75, 0.0), (sx + 0.04, 0.75, 0.0), 0.026, 0.026, 8, leather)
    _m_box(bm, layer, (0.12, 0.71, 0.0), (0.07, 0.018, 0.026), brass)


def _sculpt_coal_chunk(bm: Any, layer: Any) -> None:
    coal = (MAT_COAL, 0, 195, 225)
    dark = (MAT_BASALT, 0, 165, 200)
    # Kirilmis katmanli bitumlu komur kutlesi
    _m_box(bm, layer, (0.0, 0.07, 0.0), (0.18, 0.12, 0.16), coal, bevel_amt=0.28, rot_euler=(0.12, 0.25, 0.08))
    _m_box(bm, layer, (0.05, 0.10, -0.03), (0.11, 0.10, 0.11), dark, bevel_amt=0.26, rot_euler=(-0.3, 0.6, 0.2))
    _m_box(bm, layer, (-0.06, 0.05, 0.04), (0.10, 0.08, 0.10), coal, bevel_amt=0.24, rot_euler=(0.2, -0.45, -0.15))
    _m_box(bm, layer, (-0.01, 0.12, 0.01), (0.09, 0.06, 0.09), (MAT_COAL, 0, 235, 240), bevel_amt=0.22, rot_euler=(0.4, 0.15, 0.5))


def _sculpt_steel_ingot(bm: Any, layer: Any) -> None:
    # Trapezoid karbonlu celik kulcesi (egimli yan yuzeyler + ust muhur olugu)
    p = _pack_rgba(MAT_STEEL, 0, 242, 248)
    pb = _pack_rgba(MAT_DAMASCUS, 0, 228, 240)
    bot = [bm.verts.new((-0.14, 0.0, -0.06)), bm.verts.new((0.14, 0.0, -0.06)),
           bm.verts.new((0.14, 0.0, 0.06)), bm.verts.new((-0.14, 0.0, 0.06))]
    top = [bm.verts.new((-0.11, 0.072, -0.042)), bm.verts.new((0.11, 0.072, -0.042)),
           bm.verts.new((0.11, 0.072, 0.042)), bm.verts.new((-0.11, 0.072, 0.042))]
    f_b = bm.faces.new((bot[3], bot[2], bot[1], bot[0]))
    f_b[layer] = pb
    f_t = bm.faces.new((top[0], top[1], top[2], top[3]))
    f_t[layer] = p
    for i in range(4):
        ni = (i + 1) % 4
        f = bm.faces.new((bot[i], bot[ni], top[ni], top[i]))
        f[layer] = p
    _m_box(bm, layer, (0.0, 0.075, 0.0), (0.12, 0.012, 0.045), (MAT_BRONZE, 0, 225, 240), bevel_amt=0.15)


def _sculpt_forged_iron_plate(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    edge = (MAT_STEEL_HBEAM, 0, 225, 246)
    rivet = (MAT_STEEL, 0, 248, 254)
    _m_box(bm, layer, (0.0, 0.018, 0.0), (0.64, 0.032, 0.44), iron, bevel_amt=0.14)
    _m_box(bm, layer, (0.0, 0.034, 0.0), (0.56, 0.008, 0.36), edge, bevel_amt=0.10)
    for rx in (-0.27, -0.09, 0.09, 0.27):
        for rz in (-0.17, 0.17):
            _m_box(bm, layer, (rx, 0.041, rz), (0.022, 0.016, 0.022), rivet, bevel_amt=0.30)


def _sculpt_machined_shaft_axle(bm: Any, layer: Any) -> None:
    steel = (MAT_STEEL, 0, 246, 252)
    dark = (MAT_WROUGHT_IRON, 0, 200, 236)
    bronze = (MAT_BRONZE, 0, 234, 248)
    # X ekseni boyunca kademeli tornalanmis mil + iki yatak burcu + flans
    _m_cyl(bm, layer, (-0.47, 0.075, 0.0), (-0.34, 0.075, 0.0), 0.032, 0.032, 12, steel)
    _m_cyl(bm, layer, (-0.34, 0.075, 0.0), (-0.24, 0.075, 0.0), 0.048, 0.048, 12, bronze)
    _m_cyl(bm, layer, (-0.24, 0.075, 0.0), (0.24, 0.075, 0.0), 0.042, 0.042, 14, steel)
    _m_cyl(bm, layer, (0.24, 0.075, 0.0), (0.34, 0.075, 0.0), 0.048, 0.048, 12, bronze)
    _m_cyl(bm, layer, (0.34, 0.075, 0.0), (0.47, 0.075, 0.0), 0.032, 0.032, 12, steel)
    # Orta flans + percinler + kama kanali
    for fx in (-0.16, 0.16):
        _m_cyl(bm, layer, (fx - 0.018, 0.075, 0.0), (fx + 0.018, 0.075, 0.0), 0.074, 0.074, 14, dark)
        _m_rivets_ring(bm, layer, (fx, 0.075, 0.0), 0.058, 6, "X", 0.008, steel)
    _m_box(bm, layer, (0.0, 0.118, 0.0), (0.18, 0.016, 0.018), dark)


def _sculpt_rivet_fastener_set(bm: Any, layer: Any) -> None:
    wood = (MAT_OAK, 0, 145, 224)
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    steel = (MAT_STEEL, 0, 246, 252)
    brass = (MAT_BRASS, 0, 235, 248)
    # Acik ahsap tepsi + demir kose bantlari
    _m_box(bm, layer, (0.0, 0.012, 0.0), (0.25, 0.024, 0.19), wood, bevel_amt=0.08)
    for sx in (-0.118, 0.118):
        _m_box(bm, layer, (sx, 0.048, 0.0), (0.014, 0.048, 0.19), wood)
    for sz in (-0.088, 0.088):
        _m_box(bm, layer, (0.0, 0.046, sz), (0.220, 0.044, 0.014), iron)
    # 8 dik celik percin + 2 pirinc altigen somun
    for ix, rx in enumerate((-0.078, -0.028, 0.022, 0.072)):
        for iz, rz in enumerate((-0.036, 0.036)):
            col = steel if (ix + iz) % 2 == 0 else brass
            _m_cyl(bm, layer, (rx, 0.022, rz), (rx, 0.082, rz), 0.011, 0.011, 8, iron)
            _m_dome(bm, layer, (rx, 0.082, rz), 0.019, 0.018, "Y", 1.0, 8, 2, col)


def _sculpt_gear_wheel(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 215, 244)
    steel = (MAT_STEEL, 0, 240, 250)
    brass = (MAT_BRONZE, 0, 238, 252)
    cy = 0.32
    # Z ekseni etrafinda dikey 16-disli Viktorya disli carki
    _m_wheel(bm, layer, (0.0, cy, 0.0), 0.275, 0.215, 0.11, 5, "Z", iron, brass, sides=20)
    teeth = 16
    for i in range(teeth):
        ang = 2.0 * math.pi * i / teeth
        tx = math.cos(ang) * 0.295
        ty = cy + math.sin(ang) * 0.295
        _m_box(bm, layer, (tx, ty, 0.0), (0.052, 0.038, 0.105), steel, bevel_amt=0.14, rot_euler=(0.0, 0.0, ang))
    # Merkezi kama yuvali bronz burc
    _m_cyl(bm, layer, (0.0, cy, -0.075), (0.0, cy, 0.075), 0.076, 0.076, 12, brass)
    _m_rivets_ring(bm, layer, (0.0, cy, 0.07), 0.056, 6, "Z", 0.008, steel)


def _sculpt_steam_piston(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 215, 244)
    steel = (MAT_STEEL, 0, 248, 254)
    brass = (MAT_BRASS, 0, 238, 250)
    copper = (MAT_COPPER, 0, 224, 244)
    # Alt biyel kolu yatak gozu (crank big end)
    _m_cyl(bm, layer, (0.0, 0.08, -0.06), (0.0, 0.08, 0.06), 0.085, 0.085, 14, bronze_or_iron := (MAT_BRONZE, 0, 230, 246))
    _m_cyl(bm, layer, (0.0, 0.08, -0.075), (0.0, 0.08, 0.075), 0.044, 0.044, 12, steel)
    # Dovme konik biyel kolu + yan guclendirme kanatlari
    _m_box(bm, layer, (0.0, 0.28, 0.0), (0.062, 0.34, 0.048), steel, bevel_amt=0.18)
    _m_cyl(bm, layer, (-0.06, 0.44, 0.0), (0.06, 0.44, 0.0), 0.038, 0.038, 10, brass)
    # Piston kafasi + 3 bronz/bakir kompresyon segman halkasi
    _m_cyl(bm, layer, (0.0, 0.40, 0.0), (0.0, 0.69, 0.0), 0.145, 0.145, 18, iron)
    for ry in (0.48, 0.56, 0.63):
        _m_cyl(bm, layer, (0.0, ry, 0.0), (0.0, ry + 0.024, 0.0), 0.156, 0.156, 18, brass if ry > 0.5 else copper)
    _m_dome(bm, layer, (0.0, 0.69, 0.0), 0.145, 0.035, "Y", 1.0, 16, 2, steel)
    _m_cyl(bm, layer, (0.14, 0.53, 0.0), (0.18, 0.53, 0.0), 0.024, 0.024, 8, bronze_or_iron)


def _sculpt_pressure_safety_valve(bm: Any, layer: Any) -> None:
    brass = (MAT_BRASS, 0, 240, 252)
    bronze = (MAT_BRONZE, 0, 224, 244)
    copper = (MAT_COPPER, 0, 232, 246)
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    # Alt flans + pirinc govde
    _m_cyl(bm, layer, (0.0, 0.0, 0.0), (0.0, 0.035, 0.0), 0.105, 0.105, 12, bronze)
    _m_rivets_ring(bm, layer, (0.0, 0.035, 0.0), 0.082, 6, "Y", 0.010, iron)
    _m_cyl(bm, layer, (0.0, 0.035, 0.0), (0.0, 0.17, 0.0), 0.068, 0.056, 12, brass)
    # Yay kafesi (2 dikey cubuk) + bakir spiral yay halkalari
    for sx in (-0.065, 0.065):
        _m_cyl(bm, layer, (sx, 0.16, 0.0), (sx, 0.34, 0.0), 0.012, 0.012, 6, bronze)
    for sy in (0.19, 0.22, 0.25, 0.28, 0.31):
        _m_cyl(bm, layer, (0.0, sy, 0.0), (0.0, sy + 0.016, 0.0), 0.044, 0.044, 10, copper)
    # Ust kapak + dudulu egzoz borusu + manometre saati + tahliye kolu
    _m_box(bm, layer, (0.0, 0.345, 0.0), (0.15, 0.03, 0.07), brass, bevel_amt=0.16)
    _m_cyl(bm, layer, (-0.045, 0.10, 0.0), (-0.12, 0.12, 0.0), 0.032, 0.026, 10, brass)
    _m_cyl(bm, layer, (0.0, 0.11, 0.05), (0.0, 0.11, 0.095), 0.052, 0.052, 14, brass)
    _m_cyl(bm, layer, (0.0, 0.11, 0.095), (0.0, 0.11, 0.104), 0.042, 0.042, 14, (MAT_GLASS, 0, 248, 252))
    _m_box(bm, layer, (0.06, 0.37, 0.0), (0.18, 0.020, 0.026), iron, rot_euler=(0.0, 0.0, -0.22))


def _sculpt_mechanical_relay_coil(bm: Any, layer: Any) -> None:
    walnut = (MAT_WALNUT, 0, 155, 224)
    copper = (MAT_COPPER, 0, 236, 250)
    brass = (MAT_BRASS, 0, 244, 252)
    iron = (MAT_WROUGHT_IRON, 0, 205, 238)
    # Ceviz kaide + 4 pirinc baglanti terminali
    _m_box(bm, layer, (0.0, 0.022, 0.0), (0.24, 0.044, 0.19), walnut, bevel_amt=0.15)
    for tx in (-0.095, 0.095):
        for tz in (-0.068, 0.068):
            _m_cyl(bm, layer, (tx, 0.042, tz), (tx, 0.088, tz), 0.015, 0.015, 8, brass)
    # Cift bakir sargili bobin kulesi
    for bx in (-0.048, 0.048):
        _m_cyl(bm, layer, (bx, 0.044, 0.0), (bx, 0.062, 0.0), 0.042, 0.042, 12, brass)
        _m_cyl(bm, layer, (bx, 0.062, 0.0), (bx, 0.195, 0.0), 0.036, 0.036, 14, copper)
        _m_cyl(bm, layer, (bx, 0.195, 0.0), (bx, 0.212, 0.0), 0.042, 0.042, 12, brass)
        # Bobin sarim izi
        for ry in (0.095, 0.130, 0.165):
            _m_cyl(bm, layer, (bx, ry, 0.0), (bx, ry + 0.012, 0.0), 0.040, 0.040, 12, (MAT_ORICHALCUM, 0, 240, 248))
    # Ust demir armatur koprusu + yayli salter kolu
    _m_box(bm, layer, (0.0, 0.228, 0.0), (0.145, 0.022, 0.048), iron, bevel_amt=0.15)
    _m_box(bm, layer, (0.055, 0.248, 0.05), (0.022, 0.022, 0.11), brass, rot_euler=(-0.38, 0.0, 0.0))


def _sculpt_steam_boiler(bm: Any, layer: Any) -> None:
    steel_d = (MAT_STEEL_DARK, 0, 212, 238)
    iron = (MAT_WROUGHT_IRON, 0, 198, 232)
    steel = (MAT_STEEL, 0, 236, 248)
    brass = (MAT_BRASS, 0, 240, 252)
    copper = (MAT_COPPER, 0, 224, 244)
    brick = (MAT_FIRED_BRICK, 0, 155, 226)
    ember = (MAT_MAGMA, 195, 245, 255)
    # Alt tugla ocak etegi + cift dokum besik ayak
    _m_box(bm, layer, (0.0, 0.18, 0.0), (1.36, 0.36, 1.72), brick, bevel_amt=0.06)
    for sz in (-0.58, 0.58):
        _m_box(bm, layer, (0.0, 0.44, sz), (1.32, 0.26, 0.24), iron, bevel_amt=0.12)
    # Ana yatay percinli silindir kazan govdesi
    _m_cyl(bm, layer, (0.0, 1.02, -0.84), (0.0, 1.02, 0.84), 0.56, 0.56, 20, steel_d)
    _m_dome(bm, layer, (0.0, 1.02, 0.84), 0.56, 0.16, "Z", 1.0, 20, 3, iron)
    _m_dome(bm, layer, (0.0, 1.02, -0.84), 0.56, 0.15, "Z", -1.0, 20, 3, iron)
    # 3 percinli celik takviye kusagi
    for bz in (-0.42, 0.0, 0.42):
        _m_cyl(bm, layer, (0.0, 1.02, bz - 0.045), (0.0, 1.02, bz + 0.045), 0.585, 0.585, 20, iron)
        _m_rivets_ring(bm, layer, (0.0, 1.02, bz), 0.59, 12, "Z", 0.018, steel)
    # On ates kutusu kapisi + kor isigi + pirinc mandal
    _m_box(bm, layer, (0.0, 0.88, 0.96), (0.50, 0.40, 0.08), iron, bevel_amt=0.14)
    _m_box(bm, layer, (0.0, 0.88, 0.99), (0.34, 0.14, 0.03), ember)
    _m_box(bm, layer, (0.18, 0.88, 1.01), (0.08, 0.03, 0.04), brass)
    # Ust pirinc buhar kubbesi + emniyet valfi + genisletilmis dokum baca
    _m_cyl(bm, layer, (0.0, 1.54, -0.18), (0.0, 1.76, -0.18), 0.24, 0.24, 14, brass)
    _m_dome(bm, layer, (0.0, 1.76, -0.18), 0.24, 0.18, "Y", 1.0, 14, 3, brass)
    _m_cyl(bm, layer, (0.0, 1.50, 0.52), (0.0, 2.16, 0.52), 0.16, 0.20, 12, iron)
    _m_cyl(bm, layer, (0.0, 2.14, 0.52), (0.0, 2.24, 0.52), 0.24, 0.22, 12, brass)
    # On pirinc basinc saati + yan bakir buhar borulari
    _m_cyl(bm, layer, (0.34, 1.32, 0.88), (0.34, 1.32, 0.97), 0.12, 0.12, 14, brass)
    _m_cyl(bm, layer, (0.34, 1.32, 0.97), (0.34, 1.32, 0.99), 0.095, 0.095, 14, (MAT_GLASS, 0, 248, 252))
    _m_tube_spine(bm, layer, [
        ((0.20, 1.68, -0.18), 0.042), ((0.56, 1.55, -0.18), 0.042),
        ((0.64, 1.02, -0.18), 0.042), ((0.64, 0.50, -0.18), 0.042),
    ], 8, copper)
    _m_cyl(bm, layer, (-0.56, 1.15, -0.45), (-0.76, 1.15, -0.45), 0.055, 0.055, 10, brass)


def _sculpt_steam_engine_block(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel_d = (MAT_STEEL_HBEAM, 0, 218, 242)
    steel = (MAT_STEEL, 0, 244, 252)
    walnut = (MAT_WALNUT, 0, 150, 224)
    brass = (MAT_BRASS, 0, 238, 252)
    copper = (MAT_COPPER, 0, 226, 244)
    # Agir dokum yatak kaidesi (bedplate)
    _m_box(bm, layer, (0.0, 0.14, 0.0), (1.92, 0.28, 1.24), iron, bevel_amt=0.08)
    _m_box(bm, layer, (-0.18, 0.34, -0.08), (1.42, 0.18, 0.72), steel_d, bevel_amt=0.08)
    # Solda maun kapli yatay buhar silindiri + pirinc kapaklar
    _m_cyl(bm, layer, (-0.88, 0.68, -0.12), (-0.18, 0.68, -0.12), 0.32, 0.32, 16, walnut)
    for cx in (-0.88, -0.52, -0.18):
        _m_cyl(bm, layer, (cx - 0.03, 0.68, -0.12), (cx + 0.03, 0.68, -0.12), 0.345, 0.345, 16, brass)
    # Piston kolu + kizak cubuklari + biyel kolu
    _m_cyl(bm, layer, (-0.18, 0.68, -0.12), (0.58, 0.68, -0.12), 0.055, 0.055, 10, steel)
    _m_box(bm, layer, (0.24, 0.68, -0.12), (0.18, 0.22, 0.24), brass, bevel_amt=0.14)
    for gy in (0.52, 0.84):
        _m_cyl(bm, layer, (-0.14, gy, -0.12), (0.48, gy, -0.12), 0.026, 0.026, 8, steel)
    # Sagda buyuk 6-kollu dokum volan + bronz gobek
    _m_wheel(bm, layer, (0.58, 0.78, 0.44), 0.66, 0.54, 0.16, 6, "Z", iron, brass, sides=20)
    _m_cyl(bm, layer, (0.58, 0.78, -0.26), (0.58, 0.78, 0.58), 0.095, 0.095, 12, steel)
    # Watt santrifuj governor (donen 2 pirinc kure!)
    _m_cyl(bm, layer, (-0.42, 0.96, -0.12), (-0.42, 1.54, -0.12), 0.032, 0.028, 8, brass)
    for sx in (-0.20, 0.20):
        _m_cyl(bm, layer, (-0.42, 1.48, -0.12), (-0.42 + sx, 1.24, -0.12), 0.015, 0.015, 6, steel)
        _m_dome(bm, layer, (-0.42 + sx, 1.24, -0.12), 0.068, 0.068, "Y", 1.0, 10, 3, brass)
        _m_dome(bm, layer, (-0.42 + sx, 1.24, -0.12), 0.068, 0.068, "Y", -1.0, 10, 3, brass)
    # Bakir buhar giris borusu (silindir -> govde yatak flansi, bosluksuz baglanti!)
    _m_tube_spine(bm, layer, [
        ((-0.62, 0.98, -0.12), 0.048), ((-0.62, 1.22, -0.52), 0.048),
        ((-0.18, 1.22, -0.62), 0.048), ((0.22, 0.85, -0.62), 0.048),
        ((0.22, 0.28, -0.62), 0.048),
    ], 8, copper)
    _m_cyl(bm, layer, (0.22, 0.26, -0.62), (0.22, 0.34, -0.62), 0.088, 0.088, 10, brass)


def _add_crawler_tracks(bm: Any, layer: Any, track_x: float = 0.96, track_len: float = 2.96, track_h: float = 0.62) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 198, 232)
    steel_d = (MAT_STEEL_HBEAM, 0, 212, 240)
    tread = (MAT_IRON_GRATING, 0, 200, 226)
    brass = (MAT_BRONZE, 0, 224, 242)
    half_l = track_len * 0.5 - 0.28
    r = track_h * 0.5
    for sx in (-track_x, track_x):
        _m_box(bm, layer, (sx, r, 0.0), (0.48, r * 1.18, half_l * 2.0), steel_d, bevel_amt=0.10)
        # On ve arka buyuk kasnak/cerk tekerlekler
        for sz in (-half_l, half_l):
            _m_cyl(bm, layer, (sx - 0.26, r, sz), (sx + 0.26, r, sz), r * 0.92, r * 0.92, 14, iron)
            _m_cyl(bm, layer, (sx - 0.28, r, sz), (sx + 0.28, r, sz), r * 0.42, r * 0.42, 10, brass)
        # 4 alt yol makarasi
        for rz in (-0.82, -0.28, 0.28, 0.82):
            _m_cyl(bm, layer, (sx - 0.25, 0.16, rz), (sx + 0.25, 0.16, rz), 0.13, 0.13, 10, iron)
        # Palet pabuc tirnaklari (ust ve alt sira)
        for i in range(9):
            pz = -half_l + (i / 8.0) * (half_l * 2.0)
            _m_box(bm, layer, (sx, 0.04, pz), (0.58, 0.08, 0.22), tread)
            _m_box(bm, layer, (sx, track_h - 0.03, pz), (0.58, 0.08, 0.22), tread)
        # On/arka yuvarlatilmis palet bantlari
        for sz in (-half_l, half_l):
            sgn = -1.0 if sz < 0 else 1.0
            for ai in range(4):
                ang = -math.pi * 0.4 + (ai / 3.0) * math.pi * 0.8
                py = r + math.sin(ang) * r
                pz = sz + sgn * math.cos(ang) * r
                _m_box(bm, layer, (sx, py, pz), (0.58, 0.09, 0.18), tread, rot_euler=(ang * -sgn, 0.0, 0.0))


def _sculpt_tracked_chassis_kit(bm: Any, layer: Any) -> None:
    _add_crawler_tracks(bm, layer, track_x=0.92, track_len=3.02, track_h=0.62)
    steel_d = (MAT_STEEL_HBEAM, 0, 218, 242)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    brass = (MAT_BRASS, 0, 238, 250)
    # Orta H-kiris capraz sasi govdesi
    _m_box(bm, layer, (0.0, 0.46, 0.0), (1.76, 0.24, 1.88), steel_d, bevel_amt=0.06)
    for sz in (-0.72, 0.72):
        _m_box(bm, layer, (0.0, 0.42, sz), (2.22, 0.18, 0.24), iron)
    # Merkez doner kule disli yatagi (slewing ring!)
    _m_cyl(bm, layer, (0.0, 0.58, 0.0), (0.0, 0.76, 0.0), 0.78, 0.78, 20, iron)
    _m_cyl(bm, layer, (0.0, 0.76, 0.0), (0.0, 0.88, 0.0), 0.66, 0.66, 20, brass)
    _m_rivets_ring(bm, layer, (0.0, 0.89, 0.0), 0.58, 12, "Y", 0.028, (MAT_STEEL, 0, 244, 252))


def _sculpt_excavator_boom_and_bucket(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel = (MAT_STEEL, 0, 242, 250)
    orich = (MAT_ORICHALCUM, 0, 224, 244)
    brass = (MAT_BRASS, 0, 238, 250)
    oak = (MAT_IRONWOOD, 0, 148, 222)
    # Destek kizaklari (yerde duz dursun)
    for sx in (-0.42, 0.42):
        _m_box(bm, layer, (sx, 0.08, -0.45), (0.18, 0.16, 2.25), oak, bevel_amt=0.08)
    # Ana kafes bom (-1.45 -> +0.85)
    _m_beam_truss(bm, layer, (0.0, 0.24, -1.45), (0.0, 1.84, 0.62), 0.56, 0.44, 5, iron, strut_r=0.036)
    _m_cyl(bm, layer, (-0.36, 0.24, -1.45), (0.36, 0.24, -1.45), 0.10, 0.10, 10, brass)
    # Dipper kolu
    _m_beam_truss(bm, layer, (0.0, 1.84, 0.62), (0.0, 0.58, 1.32), 0.34, 0.28, 3, orich, strut_r=0.028)
    _m_wheel(bm, layer, (0.0, 1.90, 0.64), 0.24, 0.16, 0.12, 4, "X", brass, steel, sides=12)
    # Disli kepce (5 celik dis!)
    _m_box(bm, layer, (0.0, 0.34, 1.28), (0.96, 0.62, 0.68), steel_d := (MAT_STEEL_HBEAM, 0, 222, 244), bevel_amt=0.08)
    _m_box(bm, layer, (0.0, 0.08, 1.34), (1.02, 0.12, 0.72), iron)
    for tx in (-0.38, -0.19, 0.0, 0.19, 0.38):
        _m_cyl(bm, layer, (tx, 0.09, 1.66), (tx, 0.08, 1.92), 0.055, 0.012, 5, steel)
    # Cift buhar/hidrolik piston silindiri
    for sx in (-0.26, 0.26):
        _m_cyl(bm, layer, (sx, 0.26, -0.82), (sx, 1.05, 0.12), 0.068, 0.068, 8, brass)
        _m_cyl(bm, layer, (sx, 1.05, 0.12), (sx, 1.50, 0.42), 0.036, 0.036, 8, steel)


def _sculpt_steam_excavator(bm: Any, layer: Any) -> None:
    """CENTERPIECE HERO: Tam 1890'lar Viktorya Buharli Paletli Ekskavator!"""
    _add_crawler_tracks(bm, layer, track_x=0.98, track_len=3.20, track_h=0.66)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel_d = (MAT_STEEL_HBEAM, 0, 220, 244)
    steel = (MAT_STEEL, 0, 246, 254)
    brass = (MAT_BRASS, 0, 240, 252)
    bronze = (MAT_BRONZE, 0, 226, 246)
    copper = (MAT_COPPER, 0, 228, 244)
    wood = (MAT_IRONWOOD, 0, 152, 226)
    glass = (MAT_GLASS, 0, 250, 254)
    ember = (MAT_MAGMA, 195, 248, 255)
    rope = (MAT_ROPE, 0, 145, 224)

    # Sasi & doner tabla
    _m_box(bm, layer, (0.0, 0.50, -0.10), (1.84, 0.24, 2.00), steel_d, bevel_amt=0.06)
    _m_cyl(bm, layer, (0.0, 0.62, -0.10), (0.0, 0.86, -0.10), 0.78, 0.78, 18, brass)

    # Ana operator kabini + arka makine dairesi
    _m_box(bm, layer, (0.0, 1.48, -0.35), (1.92, 1.24, 2.45), wood, bevel_amt=0.04)
    # Alt celik kusak & percinli kose dikmeleri
    _m_box(bm, layer, (0.0, 1.02, -0.35), (2.02, 0.34, 2.55), iron, bevel_amt=0.06)
    _m_box(bm, layer, (0.0, 2.18, -0.35), (2.08, 0.16, 2.66), steel_d, bevel_amt=0.10)
    # On ve yan Viktorya kemer camlari (pirinc cerceve)
    _m_box(bm, layer, (0.0, 1.62, 0.89), (1.42, 0.62, 0.06), glass)
    _m_box(bm, layer, (0.0, 1.62, 0.87), (1.52, 0.06, 0.10), brass)
    for sx in (-0.98, 0.98):
        _m_box(bm, layer, (sx, 1.62, 0.12), (0.06, 0.58, 0.88), glass)

    # Arka dikey buhar kazani + pirinc kusaklar + uzun genisletilmis baca + kor kapisi
    _m_cyl(bm, layer, (0.0, 1.05, -1.32), (0.0, 2.58, -1.32), 0.58, 0.58, 16, steel_d)
    for by in (1.58, 2.15):
        _m_cyl(bm, layer, (0.0, by, -1.32), (0.0, by + 0.07, -1.32), 0.61, 0.61, 16, brass)
    _m_dome(bm, layer, (0.0, 2.58, -1.32), 0.58, 0.18, "Y", 1.0, 16, 3, iron)
    _m_cyl(bm, layer, (0.0, 2.72, -1.32), (0.0, 3.74, -1.32), 0.17, 0.22, 12, iron)
    _m_cyl(bm, layer, (0.0, 3.70, -1.32), (0.0, 3.84, -1.32), 0.27, 0.24, 12, brass)
    _m_box(bm, layer, (0.0, 1.38, -1.91), (0.42, 0.34, 0.08), ember)
    _m_cyl(bm, layer, (0.58, 2.25, -1.32), (0.76, 2.25, -1.32), 0.14, 0.14, 10, brass)
    # Yan bakir buhar borusu
    _m_tube_spine(bm, layer, [
        ((0.46, 2.42, -1.18), 0.05), ((0.88, 2.28, -0.82), 0.05),
        ((0.92, 1.65, 0.25), 0.05),
    ], 8, copper)

    # Ust A-cerceve halat portali (gantry mast)
    for sx in (-0.72, 0.72):
        _m_cyl(bm, layer, (sx, 2.24, -0.95), (sx * 0.68, 3.12, 0.32), 0.075, 0.068, 8, iron)
        _m_cyl(bm, layer, (sx, 2.24, 0.62), (sx * 0.68, 3.12, 0.32), 0.065, 0.065, 8, steel_d)
    _m_cyl(bm, layer, (-0.56, 3.12, 0.32), (0.56, 3.12, 0.32), 0.08, 0.08, 8, brass)

    # Egimli percinli kafes bom + uctaki kasnak
    _m_beam_truss(bm, layer, (0.0, 1.02, 0.88), (0.0, 3.42, 2.58), 0.62, 0.46, 5, iron, strut_r=0.042)
    _m_wheel(bm, layer, (0.0, 3.52, 2.66), 0.28, 0.18, 0.14, 5, "X", brass, steel, sides=12)

    # Dipper kolu + agir disli kepce (havada dramatik calisma pozu!)
    _m_beam_truss(bm, layer, (0.0, 2.58, 1.92), (0.0, 1.15, 2.98), 0.36, 0.30, 3, bronze, strut_r=0.032)
    _m_box(bm, layer, (0.0, 0.96, 3.22), (1.16, 0.78, 0.84), steel_d, bevel_amt=0.08, rot_euler=(0.35, 0.0, 0.0))
    for tx in (-0.46, -0.23, 0.0, 0.23, 0.46):
        _m_cyl(bm, layer, (tx, 0.68, 3.56), (tx, 0.62, 3.86), 0.062, 0.015, 5, steel)

    # Gantry -> bom -> kepce celik/halat cekme kablolari
    for sx in (-0.36, 0.36):
        _m_cyl(bm, layer, (sx, 3.12, 0.32), (sx, 3.46, 2.62), 0.024, 0.024, 5, rope)
    _m_cyl(bm, layer, (0.0, 3.42, 2.66), (0.0, 1.32, 3.18), 0.026, 0.026, 5, rope)


def _sculpt_steam_tower_crane_kit(bm: Any, layer: Any) -> None:
    conc = (MAT_CURED_CONCRETE, 0, 145, 224)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel_d = (MAT_STEEL_HBEAM, 0, 222, 244)
    brass = (MAT_BRASS, 0, 240, 252)
    wood = (MAT_IRONWOOD, 0, 150, 226)
    rope = (MAT_ROPE, 0, 140, 220)
    # Betonarme temel + X-payanda celik ayaklar
    _m_box(bm, layer, (0.0, 0.22, 0.0), (2.30, 0.44, 2.30), conc, bevel_amt=0.06)
    for sx in (-0.95, 0.95):
        for sz in (-0.95, 0.95):
            _m_cyl(bm, layer, (sx, 0.42, sz), (sx * 0.38, 1.25, sz * 0.38), 0.08, 0.065, 6, iron)
    # 4.2m kafes kule diregi
    _m_beam_truss(bm, layer, (0.0, 0.42, 0.0), (0.0, 4.65, 0.0), 0.78, 0.78, 6, steel_d, strut_r=0.042)
    # Orta kabin ve pirinc kazan platformu
    _m_box(bm, layer, (0.0, 4.78, -0.35), (1.36, 0.20, 1.95), iron)
    _m_box(bm, layer, (0.0, 5.20, -0.25), (1.16, 0.72, 1.05), wood, bevel_amt=0.05)
    _m_cyl(bm, layer, (0.0, 5.10, -0.98), (0.0, 5.72, -0.98), 0.32, 0.32, 12, brass)
    _m_box(bm, layer, (0.0, 4.92, -1.52), (1.28, 0.56, 0.52), (MAT_STONE, 0, 155, 224))
    # Uzun kafes jib kolu (+Z yonu) + arka denge tasi kablosu
    _m_beam_truss(bm, layer, (0.0, 5.18, 0.15), (0.0, 5.42, 2.75), 0.48, 0.42, 5, iron, strut_r=0.032)
    _m_cyl(bm, layer, (0.0, 5.65, -0.20), (0.0, 5.55, 2.65), 0.024, 0.024, 5, rope)
    _m_cyl(bm, layer, (0.0, 5.65, -0.20), (0.0, 5.12, -1.48), 0.024, 0.024, 5, rope)
    # Sarkan halat & pirinc/celik kanca blogu
    _m_cyl(bm, layer, (0.0, 5.36, 2.48), (0.0, 2.75, 2.48), 0.024, 0.024, 5, rope)
    _m_box(bm, layer, (0.0, 2.62, 2.48), (0.24, 0.28, 0.22), brass, bevel_amt=0.18)
    _m_tube_spine(bm, layer, [
        ((0.0, 2.48, 2.48), 0.034), ((0.0, 2.30, 2.52), 0.030),
        ((0.0, 2.22, 2.42), 0.026), ((0.0, 2.34, 2.34), 0.020),
    ], 6, (MAT_STEEL, 0, 246, 252))


def _sculpt_steam_concrete_pump_kit(bm: Any, layer: Any) -> None:
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel_d = (MAT_STEEL_HBEAM, 0, 222, 244)
    steel = (MAT_STEEL, 0, 242, 250)
    brass = (MAT_BRASS, 0, 238, 252)
    wet_c = (MAT_WET_CONCRETE, 0, 118, 220)
    copper = (MAT_COPPER, 0, 228, 244)
    # Kizak sasi
    for sx in (-0.56, 0.56):
        _m_box(bm, layer, (sx, 0.12, 0.0), (0.18, 0.24, 2.32), iron, bevel_amt=0.08)
    _m_box(bm, layer, (0.0, 0.28, 0.0), (1.34, 0.14, 1.98), steel_d, bevel_amt=0.06)
    # Arka genis beton besleme hunisi (eksenlere hizali acik agizli pirinc cerceve + islak beton!)
    hc_z = -0.68
    p_iron = _pack_rgba(*iron)
    hb = [bm.verts.new((-0.28, 0.42, hc_z - 0.28)), bm.verts.new((0.28, 0.42, hc_z - 0.28)),
          bm.verts.new((0.28, 0.42, hc_z + 0.28)), bm.verts.new((-0.28, 0.42, hc_z + 0.28))]
    ht = [bm.verts.new((-0.48, 1.15, hc_z - 0.48)), bm.verts.new((0.48, 1.15, hc_z - 0.48)),
          bm.verts.new((0.48, 1.15, hc_z + 0.48)), bm.verts.new((-0.48, 1.15, hc_z + 0.48))]
    for i in range(4):
        ni = (i + 1) % 4
        f = bm.faces.new((hb[i], hb[ni], ht[ni], ht[i]))
        f[layer] = p_iron
    for rx, rz, sx, sz in ((0.0, -0.49, 1.04, 0.08), (0.0, 0.49, 1.04, 0.08), (-0.49, 0.0, 0.08, 1.04), (0.49, 0.0, 0.08, 1.04)):
        _m_box(bm, layer, (rx, 1.16, hc_z + rz), (sx, 0.07, sz), brass)
    _m_box(bm, layer, (0.0, 1.02, hc_z), (0.84, 0.16, 0.84), wet_c)
    # Cift yatay pirinc/celik pompa silindiri (pirinc bilezikler uclardan disari tasar, z-fighting yok!)
    for sx in (-0.28, 0.28):
        _m_cyl(bm, layer, (sx, 0.58, -0.35), (sx, 0.58, 0.52), 0.20, 0.20, 14, steel_d)
        _m_cyl(bm, layer, (sx, 0.58, -0.365), (sx, 0.58, -0.27), 0.22, 0.22, 14, brass)
        _m_cyl(bm, layer, (sx, 0.58, 0.44), (sx, 0.58, 0.535), 0.22, 0.22, 14, brass)
    # Dikey kucuk buhar kazani, pirinc baca bilezigi & on manometre
    _m_cyl(bm, layer, (0.0, 0.35, 0.80), (0.0, 1.32, 0.80), 0.32, 0.32, 14, iron)
    _m_cyl(bm, layer, (0.0, 0.82, 0.80), (0.0, 0.90, 0.80), 0.34, 0.34, 14, brass)
    _m_dome(bm, layer, (0.0, 1.32, 0.80), 0.32, 0.12, "Y", 1.0, 14, 3, brass)
    _m_cyl(bm, layer, (0.0, 1.42, 0.80), (0.0, 1.84, 0.80), 0.09, 0.115, 10, iron)
    _m_cyl(bm, layer, (0.0, 1.82, 0.80), (0.0, 1.90, 0.80), 0.14, 0.13, 10, brass)
    _m_cyl(bm, layer, (0.31, 1.12, 0.80), (0.38, 1.12, 0.80), 0.08, 0.08, 12, brass)
    _m_cyl(bm, layer, (0.38, 1.12, 0.80), (0.40, 1.12, 0.80), 0.06, 0.06, 12, (MAT_GLASS, 0, 248, 252))
    # On cikis deveboynu borusu
    _m_tube_spine(bm, layer, [
        ((0.0, 0.58, 0.48), 0.095), ((0.0, 0.58, 1.08), 0.095),
        ((0.0, 0.86, 1.18), 0.095), ((0.0, 1.12, 1.18), 0.115),
    ], 10, steel)
    _m_cyl(bm, layer, (0.32, 0.92, 0.80), (0.50, 0.92, 0.80), 0.045, 0.045, 8, copper)


def _sculpt_rope_site_hoist_kit(bm: Any, layer: Any) -> None:
    oak = (MAT_OAK, 0, 148, 224)
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    brass = (MAT_BRASS, 0, 238, 250)
    rope = (MAT_ROPE, 0, 140, 222)
    # Iki yan A-cerceve mese direk ve kizak tabanlari
    for sx in (-0.82, 0.82):
        _m_box(bm, layer, (sx, 0.09, 0.0), (0.18, 0.18, 1.56), oak, bevel_amt=0.06)
        _m_cyl(bm, layer, (sx, 0.16, -0.66), (sx, 2.78, 0.0), 0.085, 0.072, 6, oak)
        _m_cyl(bm, layer, (sx, 0.16, 0.66), (sx, 2.78, 0.0), 0.085, 0.072, 6, oak)
        _m_box(bm, layer, (sx, 1.02, 0.0), (0.12, 0.12, 0.92), iron)
    # Ust tasiyici kiris & makara kasnagi
    _m_box(bm, layer, (0.0, 2.82, 0.0), (1.92, 0.22, 0.24), oak, bevel_amt=0.06)
    _m_wheel(bm, layer, (0.0, 2.52, 0.0), 0.24, 0.16, 0.12, 5, "X", iron, brass, sides=14)
    # Halat sarili vinc tamburu + disli mandal + cevirme kolu
    _m_cyl(bm, layer, (-0.72, 1.02, 0.0), (0.72, 1.02, 0.0), 0.16, 0.16, 14, rope)
    for ex in (-0.74, 0.74):
        _m_cyl(bm, layer, (ex - 0.03, 1.02, 0.0), (ex + 0.03, 1.02, 0.0), 0.28, 0.28, 14, iron)
    _m_cyl(bm, layer, (0.74, 1.02, 0.0), (0.94, 1.02, 0.0), 0.035, 0.035, 8, iron)
    _m_box(bm, layer, (0.94, 1.24, 0.0), (0.04, 0.44, 0.05), iron)
    _m_cyl(bm, layer, (0.94, 1.44, 0.0), (1.08, 1.44, 0.0), 0.028, 0.028, 8, oak)
    # Dikey halat ve alt palet kancasi
    _m_cyl(bm, layer, (0.0, 2.52, 0.0), (0.0, 0.72, 0.0), 0.028, 0.028, 6, rope)
    _m_box(bm, layer, (0.0, 0.62, 0.0), (0.18, 0.20, 0.16), brass, bevel_amt=0.16)
    _m_box(bm, layer, (0.0, 0.34, 0.0), (0.76, 0.06, 0.62), (MAT_WOOD_PLANK, 0, 145, 224))
    for cx in (-0.32, 0.32):
        _m_cyl(bm, layer, (cx, 0.36, 0.0), (0.0, 0.56, 0.0), 0.016, 0.016, 5, rope)


def _sculpt_rune_stone(bm: Any, layer: Any, crystal_main: tuple[int, int, int, int],
                       crystal_sub: tuple[int, int, int, int], metal_band: tuple[int, int, int, int],
                       stone_main: tuple[int, int, int, int]) -> None:
    # Pahli sekizgen kaide + oyma dikilitas govdesi + metal run kusaklari + zirve kristal kümesi
    _m_cyl(bm, layer, (0.0, 0.0, 0.0), (0.0, 0.12, 0.0), 0.24, 0.20, 8, (MAT_LIMESTONE, 0, 165, 228))
    _m_cyl(bm, layer, (0.0, 0.12, 0.0), (0.0, 0.48, 0.0), 0.17, 0.145, 8, stone_main)
    for by in (0.19, 0.42):
        _m_cyl(bm, layer, (0.0, by, 0.0), (0.0, by + 0.036, 0.0), 0.185, 0.185, 8, metal_band)
    # 4 yan oyma run cubugu
    for i in range(4):
        ang = i * math.pi * 0.5
        rx, rz = math.cos(ang) * 0.162, math.sin(ang) * 0.162
        _m_box(bm, layer, (rx, 0.305, rz), (0.036, 0.19, 0.036), crystal_main, bevel_amt=0.16)
    _m_crystal_cluster(bm, layer, (0.0, 0.48, 0.0), 0.115, 0.34, crystal_main, crystal_sub)


def _sculpt_boiler_repair_patch_kit(bm: Any, layer: Any) -> None:
    oak = (MAT_OAK, 0, 150, 224)
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    steel = (MAT_STEEL, 0, 246, 252)
    brass = (MAT_BRASS, 0, 238, 250)
    copper = (MAT_COPPER, 0, 232, 246)
    # Acik ahsap takim sandigi + pirinc kose bantlari
    _m_box(bm, layer, (0.0, 0.022, 0.0), (0.50, 0.044, 0.34), oak, bevel_amt=0.06)
    for sx in (-0.235, 0.235):
        _m_box(bm, layer, (sx, 0.118, 0.0), (0.030, 0.148, 0.34), oak)
    for sz in (-0.155, 0.155):
        _m_box(bm, layer, (0.0, 0.114, sz), (0.438, 0.140, 0.028), iron)
    # Icinde 2 kavisli percinli kazan yama plakasi
    for off, rot in ((-0.09, -0.35), (0.04, -0.25)):
        _m_box(bm, layer, (off, 0.16, -0.02), (0.18, 0.18, 0.024), steel, bevel_amt=0.18, rot_euler=(rot, 0.0, 0.0))
        _m_rivets_ring(bm, layer, (off, 0.16, -0.01), 0.068, 4, "Z", 0.008, brass)
    # Bakir conta halkasi + kalafat cekici + ust kemer sap
    _m_wheel(bm, layer, (0.14, 0.11, 0.06), 0.062, 0.044, 0.018, 3, "Y", copper, brass, sides=12)
    _m_cyl(bm, layer, (-0.16, 0.24, 0.0), (0.16, 0.24, 0.0), 0.016, 0.016, 8, brass)
    for sx in (-0.18, 0.18):
        _m_box(bm, layer, (sx, 0.19, 0.0), (0.03, 0.10, 0.04), iron)


def _sculpt_lathe_and_anvil_station(bm: Any, layer: Any) -> None:
    walnut = (MAT_WALNUT, 0, 150, 224)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel = (MAT_STEEL, 0, 246, 254)
    brass = (MAT_BRASS, 0, 238, 252)
    oak = (MAT_OAK, 0, 145, 224)
    # Sol/orta torna tezgahi bacaklari + kalin ahsap yatak + celik kizak raylari
    for lx in (-0.98, 0.18):
        _m_box(bm, layer, (lx, 0.42, 0.0), (0.16, 0.84, 0.82), iron, bevel_amt=0.08)
    _m_box(bm, layer, (-0.40, 0.86, 0.0), (1.46, 0.12, 0.88), walnut, bevel_amt=0.05)
    for rz in (-0.14, 0.14):
        _m_box(bm, layer, (-0.40, 0.96, rz), (1.36, 0.08, 0.10), steel, bevel_amt=0.10)
    # Fener mili (headstock) + kademeli kayis kasnagi + 3-aynakli torna aynasi
    _m_box(bm, layer, (-0.92, 1.18, 0.0), (0.28, 0.36, 0.40), iron, bevel_amt=0.10)
    _m_cyl(bm, layer, (-0.92, 1.22, -0.36), (-0.92, 1.22, -0.22), 0.18, 0.18, 12, brass)
    _m_cyl(bm, layer, (-0.76, 1.22, 0.0), (-0.64, 1.22, 0.0), 0.13, 0.13, 12, steel)
    # Is parcasi mili + gezer punta (tailstock) + pirinc volan + araba
    _m_cyl(bm, layer, (-0.64, 1.22, 0.0), (-0.06, 1.22, 0.0), 0.042, 0.042, 12, brass)
    _m_box(bm, layer, (0.06, 1.15, 0.0), (0.24, 0.30, 0.32), iron, bevel_amt=0.08)
    _m_wheel(bm, layer, (0.22, 1.22, 0.0), 0.12, 0.085, 0.032, 4, "X", brass, steel, sides=12)
    _m_box(bm, layer, (-0.32, 1.04, 0.18), (0.26, 0.16, 0.24), (MAT_STEEL_HBEAM, 0, 224, 244), bevel_amt=0.10)
    # Sagda mese kutugu ustunde boynuzlu ors
    _m_cyl(bm, layer, (0.78, 0.0, 0.0), (0.78, 0.66, 0.0), 0.28, 0.26, 12, oak)
    _m_box(bm, layer, (0.78, 0.72, 0.0), (0.44, 0.12, 0.26), iron, bevel_amt=0.08)
    _m_box(bm, layer, (0.78, 0.88, 0.0), (0.22, 0.20, 0.18), iron)
    _m_box(bm, layer, (0.72, 1.02, 0.0), (0.48, 0.12, 0.24), steel, bevel_amt=0.10)
    _m_cyl(bm, layer, (0.96, 1.02, 0.0), (1.18, 1.02, 0.0), 0.085, 0.015, 8, steel)


def _sculpt_mechanical_assembly_bench(bm: Any, layer: Any) -> None:
    oak = (MAT_OAK, 0, 148, 224)
    plank = (MAT_WOOD_PLANK, 0, 145, 224)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    steel = (MAT_STEEL, 0, 244, 252)
    brass = (MAT_BRASS, 0, 240, 252)
    copper = (MAT_COPPER, 0, 230, 246)
    # 4 kalin bacak + alt malzeme rafi + kalin masa tablasi
    for lx in (-0.96, 0.96):
        for lz in (-0.38, 0.38):
            _m_box(bm, layer, (lx, 0.44, lz), (0.12, 0.88, 0.12), oak, bevel_amt=0.06)
    _m_box(bm, layer, (0.0, 0.26, 0.0), (1.96, 0.08, 0.78), plank)
    _m_box(bm, layer, (0.0, 0.90, 0.0), (2.10, 0.10, 0.96), oak, bevel_amt=0.04)
    _m_box(bm, layer, (0.0, 0.90, 0.485), (2.10, 0.10, 0.03), iron)
    # Alt rafta yedek disli & mil kutugu
    _m_wheel(bm, layer, (-0.52, 0.36, 0.0), 0.20, 0.14, 0.07, 4, "Y", iron, brass, sides=12)
    _m_cyl(bm, layer, (0.20, 0.35, 0.08), (0.78, 0.35, 0.08), 0.055, 0.055, 10, steel)
    # Arka alet panosu + asili anahtar/kumpas + pirinc calisma lambasi
    _m_box(bm, layer, (0.0, 1.26, -0.44), (2.06, 0.62, 0.06), plank)
    for tx in (-0.65, -0.35, -0.05, 0.25, 0.55):
        _m_box(bm, layer, (tx, 1.28, -0.39), (0.05, 0.34, 0.024), steel)
    _m_cyl(bm, layer, (-0.82, 0.94, -0.32), (-0.72, 1.48, -0.22), 0.020, 0.020, 6, brass)
    _m_dome(bm, layer, (-0.64, 1.48, -0.14), 0.12, 0.09, "Y", 1.0, 10, 2, brass)
    # Onde dokum mengene + masa ustunde yarim montajli piston ve disli!
    _m_box(bm, layer, (-0.72, 0.98, 0.42), (0.24, 0.18, 0.22), iron, bevel_amt=0.10)
    _m_cyl(bm, layer, (-0.72, 0.95, 0.52), (-0.72, 0.95, 0.62), 0.025, 0.025, 8, steel)
    _m_cyl(bm, layer, (0.12, 0.95, 0.04), (0.12, 1.24, 0.04), 0.11, 0.11, 14, brass)
    _m_wheel(bm, layer, (0.58, 1.12, -0.05), 0.18, 0.12, 0.06, 5, "Z", iron, copper, sides=14)


def _sculpt_heavy_machinery_yard_bay(bm: Any, layer: Any) -> None:
    conc = (MAT_CURED_CONCRETE, 0, 148, 224)
    steel_d = (MAT_STEEL_HBEAM, 0, 222, 244)
    iron = (MAT_WROUGHT_IRON, 0, 206, 236)
    brass = (MAT_BRASS, 0, 240, 252)
    oak = (MAT_OAK, 0, 148, 224)
    rope = (MAT_ROPE, 0, 145, 222)
    # Beton kenar bordurleri + orta montaj takozlari
    for sx in (-1.62, 1.62):
        _m_box(bm, layer, (sx, 0.14, 0.0), (0.52, 0.28, 3.24), conc, bevel_amt=0.06)
    for kz in (-0.82, 0.82):
        _m_box(bm, layer, (0.0, 0.14, kz), (2.25, 0.28, 0.28), oak, bevel_amt=0.06)
    # 4 agir H-kiris celik kose kolonu + capraz guseler
    for sx in (-1.62, 1.62):
        for sz in (-1.38, 1.38):
            _m_box(bm, layer, (sx, 1.54, sz), (0.24, 2.54, 0.24), steel_d, bevel_amt=0.06)
        _m_box(bm, layer, (sx, 2.76, 0.0), (0.28, 0.24, 3.12), steel_d, bevel_amt=0.06)
        for sz in (-0.98, 0.98):
            _m_cyl(bm, layer, (sx, 2.20, sz * 1.38), (sx, 2.70, sz * 0.90), 0.06, 0.06, 6, iron)
    # Ust kopru vinc rayi + pirinc palanga arabasi + zincir/kanca
    _m_box(bm, layer, (0.0, 2.78, 0.0), (3.64, 0.26, 0.30), iron, bevel_amt=0.06)
    _m_box(bm, layer, (0.18, 2.60, 0.0), (0.58, 0.24, 0.42), brass, bevel_amt=0.10)
    for sx in (0.04, 0.32):
        _m_cyl(bm, layer, (sx, 2.48, 0.0), (sx, 1.48, 0.0), 0.022, 0.022, 5, rope)
    _m_box(bm, layer, (0.18, 1.40, 0.0), (0.36, 0.18, 0.18), brass, bevel_amt=0.16)
    # Yan cizim / kontrol kursu masasi
    _m_box(bm, layer, (1.18, 0.56, 1.05), (0.58, 0.96, 0.48), oak, bevel_amt=0.06)
    _m_box(bm, layer, (1.18, 1.08, 1.05), (0.64, 0.06, 0.54), (MAT_FORMWORK, 0, 150, 224), rot_euler=(0.35, 0.0, 0.0))


def _sculpt_copper_wire_spool(bm: Any, layer: Any) -> None:
    oak = (MAT_OAK, 0, 150, 224)
    copper = (MAT_COPPER, 0, 238, 250)
    copper_d = (MAT_ORICHALCUM, 0, 224, 242)
    iron = (MAT_WROUGHT_IRON, 0, 212, 240)
    brass = (MAT_BRASS, 0, 236, 248)
    # Ust ve alt genis ahsap makara flanslari + cikintili demir gobek (z-fighting yok!)
    _m_cyl(bm, layer, (0.0, 0.0, 0.0), (0.0, 0.045, 0.0), 0.178, 0.178, 18, oak)
    _m_cyl(bm, layer, (0.0, 0.335, 0.0), (0.0, 0.38, 0.0), 0.178, 0.178, 18, oak)
    _m_cyl(bm, layer, (0.0, 0.008, 0.0), (0.0, 0.394, 0.0), 0.056, 0.056, 12, iron)
    # Katmanli sarilmis bakir tel govdesi
    for i in range(9):
        ry = 0.048 + i * 0.031
        col = copper if i % 2 == 0 else copper_d
        _m_cyl(bm, layer, (0.0, ry, 0.0), (0.0, ry + 0.028, 0.0), 0.145, 0.145, 18, col)
    _m_rivets_ring(bm, layer, (0.0, 0.382, 0.0), 0.115, 6, "Y", 0.008, brass)
    # Makaradan cikan bukulmus bakir tel ucu
    _m_tube_spine(bm, layer, [
        ((0.14, 0.18, 0.02), 0.012), ((0.18, 0.22, 0.09), 0.012),
        ((0.16, 0.30, 0.13), 0.012),
    ], 6, copper)


def _sculpt_fp_kit_crate(bm: Any, layer: Any, accent_mat: int) -> None:
    """Agir makineler ve tezgahlar icin first-person kompakt pirinc/ahsap montaj sandigi."""
    oak = (MAT_OAK, 0, 148, 224)
    iron = (MAT_WROUGHT_IRON, 0, 210, 238)
    brass = (MAT_BRASS, 0, 238, 250)
    accent = (accent_mat, 0, 232, 248)
    _m_box(bm, layer, (0.0, 0.11, 0.0), (0.29, 0.22, 0.23), oak, bevel_amt=0.08)
    for sx in (-0.13, 0.13):
        _m_box(bm, layer, (sx, 0.11, 0.0), (0.042, 0.23, 0.24), iron, bevel_amt=0.10)
    _m_box(bm, layer, (0.0, 0.228, 0.0), (0.24, 0.022, 0.18), accent, bevel_amt=0.15)
    _m_cyl(bm, layer, (-0.08, 0.248, 0.0), (0.08, 0.248, 0.0), 0.016, 0.016, 8, brass)


def _sculpt_fp_excavator_lever(bm: Any, layer: Any) -> None:
    """steam_excavator_lever_fp.glb — cift kollu Viktorya pirinc gaz & bom kontrol kolu."""
    oak = (MAT_WALNUT, 0, 152, 226)
    brass = (MAT_BRASS, 0, 244, 252)
    iron = (MAT_WROUGHT_IRON, 0, 212, 240)
    leather = (MAT_LEATHER, 0, 145, 228)
    _m_box(bm, layer, (0.0, 0.04, 0.0), (0.26, 0.08, 0.20), oak, bevel_amt=0.12)
    for sx in (-0.068, 0.068):
        _m_cyl(bm, layer, (sx - 0.012, 0.08, 0.0), (sx + 0.012, 0.08, 0.0), 0.11, 0.11, 14, brass)
        tilt = 0.24 if sx < 0 else -0.18
        top = (sx, 0.34, math.sin(tilt) * 0.22)
        _m_cyl(bm, layer, (sx, 0.08, 0.0), top, 0.016, 0.014, 8, iron)
        _m_cyl(bm, layer, (sx - 0.036, top[1], top[2]), (sx + 0.036, top[1], top[2]), 0.024, 0.024, 8, leather)


WORLD_SCULPT_MAP: dict[str, Callable[[Any, Any], None]] = {
    "SteamRockDrill": _sculpt_steam_rock_drill,
    "CoalChunk": _sculpt_coal_chunk,
    "SteelIngot": _sculpt_steel_ingot,
    "ForgedIronPlate": _sculpt_forged_iron_plate,
    "MachinedShaftAxle": _sculpt_machined_shaft_axle,
    "RivetFastenerSet": _sculpt_rivet_fastener_set,
    "GearWheel": _sculpt_gear_wheel,
    "SteamPiston": _sculpt_steam_piston,
    "PressureSafetyValve": _sculpt_pressure_safety_valve,
    "MechanicalRelayCoil": _sculpt_mechanical_relay_coil,
    "SteamBoiler": _sculpt_steam_boiler,
    "SteamEngineBlock": _sculpt_steam_engine_block,
    "TrackedChassisKit": _sculpt_tracked_chassis_kit,
    "ExcavatorBoomAndBucket": _sculpt_excavator_boom_and_bucket,
    "SteamExcavatorKit": _sculpt_steam_excavator,
    "SteamTowerCraneKit": _sculpt_steam_tower_crane_kit,
    "SteamConcretePumpKit": _sculpt_steam_concrete_pump_kit,
    "RopeSiteHoistKit": _sculpt_rope_site_hoist_kit,
    "DryingRuneStone": lambda bm, l: _sculpt_rune_stone(
        bm, l, (MAT_PHOENIX_GOLD, 0, 248, 255), (MAT_DIVINE_METAL, 0, 242, 255),
        (MAT_BRASS, 0, 240, 250), (MAT_BASALT, 0, 175, 224)),
    "FlameTimeRuneStone": lambda bm, l: _sculpt_rune_stone(
        bm, l, (MAT_RUBY, 175, 248, 255), (MAT_MAGMA, 195, 242, 255),
        (MAT_COPPER, 0, 232, 246), (MAT_BASALT, 0, 165, 218)),
    "CoolingRuneStone": lambda bm, l: _sculpt_rune_stone(
        bm, l, (MAT_MITHRIL, 0, 250, 255), (MAT_DIAMOND, 0, 248, 255),
        (MAT_STEEL, 0, 244, 252), (MAT_MARBLE, 0, 185, 236)),
    "BoilerRepairPatchKit": _sculpt_boiler_repair_patch_kit,
    "LatheAndAnvilStation": _sculpt_lathe_and_anvil_station,
    "MechanicalAssemblyBench": _sculpt_mechanical_assembly_bench,
    "HeavyMachineryYardBay": _sculpt_heavy_machinery_yard_bay,
    "CopperWireSpool": _sculpt_copper_wire_spool,
}


# ==============================================================================
# GLB 2.0 IKILI YAZICI (0 GOMULU DOKU, %100 UV-FREE COLOR_0)
# ==============================================================================


def _write_glb_color32(
    out_path: Path,
    mesh_name: str,
    positions: list[tuple[float, float, float]],
    normals: list[tuple[float, float, float]],
    colors: list[tuple[int, int, int, int]],
    indices: list[int],
    sockets: dict[str, tuple[float, float, float]],
) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    v_count = len(positions)
    i_count = len(indices)

    pos_b = bytearray()
    nrm_b = bytearray()
    col_b = bytearray()
    min_x = min_y = min_z = float("inf")
    max_x = max_y = max_z = float("-inf")
    for i in range(v_count):
        px, py, pz = positions[i]
        nx, ny, nz = normals[i]
        cr, cg, cb, ca = colors[i]
        min_x, min_y, min_z = min(min_x, px), min(min_y, py), min(min_z, pz)
        max_x, max_y, max_z = max(max_x, px), max(max_y, py), max(max_z, pz)
        pos_b.extend(struct.pack("<fff", px, py, pz))
        nrm_b.extend(struct.pack("<fff", nx, ny, nz))
        col_b.extend(struct.pack("<BBBB", cr, cg, cb, ca))

    use_u32 = v_count > 65535
    idx_b = bytearray()
    fmt = "<I" if use_u32 else "<H"
    for idx in indices:
        idx_b.extend(struct.pack(fmt, idx))
    while len(idx_b) % 4 != 0:
        idx_b.append(0)

    blob = bytearray()
    p_off = len(blob); blob.extend(pos_b)
    n_off = len(blob); blob.extend(nrm_b)
    c_off = len(blob); blob.extend(col_b)
    i_off = len(blob); blob.extend(idx_b)

    nodes: list[dict[str, Any]] = [{"name": mesh_name, "mesh": 0}]
    children: list[int] = []
    for s_name, (sx, sy, sz) in sockets.items():
        children.append(len(nodes))
        nodes.append({"name": s_name, "translation": [float(sx), float(sy), float(sz)]})
    if children:
        nodes[0]["children"] = children

    gltf: dict[str, Any] = {
        "asset": {"version": "2.0", "generator": "Stratocraft-Blender42-BolumE-Factory"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": nodes,
        "meshes": [{
            "name": mesh_name,
            "primitives": [{
                "attributes": {"POSITION": 0, "NORMAL": 1, "COLOR_0": 2},
                "indices": 3,
                "mode": 4,
            }],
        }],
        "buffers": [{"byteLength": len(blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": p_off, "byteLength": len(pos_b), "target": 34962},
            {"buffer": 0, "byteOffset": n_off, "byteLength": len(nrm_b), "target": 34962},
            {"buffer": 0, "byteOffset": c_off, "byteLength": len(col_b), "target": 34962},
            {"buffer": 0, "byteOffset": i_off, "byteLength": len(idx_b), "target": 34963},
        ],
        "accessors": [
            {"bufferView": 0, "componentType": 5126, "count": v_count, "type": "VEC3",
             "min": [min_x, min_y, min_z], "max": [max_x, max_y, max_z]},
            {"bufferView": 1, "componentType": 5126, "count": v_count, "type": "VEC3"},
            {"bufferView": 2, "componentType": 5121, "normalized": True, "count": v_count, "type": "VEC4"},
            {"bufferView": 3, "componentType": 5125 if use_u32 else 5123, "count": i_count, "type": "SCALAR"},
        ],
    }

    j_bytes = bytearray(json.dumps(gltf, separators=(",", ":")).encode("utf-8"))
    while len(j_bytes) % 4 != 0:
        j_bytes.append(0x20)
    total = 12 + 8 + len(j_bytes) + 8 + len(blob)
    with out_path.open("wb") as fh:
        fh.write(struct.pack("<III", 0x46546C67, 2, total))
        fh.write(struct.pack("<II", len(j_bytes), 0x4E4F534A))
        fh.write(j_bytes)
        fh.write(struct.pack("<II", len(blob), 0x004E4942))
        fh.write(blob)


def _export_bmesh_to_glb(
    bm: Any,
    mesh_name: str,
    target_dims: tuple[float, float, float],
    poly_budget: int,
    socket_names: tuple[str, ...],
    out_path: Path,
) -> int:
    import bmesh  # type: ignore[import-not-found]
    import bpy  # type: ignore[import-not-found]

    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    mesh_data = bpy.data.meshes.new(mesh_name)
    bm.to_mesh(mesh_data)
    bm.free()

    obj = bpy.data.objects.new(mesh_name, mesh_data)
    bpy.context.collection.objects.link(obj)
    bpy.context.view_layer.objects.active = obj

    eval_mesh = mesh_data
    if len(mesh_data.polygons) > poly_budget:
        ratio = max(0.12, (poly_budget - 12) / float(len(mesh_data.polygons)))
        dec = obj.modifiers.new(name="SC_EBudget", type="DECIMATE")
        dec.decimate_type = "COLLAPSE"
        dec.ratio = ratio
        for _ in range(4):
            dg = bpy.context.evaluated_depsgraph_get()
            cand = bpy.data.meshes.new_from_object(obj.evaluated_get(dg))
            if len(cand.polygons) <= poly_budget:
                eval_mesh = cand
                break
            dec.ratio *= 0.86
            eval_mesh = cand

    bm_out = bmesh.new()
    bm_out.from_mesh(eval_mesh)
    bmesh.ops.triangulate(bm_out, faces=bm_out.faces[:])
    bm_out.verts.ensure_lookup_table()
    bm_out.faces.ensure_lookup_table()

    tx, ty, tz = target_dims
    xs = [v.co.x for v in bm_out.verts]
    ys = [v.co.y for v in bm_out.verts]
    zs = [v.co.z for v in bm_out.verts]
    min_x, max_x = min(xs), max(xs)
    min_y, max_y = min(ys), max(ys)
    min_z, max_z = min(zs), max(zs)
    mx, mz = 0.5 * (min_x + max_x), 0.5 * (min_z + max_z)
    sx = tx / max(max_x - min_x, 1e-6)
    sy = ty / max(max_y - min_y, 1e-6)
    sz = tz / max(max_z - min_z, 1e-6)
    for v in bm_out.verts:
        v.co.x = (v.co.x - mx) * sx
        v.co.y = (v.co.y - min_y) * sy
        v.co.z = (v.co.z - mz) * sz

    bm_out.normal_update()
    layer = bm_out.faces.layers.int.get("sc_rgba")

    positions: list[tuple[float, float, float]] = []
    normals: list[tuple[float, float, float]] = []
    colors: list[tuple[int, int, int, int]] = []
    indices: list[int] = []
    hx, hz = max(0.5 * tx, 1e-4), max(0.5 * tz, 1e-4)

    for fi, face in enumerate(bm_out.faces):
        if len(face.verts) != 3:
            continue
        p0 = (float(face.verts[0].co.x), float(face.verts[0].co.y), float(face.verts[0].co.z))
        p1 = (float(face.verts[1].co.x), float(face.verts[1].co.y), float(face.verts[1].co.z))
        p2 = (float(face.verts[2].co.x), float(face.verts[2].co.y), float(face.verts[2].co.z))
        fn = face.normal
        n_tup = (float(fn.x), float(fn.y), float(fn.z))
        packed = face[layer] if layer is not None else 0
        if packed != 0:
            r, g, b, a = _unpack_rgba(packed)
        else:
            r, g, b, a = MAT_WROUGHT_IRON, 0, 195, 236
        if r == 0:
            r = MAT_WROUGHT_IRON

        cy_f = (p0[1] + p1[1] + p2[1]) / 3.0
        cx_f = (p0[0] + p1[0] + p2[0]) / 3.0
        cz_f = (p0[2] + p1[2] + p2[2]) / 3.0
        y01 = max(0.0, min(1.0, cy_f / max(ty, 1e-4)))
        rad_exp = max(abs(cx_f) / hx, abs(cz_f) / hz)
        ao_geom = int(round((176.0 + y01 * 72.0) * (0.85 + 0.15 * min(1.0, rad_exp)) * (0.90 + 0.10 * float(fn.y))))
        b_fin = max(20, min(255, b + (((fi * 37) % 21) - 10)))
        a_fin = max(120, min(255, min(a, ao_geom)))
        col = (r, g, b_fin, a_fin)

        base_i = len(positions)
        positions.extend((p0, p1, p2))
        normals.extend((n_tup, n_tup, n_tup))
        colors.extend((col, col, col))
        indices.extend((base_i, base_i + 1, base_i + 2))

    bm_out.free()
    # Kanonik soketler (BottomCenter_Zero uzayinda anlamli varsayilan konumlar)
    sockets: dict[str, tuple[float, float, float]] = {}
    for s in socket_names:
        if "SmokeStack" in s or "Apex" in s:
            sockets[s] = (0.0, ty * 0.98, 0.0)
        elif "Interact" in s:
            sockets[s] = (0.0, ty * 0.45, tz * 0.48)
        elif "Grip_Offhand" in s:
            sockets[s] = (-tx * 0.35, ty * 0.65, 0.0)
        elif "Grip" in s:
            sockets[s] = (0.0, ty * 0.50, 0.0)
        elif "BucketTip" in s or "DrillTip" in s:
            sockets[s] = (0.0, 0.05 if "Drill" in s else ty * 0.22, 0.0 if "Drill" in s else tz * 0.48)
        else:
            sockets[s] = (0.0, ty * 0.52, 0.0)

    _write_glb_color32(out_path, mesh_name, positions, normals, colors, indices, sockets)
    bpy.data.objects.remove(obj, do_unlink=True)
    if eval_mesh != mesh_data:
        bpy.data.meshes.remove(eval_mesh, do_unlink=True)
    bpy.data.meshes.remove(mesh_data, do_unlink=True)
    return len(indices) // 3


def _build_all_inside_blender() -> None:
    import bmesh  # type: ignore[import-not-found]
    import bpy  # type: ignore[import-not-found]

    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    for msh in list(bpy.data.meshes):
        bpy.data.meshes.remove(msh, do_unlink=True)

    OUTPUT_DIR.mkdir(parents=True, exist_ok=True)
    total_files = 0
    for spec in MACHINERY_SPECS:
        # 1) World GLB
        bm_w = bmesh.new()
        l_w = bm_w.faces.layers.int.new("sc_rgba")
        WORLD_SCULPT_MAP[spec.canonical_name](bm_w, l_w)
        tris_w = _export_bmesh_to_glb(
            bm_w, spec.canonical_name, spec.world_dims, spec.poly_budget,
            spec.sockets, OUTPUT_DIR / spec.world_glb,
        )
        total_files += 1

        # 2) FP GLB
        bm_f = bmesh.new()
        l_f = bm_f.faces.layers.int.new("sc_rgba")
        if spec.fp_mode == "same":
            WORLD_SCULPT_MAP[spec.canonical_name](bm_f, l_f)
            fp_budget = spec.poly_budget
        elif spec.fp_mode == "lever":
            _sculpt_fp_excavator_lever(bm_f, l_f)
            fp_budget = 900
        else:
            _sculpt_fp_kit_crate(bm_f, l_f, spec.kit_accent_mat)
            fp_budget = 700
        tris_f = _export_bmesh_to_glb(
            bm_f, f"{spec.canonical_name}_FP", spec.fp_dims, fp_budget,
            ("Socket_Grip_Main",), OUTPUT_DIR / spec.fp_glb,
        )
        total_files += 1
        print(f"[BolumE-Blender42] #{spec.item_id} {spec.canonical_name:24s} -> {tris_w:4d}w / {tris_f:4d}fp tri")

    print(f"[BolumE-Blender42] DONE: {total_files} GLB files emitted in {OUTPUT_DIR.relative_to(REPO_ROOT).as_posix()}")


def _render_zbuf_panel(
    vertices: Any,
    faces: Any,
    face_colors: Any,
    view_mode: str,
    panel_size: int = 256,
) -> Any:
    """Gercek per-pixel Z-buffer rasterizer (Painter siralama hatasi olmadan net onizleme)."""
    import numpy as np
    from PIL import Image, ImageDraw

    bg = np.array([24, 28, 36], dtype=np.uint8)
    buf = np.broadcast_to(bg, (panel_size, panel_size, 3)).copy()
    zbuf = np.full((panel_size, panel_size), -1e9, dtype=np.float32)

    if len(vertices) == 0 or len(faces) == 0:
        return Image.fromarray(buf, mode="RGB")

    mid = panel_size // 2
    buf[mid, :, :] = (38, 44, 56)
    buf[:, mid, :] = (38, 44, 56)

    v = vertices.copy()
    center = (v.min(axis=0) + v.max(axis=0)) * 0.5
    v = v - center
    extent = float(np.max(v.max(axis=0) - v.min(axis=0)))
    scale = (panel_size * 0.72) / max(extent, 1e-4)

    if view_mode == "FRONT":
        px, py, depth = v[:, 0], v[:, 1], v[:, 2]
    elif view_mode == "SIDE":
        px, py, depth = v[:, 2], v[:, 1], -v[:, 0]
    elif view_mode == "TOP":
        px, py, depth = v[:, 0], -v[:, 2], v[:, 1]
    else:
        yaw, pitch = np.deg2rad(38.0), np.deg2rad(26.0)
        cy, sy = np.cos(yaw), np.sin(yaw)
        cp, sp = np.cos(pitch), np.sin(pitch)
        rx = v[:, 0] * cy - v[:, 2] * sy
        rz = v[:, 0] * sy + v[:, 2] * cy
        ry = v[:, 1] * cp - rz * sp
        rz2 = v[:, 1] * sp + rz * cp
        px, py, depth = rx, ry, rz2

    sx = px * scale + mid
    sy = mid - py * scale
    light_dir = np.array([0.45, 0.76, 0.46], dtype=np.float32)
    light_dir /= np.linalg.norm(light_dir)

    for fi in range(len(faces)):
        i0, i1, i2 = int(faces[fi, 0]), int(faces[fi, 1]), int(faces[fi, 2])
        x0, y0, z0 = float(sx[i0]), float(sy[i0]), float(depth[i0])
        x1, y1, z1 = float(sx[i1]), float(sy[i1]), float(depth[i1])
        x2, y2, z2 = float(sx[i2]), float(sy[i2]), float(depth[i2])

        area = (x1 - x0) * (y2 - y0) - (y1 - y0) * (x2 - x0)
        if abs(area) < 1e-4:
            continue

        min_x = max(0, int(math.floor(min(x0, x1, x2))))
        max_x = min(panel_size - 1, int(math.ceil(max(x0, x1, x2))))
        min_y = max(0, int(math.floor(min(y0, y1, y2))))
        max_y = min(panel_size - 1, int(math.ceil(max(y0, y1, y2))))
        if min_x > max_x or min_y > max_y:
            continue

        p0, p1, p2 = vertices[i0], vertices[i1], vertices[i2]
        nrm = np.cross(p1 - p0, p2 - p0)
        nl = float(np.linalg.norm(nrm))
        if nl > 1e-8:
            nrm = nrm / nl
        # Iki yonlu yumusak isiklandirma (ince kafes cubuklari da net okunsun)
        ndotl = max(0.0, float(np.dot(nrm, light_dir)))
        lambert = 0.44 + 0.62 * ndotl
        rgb = np.clip(face_colors[fi].astype(np.float32) * lambert, 0, 255).astype(np.uint8)

        xs = np.arange(min_x, max_x + 1, dtype=np.float32)[None, :] + 0.5
        ys = np.arange(min_y, max_y + 1, dtype=np.float32)[:, None] + 0.5
        inv_a = 1.0 / area
        w0 = ((x1 - xs) * (y2 - ys) - (y1 - ys) * (x2 - xs)) * inv_a
        w1 = ((x2 - xs) * (y0 - ys) - (y2 - ys) * (x0 - xs)) * inv_a
        w2 = 1.0 - w0 - w1
        inside = (w0 >= -1e-4) & (w1 >= -1e-4) & (w2 >= -1e-4)
        if not np.any(inside):
            continue
        z_interp = w0 * z0 + w1 * z1 + w2 * z2
        sub_z = zbuf[min_y : max_y + 1, min_x : max_x + 1]
        vis = inside & (z_interp > sub_z)
        if np.any(vis):
            sub_z[vis] = z_interp[vis]
            buf[min_y : max_y + 1, min_x : max_x + 1][vis] = rgb

    img = Image.fromarray(buf, mode="RGB")
    draw = ImageDraw.Draw(img)
    draw.rectangle([(0, 0), (panel_size - 1, panel_size - 1)], outline=(72, 82, 102), width=1)
    draw.text((8, 6), view_mode, fill=(215, 225, 240))
    return img


def _render_grid_contact_sheet(
    items: list[tuple[str, Path]],
    out_png: Path,
    cols: int,
    cell_size: int = 256,
    view_mode: str = "ISOMETRIC",
    title: str = "",
) -> None:
    """Birden fazla GLB varligini etiketli, Z-buffer rasterized yuksek kaliteli PNG panoda birlestirir."""
    import numpy as np
    import pygltflib
    from PIL import Image, ImageDraw

    from asset_validator import _read_accessor_array
    from contact_sheet_renderer import _material_id_to_preview_rgb

    rows = math.ceil(len(items) / cols)
    header_h = 36 if title else 0
    canvas = Image.new("RGB", (cols * cell_size, header_h + rows * cell_size), (18, 22, 28))
    draw = ImageDraw.Draw(canvas)
    if title:
        draw.text((14, 10), title, fill=(242, 204, 104))

    for idx, (label, glb_path) in enumerate(items):
        r, c = divmod(idx, cols)
        gltf = pygltflib.GLTF2().load(str(glb_path))
        blob = gltf.binary_blob() or b""
        prim = gltf.meshes[0].primitives[0]
        verts = _read_accessor_array(gltf, blob, prim.attributes.POSITION).astype(np.float32)
        raw_idx = _read_accessor_array(gltf, blob, prim.indices).astype(np.int32)
        faces = raw_idx.reshape((-1, 3))
        cols_arr = _read_accessor_array(gltf, blob, prim.attributes.COLOR_0)
        f_col = cols_arr[faces[:, 0]]
        rgbs = np.array([
            _material_id_to_preview_rgb(int(f_col[i, 0]), int(f_col[i, 1]), int(f_col[i, 3]))
            for i in range(len(faces))
        ], dtype=np.uint8)
        tile = _render_zbuf_panel(verts, faces, rgbs, view_mode, panel_size=cell_size)
        td = ImageDraw.Draw(tile)
        td.rectangle([(0, cell_size - 24), (cell_size, cell_size)], fill=(12, 15, 20))
        td.text((8, cell_size - 19), label, fill=(235, 228, 210))
        canvas.paste(tile, (c * cell_size, header_h + r * cell_size))

    out_png.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(out_png, format="PNG")


def _validate_and_render() -> int:
    import numpy as np
    import pygltflib

    from asset_validator import _read_accessor_array
    from contact_sheet_renderer import render_4angle_contact_sheet
    from generators.blender.blender_runner import resolve_blender_executable

    blender_exe = resolve_blender_executable()
    if blender_exe is None:
        print("[BolumE HATA] Headless Blender 4.2 bulunamadi!", file=sys.stderr)
        return 1

    cmd = [
        str(blender_exe), "--background", "--factory-startup",
        "--python-exit-code", "1", "--python", str(Path(__file__).resolve()),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=240, check=False)
    if proc.stdout:
        print(proc.stdout.strip())
    if proc.returncode != 0:
        print(f"[BolumE Blender HATA] rc={proc.returncode}\n{proc.stderr}", file=sys.stderr)
        return 1

    PREVIEWS_DIR.mkdir(parents=True, exist_ok=True)
    fail_count = 0
    embedded_tex = 0
    total_files = 0

    for spec in MACHINERY_SPECS:
        for label, fname, target_dims, req_socks in (
            ("W", spec.world_glb, spec.world_dims, spec.sockets),
            ("FP", spec.fp_glb, spec.fp_dims, ("Socket_Grip_Main",)),
        ):
            total_files += 1
            path = OUTPUT_DIR / fname
            if not path.exists():
                print(f"[FAIL] Missing {fname}", file=sys.stderr)
                fail_count += 1
                continue
            gltf = pygltflib.GLTF2().load(str(path))
            blob = gltf.binary_blob() or b""
            tex_n = len(gltf.textures or []) + len(gltf.images or [])
            embedded_tex += tex_n
            prim = gltf.meshes[0].primitives[0]
            has_col = prim.attributes.COLOR_0 is not None
            pos = _read_accessor_array(gltf, blob, prim.attributes.POSITION).astype(np.float32)
            dims = pos.max(axis=0) - pos.min(axis=0)
            idx = _read_accessor_array(gltf, blob, prim.indices)
            tris = len(idx) // 3
            cols = _read_accessor_array(gltf, blob, prim.attributes.COLOR_0) if has_col else np.zeros((1, 4), dtype=np.uint8)
            mat_ids = sorted({int(m) for m in np.unique(cols[:, 0]).tolist()})
            node_names = {n.name for n in (gltf.nodes or []) if n.name}
            miss_s = [s for s in req_socks if s not in node_names]
            dim_err = max(abs(float(dims[i]) - target_dims[i]) / max(target_dims[i], 1e-4) for i in range(3))

            ok = has_col and tex_n == 0 and (0 not in mat_ids) and (not miss_s) and dim_err <= 0.025 and tris > 0
            if not ok:
                fail_count += 1
                print(f"[FAIL] {fname}: has_col={has_col} tex={tex_n} mats={mat_ids} miss={miss_s} dim_err={dim_err:.3f}", file=sys.stderr)
            else:
                print(f"[PASS] #{spec.item_id} [{label:2s}] {fname:36s} | {tris:4d} tri | ({dims[0]:.2f},{dims[1]:.2f},{dims[2]:.2f}m) | mats={mat_ids}")

    # Hero 4-acili bireysel kontrol kartlari (gercek per-pixel Z-buffer!)
    for h_name in HERO_PREVIEW_NAMES:
        spec = next(s for s in MACHINERY_SPECS if s.canonical_name == h_name)
        from PIL import Image, ImageDraw
        from contact_sheet_renderer import _material_id_to_preview_rgb
        g_h = pygltflib.GLTF2().load(str(OUTPUT_DIR / spec.world_glb))
        b_h = g_h.binary_blob() or b""
        p_h = g_h.meshes[0].primitives[0]
        v_h = _read_accessor_array(g_h, b_h, p_h.attributes.POSITION).astype(np.float32)
        f_h = _read_accessor_array(g_h, b_h, p_h.indices).astype(np.int32).reshape((-1, 3))
        c_h = _read_accessor_array(g_h, b_h, p_h.attributes.COLOR_0)[f_h[:, 0]]
        rgb_h = np.array([
            _material_id_to_preview_rgb(int(c_h[i, 0]), int(c_h[i, 1]), int(c_h[i, 3]))
            for i in range(len(f_h))
        ], dtype=np.uint8)
        sheet = Image.new("RGB", (512, 512), (18, 22, 28))
        for q_idx, q_mode in enumerate(("FRONT", "SIDE", "TOP", "ISOMETRIC")):
            qr, qc = divmod(q_idx, 2)
            sheet.paste(_render_zbuf_panel(v_h, f_h, rgb_h, q_mode, panel_size=256), (qc * 256, qr * 256))
        sd = ImageDraw.Draw(sheet)
        sd.rectangle([(0, 492), (512, 512)], fill=(12, 15, 20))
        sd.text((8, 496), f"#{spec.item_id} {spec.canonical_name} | {len(f_h)} tri | {spec.world_dims[0]:.2f}x{spec.world_dims[1]:.2f}x{spec.world_dims[2]:.2f}m", fill=(242, 204, 104))
        sheet.save(PREVIEWS_DIR / f"e_machinery_{h_name}_contact_sheet.png", format="PNG")

    # Tum 26 dunya modelini iceren toplu pano
    all26_items = [(f"#{s.item_id} {s.canonical_name}", OUTPUT_DIR / s.world_glb) for s in MACHINERY_SPECS]
    _render_grid_contact_sheet(
        all26_items,
        PREVIEWS_DIR / "e_machinery_all26_contact_sheet.png",
        cols=6, cell_size=240, view_mode="ISOMETRIC",
        title="STRATOCRAFT BOLUM E (148-173) - 26 UV-FREE COLOR_0 BLENDER 4.2 WORLD ASSETS (+0.0 MB TEX VRAM)",
    )

    # Hero 6-li pano
    hero6_names = ("SteamExcavatorKit", "SteamBoiler", "SteamEngineBlock",
                   "LatheAndAnvilStation", "MechanicalAssemblyBench", "DryingRuneStone")
    hero6_items = [(f"#{s.item_id} {s.canonical_name}", OUTPUT_DIR / s.world_glb)
                   for s in MACHINERY_SPECS if s.canonical_name in hero6_names]
    _render_grid_contact_sheet(
        hero6_items,
        PREVIEWS_DIR / "e_machinery_heroes_contact_sheet.png",
        cols=3, cell_size=340, view_mode="ISOMETRIC",
        title="BOLUM E HERO ASSETS - 1800s VICTORIAN BRASS / FORGED IRON / BOILER STEEL / RUNE CRYSTAL",
    )

    # FP 26 pano
    fp26_items = [(f"FP #{s.item_id} {s.canonical_name}", OUTPUT_DIR / s.fp_glb) for s in MACHINERY_SPECS]
    _render_grid_contact_sheet(
        fp26_items,
        PREVIEWS_DIR / "e_machinery_fp26_contact_sheet.png",
        cols=6, cell_size=220, view_mode="ISOMETRIC",
        title="STRATOCRAFT BOLUM E - 26 FIRST-PERSON VARIANTS (EXACT SPEC NAMES)",
    )

    tex_dir = REPO_ROOT / "Assets" / "Art" / "Generated" / "Textures"
    tex_mb = sum(p.stat().st_size for p in tex_dir.glob("*") if p.is_file() and not p.name.endswith(".meta") and not p.name.endswith(".asset")) / (1024.0 * 1024.0)
    print(f"\n[BolumE OZET] PASS={total_files - fail_count}/{total_files} | Gomulu Doku={embedded_tex} (+0.0 MB) | Textures VRAM={tex_mb:.4f} MB (< 16.0 MB)")
    return 0 if (fail_count == 0 and embedded_tex == 0 and tex_mb < 16.0) else 1


def main() -> int:
    try:
        import bpy  # type: ignore[import-not-found]  # noqa: F401
        in_blender = True
    except ImportError:
        in_blender = False
    if in_blender:
        _build_all_inside_blender()
        return 0
    return _validate_and_render()


if __name__ == "__main__":
    raise SystemExit(main())
