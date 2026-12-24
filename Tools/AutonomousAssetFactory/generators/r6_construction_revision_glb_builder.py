"""Stratocraft Otonom 3B Fabrika - Faz R6 Gercekci Tasima, Sivi Beton ve Santiye 23 GLB Ureticisi.

DOK4 Bolum 4 (Faz R6, satir 147-178) kapsamindaki 23 UV-Free COLOR_0 (Color32, +0.0 MB Texture2D VRAM)
3B alet, tasiyici, kalip/dikme, branda, fener, mangal ve mekanik istasyon modelini uretir ve dogrular.

Kullanim (Python .venv orkestratoru - Headless Blender 4.2 + asset_validator + 4-acili PNG):
    Tools/AutonomousAssetFactory/.venv/Scripts/python.exe \
        Tools/AutonomousAssetFactory/generators/r6_construction_revision_glb_builder.py

Dogrudan Headless Blender 4.2 icinden calistirma:
    Tools/bin/blender-4.2/blender.exe --background --factory-startup \
        --python Tools/AutonomousAssetFactory/generators/r6_construction_revision_glb_builder.py
"""

from __future__ import annotations

import json
import math
import struct
import sys
from pathlib import Path
from typing import Any

SCRIPT_DIR = Path(__file__).resolve().parent
FACTORY_DIR = SCRIPT_DIR.parent
REPO_ROOT = FACTORY_DIR.parents[1]
if str(FACTORY_DIR) not in sys.path:
    sys.path.insert(0, str(FACTORY_DIR))

# MaterialIdCatalog / bake_material_lut.py sabitleri (1..255, 0=Air yasak)
MAT_STONE = 1
MAT_BASALT = 7
MAT_COBBLESTONE = 8
MAT_EMBER = 13
MAT_LIMESTONE = 20
MAT_COPPER = 30
MAT_IRON_CAST = 32
MAT_BRASS_GOLD = 35
MAT_ASTRAL_RESONANCE = 41
MAT_COAL = 44
MAT_BRONZE = 50
MAT_STEEL = 51
MAT_QUARTZ_CRYSTAL = 53
MAT_DAMASCUS_STEEL = 60
MAT_OAK_WOOD = 70
MAT_IRONWOOD = 71
MAT_CANVAS_TARP = 74
MAT_LEATHER = 75
MAT_WOOD_PLANK = 121
MAT_STRAW_THATCH = 124
MAT_FIRED_BRICK = 128
MAT_ROOF_TILE = 129
MAT_WROUGHT_IRON = 134
MAT_LEADED_GLASS = 135
MAT_SLAKED_LIME = 144
MAT_WET_CONCRETE = 146
MAT_STRAW_BUNDLE = 150
MAT_FORMWORK_BOARD = 152
MAT_SAGE_TARP = 203

R6_ASSET_IDS: tuple[str, ...] = (
    "IronTampingRod",
    "WoodenFormworkMallet",
    "ResonanceCompactionStaff",
    "BlacksmithBoxSpannerAndDriftPin",
    "QuarryFeatherAndWedges",
    "BrickHod",
    "PouringConcreteBucket",
    "StrawShippingCrate",
    "BeltedWorkLantern",
    "TripodSiteFloodlight",
    "HaulerCarryHook",
    "TimberFormworkBoard",
    "TimberWedgeShoringProp",
    "IronScrewJackProp",
    "SiteTarpaulinShed",
    "HandQuernStone",
    "ConcreteMixingTrough",
    "MortarSlakingTrough",
    "SiteBrazier",
    "ContinuousPaddleMixer",
    "WaterwheelAssembly",
    "MechanicalAutoBellows",
    "LogAndSteelCart",
)

# Normalize edilmis boyutlara (-0.5..+0.5 X, 0.0..1.0 Y, -0.5..+0.5 Z) gore fiziksel soket oranlari
R6_SOCKET_RATIOS: dict[str, dict[str, tuple[float, float, float]]] = {
    "IronTampingRod": {
        "Socket_Grip_Main": (0.0, 0.56, 0.0),
        "Socket_Tip_Strike": (0.0, 0.02, 0.0),
    },
    "WoodenFormworkMallet": {
        "Socket_Grip_Main": (0.0, 0.32, 0.0),
        "Socket_Impact": (0.48, 0.85, 0.0),
    },
    "ResonanceCompactionStaff": {
        "Socket_Grip_Main": (0.0, 0.52, 0.0),
        "Socket_Grip_Offhand": (0.0, 0.28, 0.0),
        "Socket_ResonanceTip": (0.0, 0.90, 0.0),
    },
    "BlacksmithBoxSpannerAndDriftPin": {
        "Socket_Grip_Main": (0.0, 0.50, 0.0),
        "Socket_WrenchJaw": (0.0, 0.90, 0.0),
    },
    "QuarryFeatherAndWedges": {
        "Socket_Root": (0.0, 0.04, 0.0),
        "Socket_StrikeHead": (0.0, 0.98, 0.0),
    },
    "BrickHod": {
        "Socket_Shoulder_Mount": (0.0, 0.66, -0.08),
        "Socket_Cargo_Fill": (0.0, 0.86, 0.06),
    },
    "PouringConcreteBucket": {
        "Socket_Grip_Main": (0.0, 0.96, 0.0),
        "Socket_PourSpout": (0.0, 0.72, 0.48),
    },
    "StrawShippingCrate": {
        "Socket_Carry_TwoHand": (0.0, 0.62, 0.0),
        "Socket_Cargo_Fill": (0.0, 0.76, 0.0),
    },
    "BeltedWorkLantern": {
        "Socket_Belt_Mount": (0.0, 0.72, -0.46),
        "Socket_Light_Emitter": (0.0, 0.46, 0.08),
    },
    "TripodSiteFloodlight": {
        "Socket_Base": (0.0, 0.0, 0.0),
        "Socket_Light_Emitter": (0.0, 0.88, 0.16),
    },
    "HaulerCarryHook": {
        "Socket_Grip_Left": (-0.42, 0.90, 0.0),
        "Socket_Grip_Right": (0.42, 0.90, 0.0),
        "Socket_Cargo_Clamp": (0.0, 0.22, 0.0),
    },
    "TimberFormworkBoard": {
        "Socket_Clamp_Left": (-0.49, 0.50, 0.0),
        "Socket_Clamp_Right": (0.49, 0.50, 0.0),
    },
    "TimberWedgeShoringProp": {
        "Socket_Base": (0.0, 0.0, 0.0),
        "Socket_TopCap": (0.0, 1.0, 0.0),
    },
    "IronScrewJackProp": {
        "Socket_Base": (0.0, 0.0, 0.0),
        "Socket_TopCap": (0.0, 1.0, 0.0),
    },
    "SiteTarpaulinShed": {
        "Socket_Anchor_FL": (-0.48, 0.0, 0.48),
        "Socket_Anchor_FR": (0.48, 0.0, 0.48),
        "Socket_Anchor_BL": (-0.48, 0.0, -0.48),
        "Socket_Anchor_BR": (0.48, 0.0, -0.48),
    },
    "HandQuernStone": {
        "Socket_Interact": (0.0, 0.78, 0.48),
        "Socket_Hopper": (0.0, 0.84, 0.0),
    },
    "ConcreteMixingTrough": {
        "Socket_Interact": (0.0, 0.76, 0.48),
        "Socket_FluidSurface": (0.0, 0.70, 0.0),
    },
    "MortarSlakingTrough": {
        "Socket_Interact": (0.0, 0.76, 0.48),
        "Socket_FluidSurface": (0.0, 0.70, 0.0),
    },
    "SiteBrazier": {
        "Socket_Base": (0.0, 0.0, 0.0),
        "Socket_Heat_Emitter": (0.0, 0.66, 0.0),
    },
    "ContinuousPaddleMixer": {
        "Socket_Shaft_Drive": (-0.49, 0.61, 0.0),
        "Socket_FluidSurface": (0.0, 0.55, 0.0),
    },
    "WaterwheelAssembly": {
        "Socket_Water_Pivot": (-0.12, 0.51, 0.0),
        "Socket_Shaft_Out": (0.49, 0.51, 0.0),
    },
    "MechanicalAutoBellows": {
        "Socket_Shaft_Drive": (-0.49, 0.59, -0.43),
        "Socket_Nozzle_Kiln": (0.0, 0.42, 0.49),
    },
    "LogAndSteelCart": {
        "Socket_Handle_Pull": (0.0, 0.64, 0.49),
        "Socket_Cargo_Bed": (0.0, 0.55, -0.05),
    },
}


def compute_r6_socket_positions(
    asset_id: str,
    required_sockets: list[str],
    tx: float,
    ty: float,
    tz: float,
) -> dict[str, tuple[float, float, float]]:
    """Varligin kanonik metre boyutlarina gore eksiksiz Socket_* koordinatlarini hesaplar."""
    ratio_map = R6_SOCKET_RATIOS.get(asset_id, {})
    sockets: dict[str, tuple[float, float, float]] = {}
    for sock in required_sockets:
        if sock in ratio_map:
            rx, ry, rz = ratio_map[sock]
            sockets[sock] = (rx * tx, ry * ty, rz * tz)
        else:
            sockets[sock] = (0.0, 0.5 * ty, 0.0)
    return sockets


def category_to_r6_folder(category: str) -> str:
    """Manifesto kategorisini Assets/Art/Generated alt klasorune esler."""
    mapping = {
        "CatalogItem": "Items",
        "ModularStructure": "Structures_Modular",
        "WorkshopDevice": "Workshops_29Devices",
        "SiteVehicle": "Siege_And_Vehicles",
        "SiegeWeapon": "Siege_And_Vehicles",
        "ClanStructure": "Structures_24Active",
    }
    return mapping.get(category, "Items")


def _pack_rgba(r: int, g: int, b: int, a: int) -> int:
    u32 = ((r & 0xFF) << 24) | ((g & 0xFF) << 16) | ((b & 0xFF) << 8) | (a & 0xFF)
    return u32 - 0x100000000 if u32 >= 0x80000000 else u32


def _unpack_rgba(packed: int) -> tuple[int, int, int, int]:
    u32 = packed & 0xFFFFFFFF
    return (
        (u32 >> 24) & 0xFF,
        (u32 >> 16) & 0xFF,
        (u32 >> 8) & 0xFF,
        u32 & 0xFF,
    )


# ==============================================================================
# BLENDER 4.2 BMESH PRIMITIF YARDIMCILARI (0 UV, %100 COLOR_0)
# ==============================================================================


def _bmesh_box(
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

    min_dim = min(sx, sy, sz)
    if bevel_amt > 0.001 and min_dim > 0.004:
        edges = list({e for v in verts for e in v.link_edges})
        bev = bmesh.ops.bevel(
            bm,
            geom=list(verts) + edges,
            offset=min_dim * bevel_amt,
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
    visited = set()
    for v in all_v:
        v.co = (rot_m @ v.co) + c_vec
        for f in v.link_faces:
            visited.add(f)
    for f in visited:
        if f[layer] == 0:
            f[layer] = packed


def _bmesh_loft(
    bm: Any,
    layer: Any,
    stations: list[tuple[tuple[float, float, float], tuple[float, float], float]],
    sides: int,
    rgba: tuple[int, int, int, int],
    cap_bottom: bool = True,
    cap_top: bool = True,
    twist_rad: float = 0.0,
) -> None:
    from mathutils import Matrix, Vector  # type: ignore[import-not-found]

    if len(stations) < 2 or sides < 3:
        return
    packed = _pack_rgba(*rgba)
    rings = []
    for s_idx, (center, radii, tilt_x) in enumerate(stations):
        cx, cy, cz = center
        rx, rz = radii
        rot_mat = Matrix.Rotation(tilt_x, 3, "X")
        ang_off = twist_rad * (s_idx / max(1, len(stations) - 1)) + (math.pi / sides)
        ring_v = []
        for i in range(sides):
            ang = (2.0 * math.pi * i / sides) + ang_off
            lv = Vector((math.cos(ang) * rx, 0.0, math.sin(ang) * rz))
            wv = rot_mat @ lv + Vector((cx, cy, cz))
            ring_v.append(bm.verts.new((wv.x, wv.y, wv.z)))
        rings.append(ring_v)

    for r_idx in range(len(rings) - 1):
        r0, r1 = rings[r_idx], rings[r_idx + 1]
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
                f[layer] = packed
            except ValueError:
                pass

    if cap_bottom:
        vb = bm.verts.new(stations[0][0])
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((vb, rings[0][ni], rings[0][i]))
                f[layer] = packed
            except ValueError:
                pass

    if cap_top:
        vt = bm.verts.new(stations[-1][0])
        tr = rings[-1]
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((vt, tr[i], tr[ni]))
                f[layer] = packed
            except ValueError:
                pass


def _bmesh_spine(
    bm: Any,
    layer: Any,
    spine_pts: list[tuple[tuple[float, float, float], float, float]],
    sides: int,
    rgba: tuple[int, int, int, int],
    cap_start: bool = True,
    cap_end: bool = True,
) -> None:
    from mathutils import Vector  # type: ignore[import-not-found]

    if len(spine_pts) < 2 or sides < 3:
        return
    packed = _pack_rgba(*rgba)
    rings = []
    for idx, (pt, rx, ry) in enumerate(spine_pts):
        p_cur = Vector(pt)
        if idx == 0:
            tan = (Vector(spine_pts[1][0]) - p_cur).normalized()
        elif idx == len(spine_pts) - 1:
            tan = (p_cur - Vector(spine_pts[idx - 1][0])).normalized()
        else:
            tan = (Vector(spine_pts[idx + 1][0]) - Vector(spine_pts[idx - 1][0])).normalized()
        if tan.length < 1e-6:
            tan = Vector((0.0, 1.0, 0.0))

        up_ref = Vector((0.0, 1.0, 0.0)) if abs(tan.y) < 0.92 else Vector((1.0, 0.0, 0.0))
        side_ax = tan.cross(up_ref).normalized()
        binorm_ax = side_ax.cross(tan).normalized()

        ring = []
        for i in range(sides):
            ang = 2.0 * math.pi * i / sides + (math.pi / sides)
            pos = p_cur + side_ax * (math.cos(ang) * rx) + binorm_ax * (math.sin(ang) * ry)
            ring.append(bm.verts.new((pos.x, pos.y, pos.z)))
        rings.append(ring)

    for r_idx in range(len(rings) - 1):
        r0, r1 = rings[r_idx], rings[r_idx + 1]
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((r0[i], r0[ni], r1[ni], r1[i]))
                f[layer] = packed
            except ValueError:
                pass

    if cap_start:
        vs = bm.verts.new(spine_pts[0][0])
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((vs, rings[0][ni], rings[0][i]))
                f[layer] = packed
            except ValueError:
                pass

    if cap_end:
        ve = bm.verts.new(spine_pts[-1][0])
        for i in range(sides):
            ni = (i + 1) % sides
            try:
                f = bm.faces.new((ve, rings[-1][i], rings[-1][ni]))
                f[layer] = packed
            except ValueError:
                pass


# ==============================================================================
# 23 FAZ R6 OZEL BLENDER 4.2 HEYKEL FONKSIYONLARI
# ==============================================================================


def _sculpt_iron_tamping_rod(bm: Any, layer: Any) -> None:
    """1. IronTampingRod (0.26 x 1.15 x 0.08m) - Mermi uclu demir sisleme cubugu."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.00, 0.0), (0.008, 0.008), 0.0),
            ((0.0, 0.05, 0.0), (0.026, 0.026), 0.0),
            ((0.0, 0.16, 0.0), (0.022, 0.022), 0.0),
        ],
        sides=8,
        rgba=(MAT_DAMASCUS_STEEL, 0, 244, 250),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.15, 0.0), (0.015, 0.015), 0.0),
            ((0.0, 0.62, 0.0), (0.016, 0.016), 0.0),
            ((0.0, 1.09, 0.0), (0.018, 0.018), 0.0),
        ],
        sides=8,
        rgba=(MAT_STEEL, 0, 224, 244),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.54, 0.0), (0.022, 0.022), 0.0), ((0.0, 0.74, 0.0), (0.022, 0.022), 0.0)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 145, 236),
    )
    for yc in (0.525, 0.735):
        _bmesh_loft(
            bm,
            layer,
            [((0.0, yc, 0.0), (0.025, 0.025), 0.0), ((0.0, yc + 0.02, 0.0), (0.025, 0.025), 0.0)],
            sides=6,
            rgba=(MAT_BRONZE, 0, 232, 248),
            cap_bottom=False,
            cap_top=False,
        )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.06, 0.0), (0.032, 0.040), 0.0), ((0.0, 1.15, 0.0), (0.028, 0.036), 0.0)],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 215, 242),
    )
    _bmesh_spine(
        bm,
        layer,
        [
            ((-0.13, 1.11, 0.0), 0.022, 0.022),
            ((0.00, 1.11, 0.0), 0.018, 0.018),
            ((0.13, 1.11, 0.0), 0.022, 0.022),
        ],
        sides=8,
        rgba=(MAT_STEEL, 0, 236, 248),
    )


def _sculpt_wooden_formwork_mallet(bm: Any, layer: Any) -> None:
    """2. WoodenFormworkMallet (0.22 x 0.54 x 0.13m) - Cemberli sert mese kalip tokmagi."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.00, 0.0), (0.026, 0.022), 0.0),
            ((0.0, 0.08, 0.0), (0.019, 0.016), 0.0),
            ((0.0, 0.34, 0.0), (0.021, 0.018), 0.0),
            ((0.0, 0.54, 0.0), (0.024, 0.020), 0.0),
        ],
        sides=8,
        rgba=(MAT_OAK_WOOD, 0, 172, 242),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.10, 0.0), (0.023, 0.020), 0.0), ((0.0, 0.24, 0.0), (0.023, 0.020), 0.0)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 140, 234),
        cap_bottom=False,
        cap_top=False,
    )
    _bmesh_spine(
        bm,
        layer,
        [
            ((-0.11, 0.455, 0.0), 0.056, 0.056),
            ((-0.05, 0.455, 0.0), 0.065, 0.065),
            ((0.05, 0.455, 0.0), 0.065, 0.065),
            ((0.11, 0.455, 0.0), 0.056, 0.056),
        ],
        sides=10,
        rgba=(MAT_IRONWOOD, 0, 185, 246),
    )
    for xh in (-0.085, 0.070):
        _bmesh_spine(
            bm,
            layer,
            [((xh, 0.455, 0.0), 0.064, 0.064), ((xh + 0.018, 0.455, 0.0), 0.064, 0.064)],
            sides=10,
            rgba=(MAT_WROUGHT_IRON, 0, 228, 248),
            cap_start=False,
            cap_end=False,
        )
    _bmesh_box(bm, layer, (0.0, 0.532, 0.0), (0.036, 0.016, 0.014), (MAT_FORMWORK_BOARD, 0, 195, 248))


def _sculpt_resonance_compaction_staff(bm: Any, layer: Any) -> None:
    """3. ResonanceCompactionStaff (0.22 x 1.55 x 0.22m) - Rezonans kristalli sikistirma asasi."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.00, 0.0), (0.038, 0.038), 0.0),
            ((0.0, 0.09, 0.0), (0.028, 0.028), 0.0),
            ((0.0, 0.18, 0.0), (0.022, 0.022), 0.0),
        ],
        sides=8,
        rgba=(MAT_STEEL, 0, 238, 248),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.17, 0.0), (0.019, 0.019), 0.0),
            ((0.0, 0.68, 0.0), (0.021, 0.021), 0.0),
            ((0.0, 1.15, 0.0), (0.024, 0.024), 0.0),
            ((0.0, 1.22, 0.0), (0.042, 0.042), 0.0),
        ],
        sides=8,
        rgba=(MAT_IRONWOOD, 0, 176, 242),
    )
    for yg in (0.38, 0.76):
        _bmesh_loft(
            bm,
            layer,
            [((0.0, yg, 0.0), (0.025, 0.025), 0.0), ((0.0, yg + 0.14, 0.0), (0.025, 0.025), 0.0)],
            sides=8,
            rgba=(MAT_LEATHER, 0, 145, 235),
            cap_bottom=False,
            cap_top=False,
        )
    for yr in (0.36, 0.92):
        _bmesh_loft(
            bm,
            layer,
            [((0.0, yr, 0.0), (0.028, 0.028), 0.0), ((0.0, yr + 0.025, 0.0), (0.028, 0.028), 0.0)],
            sides=8,
            rgba=(MAT_BRONZE, 0, 235, 250),
            cap_bottom=False,
            cap_top=False,
        )
    for i in range(4):
        ang = i * (0.5 * math.pi)
        ca, sa = math.cos(ang), math.sin(ang)
        _bmesh_spine(
            bm,
            layer,
            [
                ((ca * 0.038, 1.21, sa * 0.038), 0.014, 0.014),
                ((ca * 0.098, 1.38, sa * 0.098), 0.013, 0.013),
                ((ca * 0.026, 1.55, sa * 0.026), 0.010, 0.010),
            ],
            sides=4,
            rgba=(MAT_BRONZE, 0, 240, 250),
        )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 1.25, 0.0), (0.008, 0.008), 0.0),
            ((0.0, 1.38, 0.0), (0.056, 0.056), 0.0),
            ((0.0, 1.51, 0.0), (0.008, 0.008), 0.0),
        ],
        sides=6,
        rgba=(MAT_ASTRAL_RESONANCE, 185, 250, 255),
        twist_rad=0.25,
    )


def _sculpt_blacksmith_box_spanner(bm: Any, layer: Any) -> None:
    """4. BlacksmithBoxSpannerAndDriftPin (0.16 x 0.52 x 0.08m) - Bulon anahtari ve konik malafa."""
    _bmesh_spine(
        bm,
        layer,
        [
            ((0.000, 0.00, 0.0), 0.004, 0.004),
            ((0.000, 0.12, 0.0), 0.012, 0.011),
            ((-0.008, 0.24, 0.0), 0.018, 0.014),
            ((0.006, 0.36, 0.0), 0.021, 0.015),
            ((0.012, 0.41, 0.0), 0.024, 0.018),
        ],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 226, 246),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.22, 0.0), (0.022, 0.018), 0.0), ((0.0, 0.33, 0.0), (0.023, 0.019), 0.0)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 145, 236),
        cap_bottom=False,
        cap_top=False,
    )
    _bmesh_box(
        bm,
        layer,
        (0.010, 0.435, 0.0),
        (0.115, 0.048, 0.068),
        (MAT_STEEL, 0, 238, 250),
        bevel_amt=0.18,
    )
    _bmesh_box(
        bm,
        layer,
        (-0.048, 0.485, 0.0),
        (0.036, 0.070, 0.064),
        (MAT_DAMASCUS_STEEL, 0, 246, 252),
        rot_euler=(0.0, 0.0, -0.14),
    )
    _bmesh_box(
        bm,
        layer,
        (0.056, 0.485, 0.0),
        (0.036, 0.070, 0.064),
        (MAT_DAMASCUS_STEEL, 0, 246, 252),
        rot_euler=(0.0, 0.0, 0.14),
    )
    _bmesh_spine(
        bm,
        layer,
        [((-0.012, 0.38, -0.036), 0.016, 0.016), ((-0.012, 0.38, 0.036), 0.016, 0.016)],
        sides=6,
        rgba=(MAT_BRONZE, 0, 232, 248),
    )


def _sculpt_quarry_feather_and_wedges(bm: Any, layer: Any) -> None:
    """5. QuarryFeatherAndWedges (0.18 x 0.28 x 0.10m) - Tas ocagi tig ve cift kama takimi."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.02, 0.0), (0.008, 0.018), 0.0),
            ((0.0, 0.16, 0.0), (0.022, 0.026), 0.0),
            ((0.0, 0.25, 0.0), (0.028, 0.030), 0.0),
        ],
        sides=6,
        rgba=(MAT_DAMASCUS_STEEL, 0, 246, 252),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.245, 0.0), (0.032, 0.034), 0.0), ((0.0, 0.280, 0.0), (0.036, 0.038), 0.0)],
        sides=8,
        rgba=(MAT_STEEL, 0, 250, 254),
    )
    for sign in (-1.0, 1.0):
        _bmesh_spine(
            bm,
            layer,
            [
                ((sign * 0.024, 0.00, 0.0), 0.018, 0.022),
                ((sign * 0.036, 0.12, 0.0), 0.016, 0.024),
                ((sign * 0.044, 0.21, 0.0), 0.015, 0.024),
            ],
            sides=5,
            rgba=(MAT_WROUGHT_IRON, 0, 222, 244),
        )
        _bmesh_box(
            bm,
            layer,
            (sign * 0.066, 0.218, 0.0),
            (0.048, 0.022, 0.046),
            (MAT_WROUGHT_IRON, 0, 228, 246),
            rot_euler=(0.0, 0.0, -sign * 0.24),
        )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.10, 0.0), (0.062, 0.048), 0.0), ((0.0, 0.13, 0.0), (0.062, 0.048), 0.0)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 225, 246),
        cap_bottom=False,
        cap_top=False,
    )


def _sculpt_brick_hod(bm: Any, layer: Any) -> None:
    """6. BrickHod (0.38 x 1.32 x 0.56m) - V-kesitli omuz tugla ve harc teknesi."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.00, -0.04), (0.022, 0.022), 0.0),
            ((0.0, 0.48, -0.04), (0.024, 0.024), 0.0),
            ((0.0, 0.96, -0.04), (0.027, 0.027), 0.0),
        ],
        sides=8,
        rgba=(MAT_OAK_WOOD, 0, 170, 242),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.00, -0.04), (0.025, 0.025), 0.0), ((0.0, 0.08, -0.04), (0.025, 0.025), 0.0)],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 225, 246),
        cap_bottom=False,
        cap_top=False,
    )
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.87, -0.06),
        (0.14, 0.08, 0.18),
        (MAT_LEATHER, 0, 142, 236),
        bevel_amt=0.22,
    )
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.095, 1.11, 0.02),
            (0.26, 0.024, 0.52),
            (MAT_OAK_WOOD, 0, 176, 244),
            rot_euler=(0.0, 0.0, sign * 0.785398),
        )
        _bmesh_box(
            bm,
            layer,
            (sign * 0.085, 1.06, -0.04),
            (0.22, 0.030, 0.036),
            (MAT_WROUGHT_IRON, 0, 228, 246),
            rot_euler=(0.0, 0.0, sign * 0.785398),
        )
    _bmesh_box(
        bm,
        layer,
        (0.0, 1.12, -0.23),
        (0.24, 0.24, 0.026),
        (MAT_IRONWOOD, 0, 168, 240),
        rot_euler=(0.0, 0.0, 0.785398),
    )
    for bz in (-0.08, 0.13):
        _bmesh_box(
            bm,
            layer,
            (0.0, 1.15, bz),
            (0.12, 0.085, 0.18),
            (MAT_FIRED_BRICK, 0, 195, 246),
            bevel_amt=0.16,
        )


def _sculpt_pouring_concrete_bucket(bm: Any, layer: Any) -> None:
    """7. PouringConcreteBucket (0.34 x 0.38 x 0.38m) - Dokum gaga oluklu demir beton kovasi."""
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.00, -0.01), (0.115, 0.115), 0.0),
            ((0.0, 0.14, -0.01), (0.136, 0.136), 0.0),
            ((0.0, 0.27, -0.01), (0.155, 0.155), 0.0),
        ],
        sides=10,
        rgba=(MAT_STEEL, 0, 226, 246),
        cap_top=False,
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.21, -0.01), (0.132, 0.132), 0.0), ((0.0, 0.235, -0.01), (0.138, 0.138), 0.0)],
        sides=10,
        rgba=(MAT_WET_CONCRETE, 0, 138, 238),
    )
    for yh, rh in ((0.04, 0.126), (0.21, 0.154)):
        _bmesh_loft(
            bm,
            layer,
            [((0.0, yh, -0.01), (rh, rh), 0.0), ((0.0, yh + 0.024, -0.01), (rh + 0.003, rh + 0.003), 0.0)],
            sides=10,
            rgba=(MAT_WROUGHT_IRON, 0, 235, 248),
            cap_bottom=False,
            cap_top=False,
        )
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.032, 0.255, 0.155),
            (0.016, 0.056, 0.075),
            (MAT_STEEL, 0, 236, 250),
            rot_euler=(-0.22, sign * 0.34, 0.0),
        )
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.238, 0.152),
        (0.056, 0.016, 0.075),
        (MAT_STEEL, 0, 232, 248),
        rot_euler=(-0.26, 0.0, 0.0),
    )
    _bmesh_spine(
        bm,
        layer,
        [
            ((0.0, 0.06, -0.13), 0.010, 0.010),
            ((0.0, 0.09, -0.18), 0.010, 0.010),
            ((0.0, 0.15, -0.14), 0.010, 0.010),
        ],
        sides=6,
        rgba=(MAT_WROUGHT_IRON, 0, 228, 246),
    )
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.158, 0.26, -0.01),
            (0.022, 0.044, 0.032),
            (MAT_WROUGHT_IRON, 0, 230, 248),
        )
    _bmesh_spine(
        bm,
        layer,
        [
            ((-0.158, 0.27, -0.01), 0.010, 0.010),
            ((-0.115, 0.35, -0.01), 0.010, 0.010),
            ((0.115, 0.35, -0.01), 0.010, 0.010),
            ((0.158, 0.27, -0.01), 0.010, 0.010),
        ],
        sides=6,
        rgba=(MAT_STEEL, 0, 240, 250),
    )
    _bmesh_spine(
        bm,
        layer,
        [((-0.055, 0.365, -0.01), 0.018, 0.018), ((0.055, 0.365, -0.01), 0.018, 0.018)],
        sides=6,
        rgba=(MAT_OAK_WOOD, 0, 172, 244),
        cap_start=False,
        cap_end=False,
    )


def _sculpt_straw_shipping_crate(bm: Any, layer: Any) -> None:
    """8. StrawShippingCrate (0.76 x 0.48 x 0.56m) - Kirilgan cam/kiremit saman kasasi."""
    for sz in (-0.22, 0.22):
        _bmesh_box(bm, layer, (0.0, 0.02, sz), (0.74, 0.04, 0.06), (MAT_IRONWOOD, 0, 165, 238))
    _bmesh_box(bm, layer, (0.0, 0.055, 0.0), (0.72, 0.03, 0.50), (MAT_WOOD_PLANK, 0, 172, 240))
    for sx in (-0.34, 0.34):
        for sz in (-0.24, 0.24):
            _bmesh_box(bm, layer, (sx, 0.25, sz), (0.05, 0.42, 0.05), (MAT_OAK_WOOD, 0, 170, 242))
    for yh in (0.14, 0.28, 0.42):
        for sz in (-0.26, 0.26):
            _bmesh_box(bm, layer, (0.0, yh, sz), (0.75, 0.055, 0.024), (MAT_WOOD_PLANK, 0, 178, 244))
        for sx in (-0.36, 0.36):
            _bmesh_box(bm, layer, (sx, yh, 0.0), (0.024, 0.055, 0.53), (MAT_WOOD_PLANK, 0, 178, 244))
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.23, 0.0),
        (0.66, 0.30, 0.45),
        (MAT_STRAW_BUNDLE, 0, 195, 246),
        bevel_amt=0.18,
    )
    _bmesh_box(
        bm,
        layer,
        (-0.12, 0.36, 0.0),
        (0.24, 0.22, 0.34),
        (MAT_LEADED_GLASS, 0, 235, 252),
        rot_euler=(0.0, 0.0, 0.08),
    )
    _bmesh_box(
        bm,
        layer,
        (0.14, 0.35, 0.0),
        (0.22, 0.20, 0.34),
        (MAT_ROOF_TILE, 0, 188, 246),
        rot_euler=(0.0, 0.0, -0.10),
    )
    for sx in (-0.38, 0.38):
        _bmesh_box(bm, layer, (sx, 0.31, 0.0), (0.032, 0.036, 0.18), (MAT_STRAW_THATCH, 0, 165, 240))


def _sculpt_belted_work_lantern(bm: Any, layer: Any) -> None:
    """9. BeltedWorkLantern (0.18 x 0.30 x 0.20m) - Eller serbest pirinc/demir kemer feneri."""
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.00, 0.01), (0.075, 0.075), 0.0), ((0.0, 0.055, 0.01), (0.082, 0.082), 0.0)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 232, 248),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.055, 0.01), (0.068, 0.068), 0.0), ((0.0, 0.205, 0.01), (0.074, 0.074), 0.0)],
        sides=6,
        rgba=(MAT_LEADED_GLASS, 35, 235, 250),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.08, 0.01), (0.026, 0.026), 0.0), ((0.0, 0.165, 0.01), (0.008, 0.008), 0.0)],
        sides=6,
        rgba=(MAT_EMBER, 238, 248, 255),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.205, 0.01), (0.088, 0.088), 0.0),
            ((0.0, 0.255, 0.01), (0.052, 0.052), 0.0),
            ((0.0, 0.285, 0.01), (0.032, 0.032), 0.0),
        ],
        sides=8,
        rgba=(MAT_BRONZE, 0, 238, 250),
    )
    for i in range(4):
        ang = (0.5 * math.pi * i) + 0.25 * math.pi
        _bmesh_box(
            bm,
            layer,
            (math.cos(ang) * 0.076, 0.13, 0.01 + math.sin(ang) * 0.076),
            (0.010, 0.15, 0.010),
            (MAT_WROUGHT_IRON, 0, 224, 246),
        )
    _bmesh_spine(
        bm,
        layer,
        [
            ((-0.035, 0.275, 0.01), 0.007, 0.007),
            ((0.0, 0.300, 0.01), 0.007, 0.007),
            ((0.035, 0.275, 0.01), 0.007, 0.007),
        ],
        sides=5,
        rgba=(MAT_WROUGHT_IRON, 0, 230, 248),
    )
    _bmesh_box(bm, layer, (0.0, 0.185, -0.072), (0.046, 0.115, 0.044), (MAT_LEATHER, 0, 152, 238))


def _sculpt_tripod_site_floodlight(bm: Any, layer: Any) -> None:
    """10. TripodSiteFloodlight (0.88 x 1.72 x 0.88m) - Ucayakli bakir yansiticili santiye reflektoru."""
    for i in range(3):
        ang = (2.0 * math.pi * i / 3.0) + 0.5 * math.pi
        bx = math.cos(ang) * 0.42
        bz = math.sin(ang) * 0.42
        _bmesh_spine(
            bm,
            layer,
            [((bx, 0.02, bz), 0.024, 0.024), ((bx * 0.14, 1.16, bz * 0.14), 0.022, 0.022)],
            sides=6,
            rgba=(MAT_OAK_WOOD, 0, 172, 242),
        )
        _bmesh_box(bm, layer, (bx, 0.02, bz), (0.055, 0.04, 0.055), (MAT_WROUGHT_IRON, 0, 224, 244))
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.12, 0.0), (0.085, 0.085), 0.0), ((0.0, 1.22, 0.0), (0.072, 0.072), 0.0)],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 230, 248),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.86, 0.0), (0.095, 0.095), 0.0), ((0.0, 1.04, 0.0), (0.085, 0.085), 0.0)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 228, 246),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.20, 0.0), (0.024, 0.024), 0.0), ((0.0, 1.44, 0.0), (0.022, 0.022), 0.0)],
        sides=6,
        rgba=(MAT_STEEL, 0, 232, 248),
    )
    _bmesh_box(bm, layer, (0.0, 1.42, 0.0), (0.38, 0.032, 0.036), (MAT_WROUGHT_IRON, 0, 225, 246))
    for sx in (-0.18, 0.18):
        _bmesh_box(bm, layer, (sx, 1.52, 0.0), (0.028, 0.20, 0.036), (MAT_WROUGHT_IRON, 0, 225, 246))
    _bmesh_spine(
        bm,
        layer,
        [
            ((0.0, 1.53, -0.10), 0.06, 0.06),
            ((0.0, 1.53, 0.02), 0.15, 0.15),
            ((0.0, 1.53, 0.14), 0.19, 0.19),
        ],
        sides=10,
        rgba=(MAT_COPPER, 35, 246, 252),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.48, 0.08), (0.048, 0.048), 0.0), ((0.0, 1.59, 0.08), (0.032, 0.032), 0.0)],
        sides=8,
        rgba=(MAT_EMBER, 245, 252, 255),
    )
    for gy in (1.47, 1.59):
        _bmesh_box(bm, layer, (0.0, gy, 0.145), (0.34, 0.012, 0.012), (MAT_BRASS_GOLD, 0, 240, 250))


def _sculpt_hauler_carry_hook(bm: Any, layer: Any) -> None:
    """11. HaulerCarryHook (1.10 x 0.42 x 0.18m) - 2 kisilik agir kutuk ve H-kolon tasima masasi."""
    _bmesh_spine(
        bm,
        layer,
        [
            ((-0.55, 0.38, 0.0), 0.028, 0.028),
            ((0.00, 0.38, 0.0), 0.034, 0.034),
            ((0.55, 0.38, 0.0), 0.028, 0.028),
        ],
        sides=8,
        rgba=(MAT_IRONWOOD, 0, 176, 244),
    )
    for xg in (-0.48, 0.32):
        _bmesh_spine(
            bm,
            layer,
            [((xg, 0.38, 0.0), 0.033, 0.033), ((xg + 0.16, 0.38, 0.0), 0.033, 0.033)],
            sides=8,
            rgba=(MAT_LEATHER, 0, 146, 236),
            cap_start=False,
            cap_end=False,
        )
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.32, 0.0),
        (0.12, 0.14, 0.16),
        (MAT_WROUGHT_IRON, 0, 230, 248),
        bevel_amt=0.18,
    )
    for sign in (-1.0, 1.0):
        _bmesh_spine(
            bm,
            layer,
            [
                ((-sign * 0.035, 0.27, sign * 0.022), 0.020, 0.024),
                ((sign * 0.145, 0.14, sign * 0.022), 0.022, 0.026),
                ((sign * 0.055, 0.015, sign * 0.022), 0.012, 0.016),
            ],
            sides=6,
            rgba=(MAT_STEEL, 0, 242, 250),
        )


def _sculpt_timber_formwork_board(bm: Any, layer: Any) -> None:
    """12. TimberFormworkBoard (2.00 x 0.80 x 0.12m) - Zivanali ve demir kelepceli mese kalip panosu."""
    for idx in range(4):
        yc = 0.10 + idx * 0.195
        mat = MAT_FORMWORK_BOARD if (idx % 2 == 0) else MAT_OAK_WOOD
        _bmesh_box(bm, layer, (0.0, yc, 0.018), (1.96, 0.185, 0.036), (mat, 0, 178, 244))
    _bmesh_box(bm, layer, (0.0, 0.79, 0.018), (1.94, 0.022, 0.020), (MAT_OAK_WOOD, 0, 185, 246))
    _bmesh_box(bm, layer, (0.0, 0.01, 0.018), (1.96, 0.020, 0.038), (MAT_IRONWOOD, 0, 165, 238))
    for xb in (-0.82, 0.0, 0.82):
        _bmesh_box(bm, layer, (xb, 0.40, -0.028), (0.08, 0.78, 0.052), (MAT_IRONWOOD, 0, 170, 242))
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.41, 0.40, -0.024),
            (0.06, 0.88, 0.036),
            (MAT_OAK_WOOD, 0, 168, 240),
            rot_euler=(0.0, 0.0, sign * 0.82),
        )
    for sign in (-1.0, 1.0):
        for yc in (0.18, 0.62):
            _bmesh_box(
                bm,
                layer,
                (sign * 0.96, yc, 0.0),
                (0.08, 0.065, 0.12),
                (MAT_WROUGHT_IRON, 0, 232, 248),
            )


def _sculpt_timber_wedge_shoring_prop(bm: Any, layer: Any) -> None:
    """13. TimberWedgeShoringProp (0.48 x 2.40 x 0.42m) - Cift kamali ahsap dikme."""
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.035, 0.0),
        (0.36, 0.07, 0.42),
        (MAT_IRONWOOD, 0, 165, 238),
        bevel_amt=0.14,
    )
    _bmesh_box(
        bm,
        layer,
        (-0.025, 0.10, 0.0),
        (0.30, 0.055, 0.24),
        (MAT_FORMWORK_BOARD, 0, 192, 246),
        bevel_amt=0.14,
        rot_euler=(0.0, 0.0, 0.07),
    )
    _bmesh_box(
        bm,
        layer,
        (0.025, 0.15, 0.0),
        (0.30, 0.055, 0.24),
        (MAT_OAK_WOOD, 0, 184, 244),
        bevel_amt=0.14,
        rot_euler=(0.0, 0.0, -0.07),
    )
    _bmesh_box(
        bm,
        layer,
        (0.0, 1.24, 0.0),
        (0.15, 2.12, 0.15),
        (MAT_OAK_WOOD, 0, 174, 242),
        bevel_amt=0.12,
    )
    for yh in (0.32, 2.12):
        _bmesh_box(bm, layer, (0.0, yh, 0.0), (0.175, 0.06, 0.175), (MAT_WROUGHT_IRON, 0, 228, 248))
    _bmesh_box(bm, layer, (0.0, 2.34, 0.0), (0.48, 0.12, 0.20), (MAT_IRONWOOD, 0, 172, 244))
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.14, 2.15, 0.0),
            (0.07, 0.34, 0.09),
            (MAT_OAK_WOOD, 0, 170, 242),
            rot_euler=(0.0, 0.0, -sign * 0.68),
        )


def _sculpt_iron_screw_jack_prop(bm: Any, layer: Any) -> None:
    """14. IronScrewJackProp (0.44 x 2.40 x 0.44m) - Dovme demir vidali kriko dikme."""
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.03, 0.0),
        (0.36, 0.06, 0.36),
        (MAT_WROUGHT_IRON, 0, 222, 244),
        bevel_amt=0.14,
    )
    for i in range(4):
        ang = 0.5 * math.pi * i
        _bmesh_box(
            bm,
            layer,
            (math.cos(ang) * 0.10, 0.14, math.sin(ang) * 0.10),
            (0.11 if i % 2 == 0 else 0.03, 0.18, 0.03 if i % 2 == 0 else 0.11),
            (MAT_IRON_CAST, 0, 212, 240),
        )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.06, 0.0), (0.072, 0.072), 0.0), ((0.0, 1.38, 0.0), (0.066, 0.066), 0.0)],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 228, 246),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.34, 0.0), (0.095, 0.095), 0.0), ((0.0, 1.40, 0.0), (0.095, 0.095), 0.0)],
        sides=8,
        rgba=(MAT_IRON_CAST, 0, 220, 244),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 1.40, 0.0), (0.105, 0.105), 0.0), ((0.0, 1.54, 0.0), (0.105, 0.105), 0.0)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 238, 250),
    )
    _bmesh_spine(
        bm,
        layer,
        [((-0.22, 1.47, 0.0), 0.020, 0.020), ((0.22, 1.47, 0.0), 0.020, 0.020)],
        sides=6,
        rgba=(MAT_STEEL, 0, 242, 250),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 1.52, 0.0), (0.048, 0.048), 0.0),
            ((0.0, 1.72, 0.0), (0.056, 0.056), 0.0),
            ((0.0, 1.92, 0.0), (0.048, 0.048), 0.0),
            ((0.0, 2.12, 0.0), (0.056, 0.056), 0.0),
            ((0.0, 2.28, 0.0), (0.048, 0.048), 0.0),
        ],
        sides=6,
        rgba=(MAT_STEEL, 0, 246, 252),
        twist_rad=0.8,
    )
    _bmesh_box(bm, layer, (0.0, 2.30, 0.0), (0.34, 0.04, 0.24), (MAT_WROUGHT_IRON, 0, 230, 248))
    for sz in (-0.105, 0.105):
        _bmesh_box(bm, layer, (0.0, 2.35, sz), (0.34, 0.10, 0.03), (MAT_WROUGHT_IRON, 0, 232, 248))
    _bmesh_box(bm, layer, (0.0, 1.47, 0.0), (0.035, 0.035, 0.44), (MAT_STEEL, 0, 238, 250))


def _sculpt_site_tarpaulin_shed(bm: Any, layer: Any) -> None:
    """15. SiteTarpaulinShed (2.80 x 2.15 x 2.40m) - 4 kazikli yagli bez santiye sundurmasi."""
    for sx in (-1.12, 1.12):
        for sz in (-0.92, 0.92):
            _bmesh_loft(
                bm,
                layer,
                [((sx, 0.0, sz), (0.055, 0.055), 0.0), ((sx, 1.62, sz), (0.050, 0.050), 0.0)],
                sides=6,
                rgba=(MAT_OAK_WOOD, 0, 172, 242),
            )
            ax = sx * 1.23
            az = sz * 1.26
            _bmesh_box(bm, layer, (ax, 0.12, az), (0.06, 0.24, 0.06), (MAT_IRONWOOD, 0, 165, 238))
            _bmesh_box(
                bm,
                layer,
                (0.5 * (sx + ax), 0.85, 0.5 * (sz + az)),
                (0.025, 1.52, 0.025),
                (MAT_STRAW_THATCH, 0, 170, 240),
                rot_euler=(-0.18 * (1 if sz > 0 else -1), 0.0, 0.18 * (1 if sx > 0 else -1)),
            )
    for sz in (-0.72, 0.0, 0.72):
        _bmesh_box(bm, layer, (0.0, 0.04, sz), (2.05, 0.08, 0.10), (MAT_IRONWOOD, 0, 165, 238))
    for px in (-0.78, -0.26, 0.26, 0.78):
        _bmesh_box(bm, layer, (px, 0.10, 0.0), (0.44, 0.04, 1.72), (MAT_WOOD_PLANK, 0, 176, 244))
    for bx in (-0.38, 0.38):
        _bmesh_box(bm, layer, (bx, 0.23, 0.0), (0.56, 0.22, 0.82), (MAT_LIMESTONE, 0, 165, 242))
    _bmesh_box(bm, layer, (0.0, 2.09, 0.0), (0.10, 0.10, 2.32), (MAT_OAK_WOOD, 0, 175, 244))
    for sx in (-1.12, 1.12):
        _bmesh_box(bm, layer, (sx, 1.62, 0.0), (0.09, 0.09, 2.02), (MAT_OAK_WOOD, 0, 172, 242))
    for sign, mat in ((-1.0, MAT_CANVAS_TARP), (1.0, MAT_SAGE_TARP)):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.66, 1.84, 0.0),
            (1.44, 0.04, 2.26),
            (mat, 0, 156, 244),
            rot_euler=(0.0, 0.0, -sign * 0.38),
        )


def _sculpt_hand_quern_stone(bm: Any, layer: Any) -> None:
    """16. HandQuernStone (0.92 x 1.02 x 0.92m) - Klinker ve puzolan tas el degirmeni."""
    for sx in (-0.38, 0.38):
        for sz in (-0.38, 0.38):
            _bmesh_box(bm, layer, (sx, 0.26, sz), (0.09, 0.52, 0.09), (MAT_IRONWOOD, 0, 168, 240))
    for s in (-0.38, 0.38):
        _bmesh_box(bm, layer, (0.0, 0.16, s), (0.76, 0.07, 0.07), (MAT_OAK_WOOD, 0, 172, 242))
        _bmesh_box(bm, layer, (s, 0.16, 0.0), (0.07, 0.07, 0.76), (MAT_OAK_WOOD, 0, 172, 242))
    _bmesh_box(bm, layer, (0.0, 0.51, 0.0), (0.88, 0.06, 0.88), (MAT_OAK_WOOD, 0, 175, 244))
    for s in (-0.42, 0.42):
        _bmesh_box(bm, layer, (s, 0.57, 0.0), (0.06, 0.08, 0.88), (MAT_WOOD_PLANK, 0, 178, 244))
    _bmesh_box(bm, layer, (0.0, 0.57, -0.42), (0.80, 0.08, 0.06), (MAT_WOOD_PLANK, 0, 178, 244))
    _bmesh_box(bm, layer, (0.0, 0.52, 0.42), (0.24, 0.05, 0.12), (MAT_WOOD_PLANK, 0, 182, 246))
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.54, 0.0), (0.36, 0.36), 0.0), ((0.0, 0.67, 0.0), (0.35, 0.35), 0.0)],
        sides=12,
        rgba=(MAT_BASALT, 0, 188, 242),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.68, 0.0), (0.345, 0.345), 0.0),
            ((0.0, 0.78, 0.0), (0.340, 0.340), 0.0),
            ((0.0, 0.82, 0.0), (0.315, 0.315), 0.0),
        ],
        sides=12,
        rgba=(MAT_STONE, 0, 205, 246),
    )
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.81, 0.0), (0.12, 0.12), 0.0), ((0.0, 0.87, 0.0), (0.085, 0.085), 0.0)],
        sides=10,
        rgba=(MAT_LIMESTONE, 0, 212, 248),
    )
    _bmesh_box(bm, layer, (0.0, 0.83, 0.0), (0.18, 0.03, 0.04), (MAT_WROUGHT_IRON, 0, 232, 248))
    _bmesh_box(bm, layer, (0.24, 0.82, 0.12), (0.07, 0.04, 0.07), (MAT_WROUGHT_IRON, 0, 228, 246))
    _bmesh_loft(
        bm,
        layer,
        [((0.24, 0.81, 0.12), (0.024, 0.024), 0.0), ((0.24, 1.02, 0.12), (0.028, 0.028), 0.0)],
        sides=8,
        rgba=(MAT_OAK_WOOD, 0, 178, 246),
    )


def _sculpt_concrete_mixing_trough(bm: Any, layer: Any) -> None:
    """17. ConcreteMixingTrough (1.85x0.68x1.10m) - Yamuk kalas-kusakli beton teknesi + kapak."""
    # 3 adet pahli A-kizak travers ayagi + boyuna alt sasi (X in [-0.925, +0.925], Z in [-0.55, +0.55])
    for sx in (-0.72, 0.0, 0.72):
        _bmesh_box(
            bm,
            layer,
            (sx, 0.06, 0.0),
            (0.14, 0.12, 1.04),
            (MAT_IRONWOOD, 0, 168, 232),
            bevel_amt=0.16,
        )
    for sz in (-0.34, 0.34):
        _bmesh_box(bm, layer, (0.0, 0.14, sz), (1.70, 0.06, 0.12), (MAT_OAK_WOOD, 0, 174, 236))

    # Tek parca kutu duvar yerine disari acilan (flared) 2 sira bindirmeli kalas yanak + dis kaburgalar!
    for sign_z in (-1.0, 1.0):
        tilt_x = sign_z * 0.22
        _bmesh_box(
            bm,
            layer,
            (0.0, 0.28, sign_z * 0.43),
            (1.74, 0.22, 0.055),
            (MAT_OAK_WOOD, 0, 176, 240),
            rot_euler=(tilt_x, 0.0, 0.0),
        )
        _bmesh_box(
            bm,
            layer,
            (0.0, 0.48, sign_z * 0.48),
            (1.78, 0.22, 0.055),
            (MAT_WOOD_PLANK, 0, 184, 246),
            rot_euler=(tilt_x, 0.0, 0.0),
        )
        # Ust kupeste dudagi
        _bmesh_box(bm, layer, (0.0, 0.59, sign_z * 0.515), (1.82, 0.045, 0.07), (MAT_IRONWOOD, 0, 178, 248))

    for sign_x in (-1.0, 1.0):
        tilt_z = -sign_x * 0.18
        _bmesh_box(
            bm,
            layer,
            (sign_x * 0.85, 0.38, 0.0),
            (0.06, 0.44, 0.88),
            (MAT_IRONWOOD, 0, 172, 242),
            rot_euler=(0.0, 0.0, tilt_z),
        )

    # 4 kose ve orta dikey demir kusak kaburgalari + ust gergi milleri
    for sx in (-0.88, -0.44, 0.44, 0.88):
        for sign_z in (-1.0, 1.0):
            _bmesh_box(
                bm, layer, (sx, 0.39, sign_z * 0.50), (0.06, 0.44, 0.06), (MAT_WROUGHT_IRON, 0, 230, 248)
            )
    for sx in (-0.44, 0.44):
        _bmesh_box(bm, layer, (sx, 0.61, 0.0), (0.036, 0.036, 1.06), (MAT_WROUGHT_IRON, 0, 236, 250))

    # Duvarlardan net iceride 3 parcali fasetli yas beton harci tepeleri (sifir painter sort tasmasi!)
    for cx, cy, wx in ((-0.46, 0.36, 0.46), (0.0, 0.39, 0.48), (0.46, 0.35, 0.46)):
        _bmesh_box(
            bm,
            layer,
            (cx, cy, 0.0),
            (wx, 0.16, 0.68),
            (MAT_WET_CONCRETE, 0, 146, 242),
            bevel_amt=0.22,
        )

    # On (+Z = +0.55) surgulu celik beton bosaltma savagi (pouring chute + gate lever)
    _bmesh_box(bm, layer, (0.0, 0.38, 0.53), (0.28, 0.34, 0.04), (MAT_STEEL, 0, 238, 250))
    for sx in (-0.13, 0.13):
        _bmesh_box(
            bm,
            layer,
            (sx, 0.27, 0.54),
            (0.03, 0.20, 0.06),
            (MAT_WROUGHT_IRON, 0, 228, 246),
            rot_euler=(0.24, 0.0, 0.0),
        )
    # Tekne ustunde capraz duran uzun sapli demir beton karistirma capasi (Y -> 0.68m)
    _bmesh_spine(
        bm,
        layer,
        [((-0.78, 0.63, -0.24), 0.020, 0.020), ((0.76, 0.67, 0.22), 0.020, 0.020)],
        sides=6,
        rgba=(MAT_FORMWORK_BOARD, 0, 188, 250),
    )
    _bmesh_box(
        bm,
        layer,
        (-0.76, 0.57, -0.24),
        (0.04, 0.15, 0.22),
        (MAT_STEEL, 0, 240, 250),
        rot_euler=(0.0, 0.28, 0.22),
    )


def _sculpt_mortar_slaking_trough(bm: Any, layer: Any) -> None:
    """18. MortarSlakingTrough (1.65x0.62x0.96m) - Cift hazneli ekzotermik kirec sondurme teknesi."""
    # 3 adet pahli kesme tas ocak ayagi + alt kiris tabani
    for sx in (-0.64, 0.0, 0.64):
        _bmesh_box(
            bm,
            layer,
            (sx, 0.065, 0.0),
            (0.18, 0.13, 0.90),
            (MAT_COBBLESTONE, 0, 186, 236),
            bevel_amt=0.18,
        )
    _bmesh_box(bm, layer, (0.0, 0.145, 0.0), (1.52, 0.05, 0.78), (MAT_IRONWOOD, 0, 168, 238))

    # Disari egimli (splayed) sol/sag bolmeli kalas yanaklar + orta demir kusak + ust kupeste cercevesi
    for sign_z in (-1.0, 1.0):
        tilt_x = sign_z * 0.19
        for half_x in (-0.39, 0.39):
            _bmesh_box(
                bm,
                layer,
                (half_x, 0.26, sign_z * 0.39),
                (0.78, 0.20, 0.05),
                (MAT_IRONWOOD, 0, 172, 240),
                rot_euler=(tilt_x, 0.0, 0.0),
            )
            _bmesh_box(
                bm,
                layer,
                (half_x, 0.44, sign_z * 0.43),
                (0.80, 0.20, 0.05),
                (MAT_OAK_WOOD, 0, 180, 246),
                rot_euler=(tilt_x, 0.0, 0.0),
            )
        _bmesh_box(
            bm, layer, (0.0, 0.54, sign_z * 0.455), (1.65, 0.04, 0.05), (MAT_FORMWORK_BOARD, 0, 188, 250)
        )
        _bmesh_box(
            bm, layer, (-0.18, 0.36, sign_z * 0.45), (0.05, 0.38, 0.05), (MAT_WROUGHT_IRON, 0, 230, 248)
        )

    for sign_x in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign_x * 0.78, 0.35, 0.0),
            (0.055, 0.39, 0.80),
            (MAT_IRONWOOD, 0, 172, 242),
            rot_euler=(0.0, 0.0, -sign_x * 0.15),
        )
        for sign_z in (-1.0, 1.0):
            _bmesh_box(
                bm,
                layer,
                (sign_x * 0.80, 0.36, sign_z * 0.44),
                (0.05, 0.38, 0.05),
                (MAT_WROUGHT_IRON, 0, 230, 248),
            )

    # Orta delikli demir suzgec bolmesi (Perforated Strainer Gate: X = -0.18)
    _bmesh_box(bm, layer, (-0.18, 0.38, 0.0), (0.035, 0.36, 0.74), (MAT_WROUGHT_IRON, 0, 232, 248))
    _bmesh_box(bm, layer, (-0.18, 0.57, 0.0), (0.06, 0.04, 0.22), (MAT_STEEL, 0, 242, 252))

    # Sol hazne: kaynayan sonmemis kirec topaklari + sag hazne: dinlenmis kaymak kirec (duvardan net iceride!)
    _bmesh_box(
        bm,
        layer,
        (-0.47, 0.34, 0.0),
        (0.42, 0.16, 0.58),
        (MAT_LIMESTONE, 28, 204, 246),
        bevel_amt=0.16,
    )
    for lx, wx in ((0.10, 0.42), (0.48, 0.34)):
        _bmesh_box(
            bm,
            layer,
            (lx, 0.33, 0.0),
            (wx, 0.15, 0.58),
            (MAT_SLAKED_LIME, 16, 202, 250),
            bevel_amt=0.16,
        )

    # Ustte capraz duran delikli kirec gelberi kuregi (Mortar Larry Hoe: Y -> 0.62m)
    _bmesh_spine(
        bm,
        layer,
        [((-0.66, 0.58, -0.20), 0.018, 0.018), ((0.72, 0.61, 0.20), 0.018, 0.018)],
        sides=6,
        rgba=(MAT_OAK_WOOD, 0, 182, 248),
    )
    _bmesh_box(
        bm,
        layer,
        (-0.64, 0.53, -0.20),
        (0.035, 0.13, 0.20),
        (MAT_WROUGHT_IRON, 0, 232, 248),
        rot_euler=(0.0, 0.26, 0.18),
    )


def _sculpt_site_brazier(bm: Any, layer: Any) -> None:
    """19. SiteBrazier (0.68x0.94x0.68m) - Disa acilan kafes kaburgali, kozlu santiye mangali."""
    # Sekizgen pahli kul/tas alt tablası
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.00, 0.0), (0.30, 0.30), 0.0), ((0.0, 0.055, 0.0), (0.27, 0.27), 0.0)],
        sides=8,
        rgba=(MAT_COBBLESTONE, 0, 186, 236),
    )

    # 3 adet kavisli disa acilan dovme demir ayak (Tripod Scroll Legs)
    for i in range(3):
        ang = 2.0 * math.pi * i / 3.0 + 0.26
        ca, sa = math.cos(ang), math.sin(ang)
        _bmesh_spine(
            bm,
            layer,
            [
                ((ca * 0.31, 0.03, sa * 0.31), 0.024, 0.024),
                ((ca * 0.25, 0.17, sa * 0.25), 0.022, 0.022),
                ((ca * 0.17, 0.33, sa * 0.17), 0.025, 0.025),
            ],
            sides=5,
            rgba=(MAT_WROUGHT_IRON, 0, 228, 246),
        )

    # Alt konik ates canagi (Fire Pan: Y = 0.29 .. 0.43m)
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.29, 0.0), (0.14, 0.14), 0.0),
            ((0.0, 0.36, 0.0), (0.22, 0.22), 0.0),
            ((0.0, 0.43, 0.0), (0.25, 0.25), 0.0),
        ],
        sides=8,
        rgba=(MAT_IRON_CAST, 22, 224, 246),
    )

    # 2 yatay percinli kasnak cemberi + Yan tasima halkalari
    for yh, rh in ((0.55, 0.275), (0.71, 0.305)):
        _bmesh_loft(
            bm,
            layer,
            [((0.0, yh, 0.0), (rh, rh), 0.0), ((0.0, yh + 0.034, 0.0), (rh, rh), 0.0)],
            sides=8,
            rgba=(MAT_WROUGHT_IRON, 28, 234, 248),
            cap_bottom=False,
            cap_top=False,
        )
    for sign_x in (-1.0, 1.0):
        _bmesh_box(bm, layer, (sign_x * 0.315, 0.565, 0.0), (0.04, 0.055, 0.08), (MAT_STEEL, 0, 240, 250))

    # Canak kenarindan baslayip disa acilan 8 adet egimli demir sepet kaburgasi (asla canak altina sarkmaz!)
    for i in range(8):
        ang = 2.0 * math.pi * i / 8.0
        ca, sa = math.cos(ang), math.sin(ang)
        _bmesh_spine(
            bm,
            layer,
            [((ca * 0.235, 0.41, sa * 0.235), 0.016, 0.016), ((ca * 0.295, 0.74, sa * 0.295), 0.016, 0.016)],
            sides=4,
            rgba=(MAT_WROUGHT_IRON, 26, 230, 248),
        )

    # Kafes icinde fasetli komur yatagi + parlayan kor tepecikleri (T^4 Blackbody kor!)
    _bmesh_loft(
        bm,
        layer,
        [((0.0, 0.38, 0.0), (0.20, 0.20), 0.0), ((0.0, 0.50, 0.0), (0.18, 0.18), 0.0)],
        sides=7,
        rgba=(MAT_COAL, 65, 205, 242),
    )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.46, 0.0), (0.17, 0.17), 0.0),
            ((0.0, 0.59, 0.0), (0.13, 0.13), 0.0),
            ((0.0, 0.67, 0.0), (0.04, 0.04), 0.0),
        ],
        sides=7,
        rgba=(MAT_EMBER, 242, 248, 255),
    )

    # 3 dikme uzerinde yukselen duman bosluklu kivilcim siperi sapkasi + tepe bacasi (Y = 0.73 .. 0.94m)
    for i in range(3):
        ang = 2.0 * math.pi * i / 3.0
        ca, sa = math.cos(ang), math.sin(ang)
        _bmesh_spine(
            bm,
            layer,
            [((ca * 0.285, 0.72, sa * 0.285), 0.014, 0.014), ((ca * 0.24, 0.83, sa * 0.24), 0.014, 0.014)],
            sides=4,
            rgba=(MAT_WROUGHT_IRON, 20, 230, 246),
        )
    _bmesh_loft(
        bm,
        layer,
        [
            ((0.0, 0.81, 0.0), (0.335, 0.335), 0.0),
            ((0.0, 0.89, 0.0), (0.11, 0.11), 0.0),
            ((0.0, 0.94, 0.0), (0.07, 0.07), 0.0),
        ],
        sides=8,
        rgba=(MAT_IRON_CAST, 32, 230, 250),
    )


def _sculpt_continuous_paddle_mixer(bm: Any, layer: Any) -> None:
    """20. ContinuousPaddleMixer (1.95 x 1.18 x 1.15m) - Saft tahrikli surekli beton mikseri."""
    for sz in (-0.48, 0.48):
        _bmesh_box(bm, layer, (0.0, 0.05, sz), (1.76, 0.10, 0.12), (MAT_IRONWOOD, 0, 168, 240))
    for sx in (-0.74, 0.74):
        for sz in (-0.44, 0.44):
            _bmesh_box(bm, layer, (sx, 0.36, sz), (0.10, 0.62, 0.10), (MAT_IRONWOOD, 0, 170, 242))
        _bmesh_box(bm, layer, (sx, 0.28, 0.0), (0.10, 0.10, 0.96), (MAT_OAK_WOOD, 0, 174, 244))
    _bmesh_spine(
        bm,
        layer,
        [((-0.74, 0.56, 0.0), 0.38, 0.32), ((0.74, 0.56, 0.0), 0.38, 0.32)],
        sides=8,
        rgba=(MAT_STEEL, 0, 224, 246),
    )
    for sx in (-0.76, 0.76):
        _bmesh_box(
            bm,
            layer,
            (sx, 0.64, 0.0),
            (0.08, 0.66, 0.82),
            (MAT_WROUGHT_IRON, 0, 228, 248),
            bevel_amt=0.14,
        )
    for sz in (-0.38, 0.38):
        _bmesh_box(bm, layer, (0.0, 0.82, sz), (1.48, 0.34, 0.07), (MAT_OAK_WOOD, 0, 176, 244))
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.66, 0.0),
        (1.40, 0.18, 0.66),
        (MAT_WET_CONCRETE, 0, 140, 242),
        bevel_amt=0.16,
    )
    for sz in (-0.42, 0.42):
        _bmesh_box(
            bm,
            layer,
            (0.0, 1.05, sz),
            (1.36, 0.24, 0.06),
            (MAT_FORMWORK_BOARD, 0, 184, 246),
            rot_euler=(-0.22 * (1 if sz > 0 else -1), 0.0, 0.0),
        )
    for sx in (-0.66, 0.66):
        _bmesh_box(bm, layer, (sx, 1.05, 0.0), (0.06, 0.24, 0.88), (MAT_FORMWORK_BOARD, 0, 184, 246))
    _bmesh_spine(
        bm,
        layer,
        [((-0.97, 0.72, 0.0), 0.042, 0.042), ((0.86, 0.72, 0.0), 0.042, 0.042)],
        sides=8,
        rgba=(MAT_STEEL, 0, 242, 250),
    )
    for idx, px in enumerate((-0.52, -0.26, 0.0, 0.26, 0.52)):
        _bmesh_box(
            bm,
            layer,
            (px, 0.72, 0.0),
            (0.05, 0.36, 0.14),
            (MAT_DAMASCUS_STEEL, 0, 246, 252),
            rot_euler=(idx * 0.62, 0.35, 0.0),
        )
    _bmesh_spine(
        bm,
        layer,
        [((-0.92, 0.72, 0.0), 0.30, 0.30), ((-0.84, 0.72, 0.0), 0.30, 0.30)],
        sides=10,
        rgba=(MAT_BRONZE, 0, 236, 250),
    )
    for ga in (0.0, 0.5 * math.pi):
        _bmesh_box(
            bm,
            layer,
            (-0.88, 0.72, 0.0),
            (0.09, 0.66, 0.08),
            (MAT_WROUGHT_IRON, 0, 232, 248),
            rot_euler=(ga, 0.0, 0.0),
        )


def _sculpt_waterwheel_assembly(bm: Any, layer: Any) -> None:
    """21. WaterwheelAssembly (1.55 x 2.85 x 2.60m) - Mese kanatli akarsu carki ve disli saft."""
    for sx in (-0.54, 0.38):
        _bmesh_box(
            bm,
            layer,
            (sx, 0.24, 0.0),
            (0.28, 0.48, 1.42),
            (MAT_COBBLESTONE, 0, 188, 242),
            bevel_amt=0.14,
        )
        for sz in (-0.42, 0.42):
            _bmesh_box(
                bm,
                layer,
                (sx, 0.92, sz * 0.55),
                (0.14, 1.06, 0.14),
                (MAT_IRONWOOD, 0, 170, 242),
                rot_euler=(0.32 * (1 if sz > 0 else -1), 0.0, 0.0),
            )
        _bmesh_box(bm, layer, (sx, 1.44, 0.0), (0.22, 0.16, 0.32), (MAT_BRONZE, 0, 236, 250))

    _bmesh_spine(
        bm,
        layer,
        [((-0.68, 1.46, 0.0), 0.11, 0.11), ((0.52, 1.46, 0.0), 0.11, 0.11)],
        sides=8,
        rgba=(MAT_IRONWOOD, 0, 176, 244),
    )
    _bmesh_spine(
        bm,
        layer,
        [((0.48, 1.46, 0.0), 0.055, 0.055), ((0.775, 1.46, 0.0), 0.055, 0.055)],
        sides=6,
        rgba=(MAT_STEEL, 0, 242, 250),
    )

    segs = 10
    r_wheel = 1.22
    cy = 1.48
    seg_len = 2.0 * r_wheel * math.sin(math.pi / segs) * 1.06
    for wx in (-0.34, 0.12):
        for k in range(segs):
            ang = (2.0 * math.pi * k) / segs
            py = cy + math.cos(ang) * r_wheel
            pz = math.sin(ang) * r_wheel
            _bmesh_box(
                bm,
                layer,
                (wx, py, pz),
                (0.08, 0.14, seg_len),
                (MAT_OAK_WOOD, 0, 178, 246),
                rot_euler=(ang, 0.0, 0.0),
            )
        for sp_ang in (0.0, 0.5 * math.pi):
            _bmesh_box(
                bm,
                layer,
                (wx, cy, 0.0),
                (0.06, r_wheel * 2.02, 0.11),
                (MAT_IRONWOOD, 0, 172, 244),
                rot_euler=(sp_ang, 0.0, 0.0),
            )

    for k in range(segs):
        ang = (2.0 * math.pi * (k + 0.5)) / segs
        py = cy + math.cos(ang) * (r_wheel + 0.06)
        pz = math.sin(ang) * (r_wheel + 0.06)
        _bmesh_box(
            bm,
            layer,
            (-0.11, py, pz),
            (0.54, 0.24, 0.045),
            (MAT_FORMWORK_BOARD, 0, 186, 248),
            rot_euler=(ang + 0.28, 0.0, 0.0),
        )

    _bmesh_spine(
        bm,
        layer,
        [((0.52, 1.46, 0.0), 0.44, 0.44), ((0.62, 1.46, 0.0), 0.44, 0.44)],
        sides=10,
        rgba=(MAT_OAK_WOOD, 0, 182, 246),
    )
    for ca in (0.0, math.pi / 3.0, 2.0 * math.pi / 3.0):
        _bmesh_box(
            bm,
            layer,
            (0.57, 1.46, 0.0),
            (0.14, 0.96, 0.09),
            (MAT_WROUGHT_IRON, 0, 232, 248),
            rot_euler=(ca, 0.0, 0.0),
        )


def _sculpt_mechanical_auto_bellows(bm: Any, layer: Any) -> None:
    """22. MechanicalAutoBellows (1.25 x 1.05 x 1.65m) - Kam tahrikli cift deri koruk."""
    for sx in (-0.52, 0.52):
        for sz in (-0.68, 0.38):
            _bmesh_box(bm, layer, (sx, 0.36, sz), (0.09, 0.72, 0.09), (MAT_IRONWOOD, 0, 168, 240))
    for sz in (-0.68, 0.38):
        _bmesh_box(bm, layer, (0.0, 0.26, sz), (1.10, 0.09, 0.10), (MAT_OAK_WOOD, 0, 174, 244))
    _bmesh_box(bm, layer, (0.0, 0.70, 0.38), (1.10, 0.09, 0.10), (MAT_OAK_WOOD, 0, 174, 244))

    _bmesh_spine(
        bm,
        layer,
        [((-0.625, 0.62, -0.68), 0.042, 0.042), ((0.56, 0.62, -0.68), 0.042, 0.042)],
        sides=8,
        rgba=(MAT_STEEL, 0, 238, 250),
    )
    _bmesh_spine(
        bm,
        layer,
        [((-0.61, 0.62, -0.68), 0.22, 0.22), ((-0.55, 0.62, -0.68), 0.22, 0.22)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 234, 248),
    )
    for bx, rot_x in ((-0.26, 0.35), (0.26, 1.92)):
        _bmesh_box(
            bm,
            layer,
            (bx, 0.62, -0.68),
            (0.08, 0.26, 0.12),
            (MAT_WROUGHT_IRON, 0, 228, 246),
            rot_euler=(rot_x, 0.0, 0.0),
        )

    for idx, bx in enumerate((-0.27, 0.27)):
        inflate = 0.22 if idx == 0 else 0.14
        _bmesh_loft(
            bm,
            layer,
            [
                ((bx, 0.32, -0.18), (0.20, 0.44), 0.0),
                ((bx, 0.32 + inflate * 0.45, -0.16), (0.23, 0.46), 0.04),
                ((bx, 0.32 + inflate * 0.85, -0.14), (0.19, 0.42), 0.08),
                ((bx, 0.32 + inflate * 1.35, -0.12), (0.21, 0.43), 0.12),
            ],
            sides=6,
            rgba=(MAT_LEATHER, 0, 152, 240),
        )
        top_y = 0.36 + inflate * 1.45
        _bmesh_box(
            bm,
            layer,
            (bx, top_y, -0.14),
            (0.42, 0.05, 0.92),
            (MAT_OAK_WOOD, 0, 178, 246),
            rot_euler=(0.14 if idx == 0 else 0.04, 0.0, 0.0),
        )
        _bmesh_box(
            bm,
            layer,
            (bx, top_y + 0.12, -0.34),
            (0.22, 0.18, 0.22),
            (MAT_COBBLESTONE, 0, 192, 244),
        )

    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.15, 0.42, 0.40),
            (0.11, 0.11, 0.36),
            (MAT_BRONZE, 0, 232, 248),
            rot_euler=(0.0, -sign * 0.42, 0.0),
        )
    _bmesh_spine(
        bm,
        layer,
        [((0.0, 0.43, 0.48), 0.075, 0.075), ((0.0, 0.43, 0.825), 0.036, 0.036)],
        sides=6,
        rgba=(MAT_DAMASCUS_STEEL, 40, 246, 252),
    )


def _sculpt_log_and_steel_cart(bm: Any, layer: Any) -> None:
    """23. LogAndSteelCart (1.48 x 1.02 x 2.75m) - 4 tekerlekli agir tomruk ve H-kolon arabasi."""
    for sx in (-0.67, 0.67):
        for sz in (-0.82, 0.48):
            _bmesh_spine(
                bm,
                layer,
                [((sx - 0.055, 0.38, sz), 0.38, 0.38), ((sx + 0.055, 0.38, sz), 0.38, 0.38)],
                sides=10,
                rgba=(MAT_IRONWOOD, 0, 174, 244),
            )
            _bmesh_box(bm, layer, (sx * 1.04, 0.38, sz), (0.06, 0.12, 0.12), (MAT_WROUGHT_IRON, 0, 232, 248))

    for sz in (-0.82, 0.48):
        _bmesh_box(bm, layer, (0.0, 0.38, sz), (1.36, 0.07, 0.07), (MAT_WROUGHT_IRON, 0, 228, 246))
        _bmesh_box(bm, layer, (0.0, 0.45, sz), (1.16, 0.10, 0.16), (MAT_IRONWOOD, 0, 170, 242))

    for sx in (-0.44, 0.44):
        _bmesh_box(bm, layer, (sx, 0.52, -0.18), (0.12, 0.12, 2.28), (MAT_IRONWOOD, 0, 172, 244))
    for bz in (-1.12, -0.50, 0.12, 0.74):
        _bmesh_box(bm, layer, (0.0, 0.56, bz), (1.18, 0.09, 0.14), (MAT_OAK_WOOD, 0, 178, 246))
    for px in (-0.22, 0.0, 0.22):
        _bmesh_box(bm, layer, (px, 0.53, -0.18), (0.16, 0.04, 2.16), (MAT_WOOD_PLANK, 0, 175, 244))

    for sx in (-0.55, 0.55):
        for sz in (-1.02, -0.18, 0.66):
            _bmesh_box(bm, layer, (sx, 0.78, sz), (0.06, 0.48, 0.06), (MAT_WROUGHT_IRON, 0, 232, 248))
    for sx in (-0.55, 0.55):
        _bmesh_box(bm, layer, (sx, 0.62, -0.18), (0.04, 0.04, 1.76), (MAT_STEEL, 0, 236, 250))

    _bmesh_box(bm, layer, (0.0, 0.48, 0.92), (0.22, 0.10, 0.18), (MAT_WROUGHT_IRON, 0, 230, 248))
    for sign in (-1.0, 1.0):
        _bmesh_box(
            bm,
            layer,
            (sign * 0.11, 0.54, 1.08),
            (0.06, 0.06, 0.36),
            (MAT_IRONWOOD, 0, 174, 244),
            rot_euler=(-0.22, -sign * 0.28, 0.0),
        )
    _bmesh_box(
        bm,
        layer,
        (0.0, 0.61, 1.24),
        (0.07, 0.07, 0.32),
        (MAT_OAK_WOOD, 0, 178, 246),
        rot_euler=(-0.22, 0.0, 0.0),
    )
    _bmesh_box(bm, layer, (0.0, 0.66, 1.355), (0.52, 0.055, 0.055), (MAT_STEEL, 0, 240, 250))


R6_SCULPT_DISPATCH: dict[str, Any] = {
    "IronTampingRod": _sculpt_iron_tamping_rod,
    "WoodenFormworkMallet": _sculpt_wooden_formwork_mallet,
    "ResonanceCompactionStaff": _sculpt_resonance_compaction_staff,
    "BlacksmithBoxSpannerAndDriftPin": _sculpt_blacksmith_box_spanner,
    "QuarryFeatherAndWedges": _sculpt_quarry_feather_and_wedges,
    "BrickHod": _sculpt_brick_hod,
    "PouringConcreteBucket": _sculpt_pouring_concrete_bucket,
    "StrawShippingCrate": _sculpt_straw_shipping_crate,
    "BeltedWorkLantern": _sculpt_belted_work_lantern,
    "TripodSiteFloodlight": _sculpt_tripod_site_floodlight,
    "HaulerCarryHook": _sculpt_hauler_carry_hook,
    "TimberFormworkBoard": _sculpt_timber_formwork_board,
    "TimberWedgeShoringProp": _sculpt_timber_wedge_shoring_prop,
    "IronScrewJackProp": _sculpt_iron_screw_jack_prop,
    "SiteTarpaulinShed": _sculpt_site_tarpaulin_shed,
    "HandQuernStone": _sculpt_hand_quern_stone,
    "ConcreteMixingTrough": _sculpt_concrete_mixing_trough,
    "MortarSlakingTrough": _sculpt_mortar_slaking_trough,
    "SiteBrazier": _sculpt_site_brazier,
    "ContinuousPaddleMixer": _sculpt_continuous_paddle_mixer,
    "WaterwheelAssembly": _sculpt_waterwheel_assembly,
    "MechanicalAutoBellows": _sculpt_mechanical_auto_bellows,
    "LogAndSteelCart": _sculpt_log_and_steel_cart,
}


def is_r6_asset(asset_id: str) -> bool:
    """Verilen assetId Faz R6 23-varlik tablosunda yer aliyorsa True dondurur."""
    return asset_id in R6_SCULPT_DISPATCH


def sculpt_r6_asset_bmesh(bm: Any, layer: Any, asset_id: str) -> bool:
    """bpy_sculpt_worker veya dogrudan Blender calistirmasi icin R6 bmesh heykelini uretir."""
    fn = R6_SCULPT_DISPATCH.get(asset_id)
    if fn is None:
        return False
    fn(bm, layer)
    return True


def _write_glb_binary_color32(
    out_glb_path: Path,
    mesh_name: str,
    positions: list[tuple[float, float, float]],
    normals: list[tuple[float, float, float]],
    colors: list[tuple[int, int, int, int]],
    indices: list[int],
    sockets: dict[str, tuple[float, float, float]],
) -> Path:
    """0 gomulu dokulu, %100 UV-Free COLOR_0 (VEC4 UNSIGNED_BYTE normalized) GLB 2.0 yazar."""
    out_glb_path.parent.mkdir(parents=True, exist_ok=True)
    v_count = len(positions)
    i_count = len(indices)

    pos_bytes = bytearray()
    nrm_bytes = bytearray()
    col_bytes = bytearray()
    min_x = min_y = min_z = float("inf")
    max_x = max_y = max_z = float("-inf")

    for i in range(v_count):
        px, py, pz = positions[i]
        nx, ny, nz = normals[i]
        cr, cg, cb, ca = colors[i]
        min_x, min_y, min_z = min(min_x, px), min(min_y, py), min(min_z, pz)
        max_x, max_y, max_z = max(max_x, px), max(max_y, py), max(max_z, pz)
        pos_bytes.extend(struct.pack("<fff", px, py, pz))
        nrm_bytes.extend(struct.pack("<fff", nx, ny, nz))
        col_bytes.extend(struct.pack("<BBBB", cr, cg, cb, ca))

    use_u32 = v_count > 65535
    idx_bytes = bytearray()
    pack_fmt = "<I" if use_u32 else "<H"
    for idx in indices:
        idx_bytes.extend(struct.pack(pack_fmt, idx))
    while len(idx_bytes) % 4 != 0:
        idx_bytes.append(0)

    bin_blob = bytearray()
    pos_off = len(bin_blob)
    bin_blob.extend(pos_bytes)
    nrm_off = len(bin_blob)
    bin_blob.extend(nrm_bytes)
    col_off = len(bin_blob)
    bin_blob.extend(col_bytes)
    idx_off = len(bin_blob)
    bin_blob.extend(idx_bytes)

    nodes: list[dict[str, Any]] = [{"name": mesh_name, "mesh": 0}]
    child_indices: list[int] = []
    for sock_name, (sx, sy, sz) in sockets.items():
        child_indices.append(len(nodes))
        nodes.append({"name": sock_name, "translation": [float(sx), float(sy), float(sz)]})
    if child_indices:
        nodes[0]["children"] = child_indices

    gltf_dict: dict[str, Any] = {
        "asset": {"version": "2.0", "generator": "Stratocraft-Blender42-FazR6-Factory"},
        "scene": 0,
        "scenes": [{"nodes": [0]}],
        "nodes": nodes,
        "meshes": [
            {
                "name": mesh_name,
                "primitives": [
                    {
                        "attributes": {"POSITION": 0, "NORMAL": 1, "COLOR_0": 2},
                        "indices": 3,
                        "mode": 4,
                    }
                ],
            }
        ],
        "buffers": [{"byteLength": len(bin_blob)}],
        "bufferViews": [
            {"buffer": 0, "byteOffset": pos_off, "byteLength": len(pos_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": nrm_off, "byteLength": len(nrm_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": col_off, "byteLength": len(col_bytes), "target": 34962},
            {"buffer": 0, "byteOffset": idx_off, "byteLength": len(idx_bytes), "target": 34963},
        ],
        "accessors": [
            {
                "bufferView": 0,
                "componentType": 5126,
                "count": v_count,
                "type": "VEC3",
                "min": [min_x, min_y, min_z],
                "max": [max_x, max_y, max_z],
            },
            {"bufferView": 1, "componentType": 5126, "count": v_count, "type": "VEC3"},
            {
                "bufferView": 2,
                "componentType": 5121,
                "normalized": True,
                "count": v_count,
                "type": "VEC4",
            },
            {
                "bufferView": 3,
                "componentType": 5125 if use_u32 else 5123,
                "count": i_count,
                "type": "SCALAR",
            },
        ],
    }

    json_bytes = bytearray(json.dumps(gltf_dict, separators=(",", ":")).encode("utf-8"))
    while len(json_bytes) % 4 != 0:
        json_bytes.append(0x20)

    total_len = 12 + 8 + len(json_bytes) + 8 + len(bin_blob)
    with out_glb_path.open("wb") as handle:
        handle.write(struct.pack("<III", 0x46546C67, 2, total_len))
        handle.write(struct.pack("<II", len(json_bytes), 0x4E4F534A))
        handle.write(json_bytes)
        handle.write(struct.pack("<II", len(bin_blob), 0x004E4942))
        handle.write(bin_blob)
    return out_glb_path


def _build_all_r6_inside_blender() -> list[dict[str, Any]]:
    """Headless Blender 4.2 sureci icinde 23 Faz R6 modelini uretir."""
    import bmesh  # type: ignore[import-not-found]
    import bpy  # type: ignore[import-not-found]

    manifest_path = FACTORY_DIR / "Stratocraft_Asset_Manifest.json"
    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    r6_entries = [item for item in manifest_data["assets"] if item["assetId"] in R6_SCULPT_DISPATCH]

    built: list[dict[str, Any]] = []
    for raw in r6_entries:
        for obj in list(bpy.data.objects):
            bpy.data.objects.remove(obj, do_unlink=True)
        for msh in list(bpy.data.meshes):
            bpy.data.meshes.remove(msh, do_unlink=True)

        asset_id = str(raw["assetId"])
        category = str(raw["category"])
        dims = raw["targetDimensionsMeters"]
        tx, ty, tz = float(dims["x"]), float(dims["y"]), float(dims["z"])
        poly_budget = int(raw["polyBudget"]["lod0"])
        default_mat = max(1, int(raw["defaultMaterialId"]))
        req_sockets = [str(s) for s in raw.get("requiredSockets", [])]

        bm = bmesh.new()
        layer = bm.faces.layers.int.new("sc_rgba")
        sculpt_r6_asset_bmesh(bm, layer, asset_id)
        bmesh.ops.triangulate(bm, faces=bm.faces[:])

        mesh_data = bpy.data.meshes.new(asset_id)
        bm.to_mesh(mesh_data)
        bm.free()

        obj = bpy.data.objects.new(asset_id, mesh_data)
        bpy.context.collection.objects.link(obj)
        bpy.context.view_layer.objects.active = obj

        eval_mesh = mesh_data
        if len(mesh_data.polygons) > poly_budget:
            ratio = max(0.10, (poly_budget - 6) / float(len(mesh_data.polygons)))
            dec = obj.modifiers.new(name="SC_R6BudgetDecimate", type="DECIMATE")
            dec.decimate_type = "COLLAPSE"
            dec.ratio = ratio
            for _ in range(4):
                depsgraph = bpy.context.evaluated_depsgraph_get()
                eval_obj = obj.evaluated_get(depsgraph)
                candidate = bpy.data.meshes.new_from_object(eval_obj)
                if len(candidate.polygons) <= poly_budget:
                    eval_mesh = candidate
                    break
                dec.ratio *= 0.90
                eval_mesh = candidate

        bm_out = bmesh.new()
        bm_out.from_mesh(eval_mesh)
        bmesh.ops.triangulate(bm_out, faces=bm_out.faces[:])
        bm_out.verts.ensure_lookup_table()
        bm_out.faces.ensure_lookup_table()

        xs = [v.co.x for v in bm_out.verts]
        ys = [v.co.y for v in bm_out.verts]
        zs = [v.co.z for v in bm_out.verts]
        min_x, max_x = min(xs), max(xs)
        min_y, max_y = min(ys), max(ys)
        min_z, max_z = min(zs), max(zs)

        cur_dx = max(max_x - min_x, 1e-6)
        cur_dy = max(max_y - min_y, 1e-6)
        cur_dz = max(max_z - min_z, 1e-6)
        mid_x = 0.5 * (min_x + max_x)
        mid_z = 0.5 * (min_z + max_z)

        sx, sy, sz = tx / cur_dx, ty / cur_dy, tz / cur_dz
        for v in bm_out.verts:
            v.co.x = (v.co.x - mid_x) * sx
            v.co.y = (v.co.y - min_y) * sy
            v.co.z = (v.co.z - mid_z) * sz

        bm_out.normal_update()
        out_layer = bm_out.faces.layers.int.get("sc_rgba")

        positions: list[tuple[float, float, float]] = []
        normals: list[tuple[float, float, float]] = []
        colors: list[tuple[int, int, int, int]] = []
        indices: list[int] = []

        for f_idx, face in enumerate(bm_out.faces):
            if len(face.verts) != 3:
                continue
            p0 = (float(face.verts[0].co.x), float(face.verts[0].co.y), float(face.verts[0].co.z))
            p1 = (float(face.verts[1].co.x), float(face.verts[1].co.y), float(face.verts[1].co.z))
            p2 = (float(face.verts[2].co.x), float(face.verts[2].co.y), float(face.verts[2].co.z))
            fn = face.normal
            n_tup = (float(fn.x), float(fn.y), float(fn.z))

            packed = face[out_layer] if out_layer is not None else 0
            if packed != 0:
                r, g, b, a = _unpack_rgba(packed)
            else:
                r, g, b, a = default_mat, 0, 185, 242
            if r == 0:
                r = default_mat

            avg_y01 = max(0.0, min(1.0, (p0[1] + p1[1] + p2[1]) / max(3.0 * ty, 1e-4)))
            facet_jitter = ((f_idx * 43) % 27) - 13
            b_final = max(18, min(255, b + facet_jitter))
            ao_height = int(178 + avg_y01 * 66 + fn.y * 12)
            a_final = max(120, min(255, min(a, ao_height)))
            col_tup = (r, g, b_final, a_final)

            base_i = len(positions)
            positions.extend((p0, p1, p2))
            normals.extend((n_tup, n_tup, n_tup))
            colors.extend((col_tup, col_tup, col_tup))
            indices.extend((base_i, base_i + 1, base_i + 2))

        bm_out.free()
        sockets = compute_r6_socket_positions(asset_id, req_sockets, tx, ty, tz)
        sub_folder = category_to_r6_folder(category)
        out_glb = REPO_ROOT / "Assets" / "Art" / "Generated" / sub_folder / f"{asset_id}.glb"
        _write_glb_binary_color32(out_glb, asset_id, positions, normals, colors, indices, sockets)
        tris = len(indices) // 3
        print(f"[FazR6-Blender42] Built {asset_id} -> {sub_folder}/{asset_id}.glb ({tris}/{poly_budget} tri)")
        built.append({"asset_id": asset_id, "path": str(out_glb), "triangles": tris})

    return built


def build_r6_python_fallback_glb(spec: Any, out_glb_path: Path) -> Path:
    """Blender bulunmayan CI ortamlarinda ManifestEntry icin Color32 soketli yedek GLB uretir."""
    import numpy as np

    from generators.base_generator import _append_box_part, write_color32_glb

    tx, ty, tz = spec.target_dimensions_meters
    hx = 0.5 * tx
    hz = 0.5 * tz
    mat_id = max(1, int(spec.default_material_id) & 0xFF)
    accent_mat = MAT_WROUGHT_IRON if mat_id != MAT_WROUGHT_IRON else MAT_OAK_WOOD

    positions: list[tuple[float, float, float]] = []
    normals: list[tuple[float, float, float]] = []
    colors: list[tuple[int, int, int, int]] = []
    indices: list[int] = []

    _append_box_part(
        positions,
        normals,
        colors,
        indices,
        (-hx, 0.0, -hz),
        (hx, ty * 0.26, hz),
        (accent_mat, 0, 185, 225),
        profile="sculpted",
    )
    _append_box_part(
        positions,
        normals,
        colors,
        indices,
        (-hx * 0.74, ty * 0.22, -hz * 0.74),
        (hx * 0.74, ty * 0.78, hz * 0.74),
        (mat_id, 0, 210, 242),
        profile="sculpted",
    )
    _append_box_part(
        positions,
        normals,
        colors,
        indices,
        (-hx * 0.92, ty * 0.74, -hz * 0.92),
        (hx * 0.92, ty, hz * 0.92),
        (mat_id, 20, 236, 250),
        profile="crystal",
    )

    sockets = compute_r6_socket_positions(spec.asset_id, spec.required_sockets, tx, ty, tz)
    return write_color32_glb(
        out_glb_path=out_glb_path,
        mesh_name=spec.asset_id,
        positions=np.array(positions, dtype=np.float32),
        normals=np.array(normals, dtype=np.float32),
        colors_rgba_u8=np.array(colors, dtype=np.uint8),
        indices_u16=np.array(indices, dtype=np.uint16),
        sockets=sockets,
    )


def run_r6_generate_validate_and_render_sheets() -> int:
    """Python .venv icinden Headless Blender 4.2 baslatir, 23 GLB dogrular ve 4-acili PNG uretir."""
    import subprocess

    import pygltflib

    from asset_validator import validate_glb_asset
    from contact_sheet_renderer import render_4angle_contact_sheet
    from generators.base_generator import ManifestEntry
    from generators.blender.blender_runner import resolve_blender_executable

    blender_exe = resolve_blender_executable()
    if blender_exe is None:
        print("[FazR6 HATA] Headless Blender 4.2 bulunamadi!", file=sys.stderr)
        return 1

    cmd = [
        str(blender_exe),
        "--background",
        "--factory-startup",
        "--python-exit-code",
        "1",
        "--python",
        str(Path(__file__).resolve()),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=180, check=False)
    if proc.stdout:
        print(proc.stdout.strip())
    if proc.returncode != 0:
        print(f"[FazR6 Blender HATA] code={proc.returncode}\n{proc.stderr}", file=sys.stderr)
        return 1

    manifest_path = FACTORY_DIR / "Stratocraft_Asset_Manifest.json"
    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    entries = [
        ManifestEntry.from_dict(raw)
        for raw in manifest_data["assets"]
        if raw["assetId"] in R6_SCULPT_DISPATCH
    ]

    sheets_dir = REPO_ROOT / "Screenshots" / "RevVerification" / "R6" / "ContactSheets"
    sheets_dir.mkdir(parents=True, exist_ok=True)

    pass_count = 0
    embedded_tex_count = 0
    for entry in entries:
        sub_folder = category_to_r6_folder(entry.category)
        glb_path = REPO_ROOT / "Assets" / "Art" / "Generated" / sub_folder / f"{entry.asset_id}.glb"
        sheet_path = sheets_dir / f"{entry.asset_id}_contact_sheet.png"

        render_4angle_contact_sheet(glb_path, sheet_path, prefer_blender_cli=False)
        res = validate_glb_asset(glb_path, entry, contact_sheet_png=sheet_path)

        gltf = pygltflib.GLTF2().load(str(glb_path))
        tex_n = len(gltf.textures or []) + len(gltf.images or [])
        embedded_tex_count += tex_n

        if res.is_valid and tex_n == 0:
            pass_count += 1
            rel_glb = glb_path.relative_to(REPO_ROOT).as_posix()
            rel_png = sheet_path.relative_to(REPO_ROOT).as_posix()
            print(
                f"[PASS] {entry.asset_id:32s} | {res.triangle_count:3d}/{entry.poly_budget_lod0:3d} tri | "
                f"Mats={res.detected_material_ids} | {rel_glb} | {rel_png}"
            )
        else:
            print(f"[FAIL] {entry.asset_id}: errors={res.errors}, embedded_tex={tex_n}", file=sys.stderr)

    tex_dir = REPO_ROOT / "Assets" / "Art" / "Generated" / "Textures"
    total_tex_mb = sum(p.stat().st_size for p in tex_dir.glob("*") if p.is_file()) / (1024.0 * 1024.0)
    print(
        f"\n[FazR6 OZET] Dogrulanan={pass_count}/{len(entries)} PASS | "
        f"Gomulu Doku={embedded_tex_count} (+0.0 MB) | "
        f"Kuresel Doku VRAM={total_tex_mb:.4f} MB (< 16.0 MB)"
    )
    return 0 if (pass_count == len(entries) and embedded_tex_count == 0 and total_tex_mb < 16.0) else 1


def main() -> int:
    try:
        import bpy  # type: ignore[import-not-found]  # noqa: F401

        in_blender = True
    except ImportError:
        in_blender = False

    if in_blender:
        _build_all_r6_inside_blender()
        return 0
    return run_r6_generate_validate_and_render_sheets()


if __name__ == "__main__":
    raise SystemExit(main())
