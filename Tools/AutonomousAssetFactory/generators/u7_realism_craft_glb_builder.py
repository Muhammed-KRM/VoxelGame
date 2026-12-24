"""Stratocraft Otonom 3B Fabrika - Faz U7 Gercekci Malzeme, Tezgah, Mentese ve Kizak 11 GLB Ureticisi.

DOK4 Bolum 8.1 kapsamindaki 11 yeni UV-Free COLOR_0 (Color32: R=MaterialID, G=0, B=Sharpness, A=Vertex AO,
0 gomulu doku, +0.0 MB VRAM) 3B kalip, kurutma rafi, fiziksel montaj tezgahi, yontma/yarma aleti, mentese ve
palet kizagi modelini Headless Blender 4.2 LTS ile uretir, asset_validator.py ile dogrular ve 4-acili 512x512
PNG kontrol kartlarini BuildLogs/Previews/ altina kaydeder.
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

# Kanonik MaterialIdCatalog / bake_material_lut.py ID'leri (1..255, 0=Air yasak)
MAT_STONE = 1
MAT_SAND = 4
MAT_BASALT = 7
MAT_COBBLESTONE = 8
MAT_WATER = 12
MAT_CLAY = 16
MAT_LIMESTONE = 20
MAT_COPPER = 30
MAT_IRON_CAST = 32
MAT_BRASS = 35
MAT_COAL = 44
MAT_BRONZE = 50
MAT_STEEL = 51
MAT_DAMASCUS_STEEL = 60
MAT_OAK_WOOD = 70
MAT_IRONWOOD = 71
MAT_RAWHIDE_CORD = 74
MAT_LEATHER = 75
MAT_BONE_SINEW = 76
MAT_WOOD_PLANK = 121
MAT_FIRED_BRICK = 128
MAT_ROOF_TILE = 129
MAT_ADOBE_BRICK = 130
MAT_WROUGHT_IRON = 134
MAT_TIMBER_SHINGLE = 136
MAT_FORMWORK_BEECH = 152

U7_ASSET_IDS: tuple[str, ...] = (
    "BrickMold1",
    "BrickMold4",
    "CurvedTileMold",
    "BrickDryingRack",
    "CarpentryAssemblyBench",
    "BlacksmithWeldingBench",
    "ToolBroadaxe",
    "ToolFroeWedge",
    "IronHingeHardware",
    "LeatherStrapHinge",
    "PalletSled",
)

# Normalize edilmis boyutlara (-0.5..+0.5 X, 0.0..1.0 Y, -0.5..+0.5 Z) gore fiziksel soket oranlari
U7_SOCKET_RATIOS: dict[str, dict[str, tuple[float, float, float]]] = {
    "BrickMold1": {
        "Socket_Grip_Left": (-0.46, 0.52, 0.0),
        "Socket_Grip_Right": (0.46, 0.52, 0.0),
        "Socket_Cavity_Center": (0.0, 0.44, 0.0),
    },
    "BrickMold4": {
        "Socket_Grip_Left": (-0.46, 0.54, 0.0),
        "Socket_Grip_Right": (0.46, 0.54, 0.0),
        "Socket_Slot_1": (-0.278, 0.44, 0.0),
        "Socket_Slot_2": (-0.093, 0.44, 0.0),
        "Socket_Slot_3": (0.093, 0.44, 0.0),
        "Socket_Slot_4": (0.278, 0.44, 0.0),
    },
    "CurvedTileMold": {
        "Socket_Carry_TwoHand": (0.0, 0.35, 0.0),
        "Socket_TileArchSurface": (0.0, 0.68, 0.02),
        "Socket_StrikeWire": (0.0, 0.92, -0.10),
    },
    "BrickDryingRack": {
        "Socket_Interact": (0.0, 0.45, 0.48),
        "Socket_Shelf_Tier1": (0.0, 0.22, 0.0),
        "Socket_Shelf_Tier2": (0.0, 0.43, 0.0),
        "Socket_Shelf_Tier3": (0.0, 0.64, 0.0),
        "Socket_RoofApex": (0.0, 0.98, 0.0),
    },
    "CarpentryAssemblyBench": {
        "Socket_Interact": (0.0, 0.86, 0.48),
        "Socket_WorkSurface": (0.0, 0.89, 0.04),
        "Socket_ViseJaw": (-0.35, 0.80, 0.47),
        "Socket_ExtensionRail": (0.49, 0.76, 0.0),
        "Socket_ToolRail": (0.0, 0.96, -0.44),
    },
    "BlacksmithWeldingBench": {
        "Socket_Interact": (-0.10, 0.84, 0.48),
        "Socket_WorkSurface": (-0.14, 0.85, 0.0),
        "Socket_ClampJig": (-0.12, 0.96, -0.04),
        "Socket_QuenchLip": (0.38, 0.80, 0.0),
    },
    "ToolBroadaxe": {
        "Socket_Grip_Main": (-0.16, 0.28, 0.32),
        "Socket_Grip_Offhand": (-0.16, 0.10, 0.34),
        "Socket_BladeEdge": (0.46, 0.78, -0.26),
    },
    "ToolFroeWedge": {
        "Socket_Grip_Main": (-0.37, 0.72, -0.10),
        "Socket_StrikeSpine": (0.14, 0.48, -0.10),
        "Socket_RivingEdge": (0.14, 0.25, -0.10),
    },
    "IronHingeHardware": {
        "Socket_HingePinAxis": (-0.30, 0.50, 0.0),
        "Socket_JambMount": (-0.45, 0.50, 0.0),
        "Socket_LeafStrap": (0.16, 0.50, 0.0),
    },
    "LeatherStrapHinge": {
        "Socket_HingePinAxis": (-0.08, 0.50, 0.0),
        "Socket_JambMount": (-0.34, 0.50, 0.0),
        "Socket_LeafStrap": (0.28, 0.50, 0.0),
    },
    "PalletSled": {
        "Socket_TowRing": (0.0, 0.84, 0.49),
        "Socket_PalletDeck": (0.0, 0.56, -0.06),
        "Socket_RearTieDown": (0.0, 0.46, -0.48),
    },
}


def compute_u7_socket_positions(
    asset_id: str,
    required_sockets: list[str],
    tx: float,
    ty: float,
    tz: float,
) -> dict[str, tuple[float, float, float]]:
    """Varligin kanonik metre boyutlarina gore eksiksiz Socket_* koordinatlarini hesaplar."""
    ratio_map = U7_SOCKET_RATIOS.get(asset_id, {})
    sockets: dict[str, tuple[float, float, float]] = {}
    for sock in required_sockets:
        if sock in ratio_map:
            rx, ry, rz = ratio_map[sock]
            sockets[sock] = (rx * tx, ry * ty, rz * tz)
        else:
            sockets[sock] = (0.0, 0.5 * ty, 0.0)
    return sockets


def category_to_u7_folder(category: str) -> str:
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
# BLENDER 4.2 BMESH PRIMITIF YARDIMCILARI (0 UV, %100 COLOR_0, G=0)
# ==============================================================================


def _u7_box(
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

    packed = _pack_rgba(rgba[0], 0, rgba[2], rgba[3])
    ret = bmesh.ops.create_cube(bm, size=1.0)
    verts = ret["verts"]
    sx, sy, sz = size
    for v in verts:
        v.co.x *= sx
        v.co.y *= sy
        v.co.z *= sz

    min_dim = min(sx, sy, sz)
    if bevel_amt > 0.001 and min_dim > 0.003:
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


def _u7_loft(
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
    packed = _pack_rgba(rgba[0], 0, rgba[2], rgba[3])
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


def _u7_spine(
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
    packed = _pack_rgba(rgba[0], 0, rgba[2], rgba[3])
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


def _u7_prism_extrude_z(
    bm: Any,
    layer: Any,
    xy_poly: list[tuple[float, float]],
    z_min: float,
    z_max: float,
    rgba: tuple[int, int, int, int],
) -> None:
    """2B XY cokgen kesitini Z ekseni boyunca ekstrude eder (tek egimli balta agzi, kama vb. icin)."""
    if len(xy_poly) < 3:
        return
    packed = _pack_rgba(rgba[0], 0, rgba[2], rgba[3])
    front_v = [bm.verts.new((x, y, z_max)) for x, y in xy_poly]
    back_v = [bm.verts.new((x, y, z_min)) for x, y in xy_poly]
    n = len(xy_poly)
    try:
        f_front = bm.faces.new(front_v)
        f_front[layer] = packed
    except ValueError:
        pass
    try:
        f_back = bm.faces.new(list(reversed(back_v)))
        f_back[layer] = packed
    except ValueError:
        pass
    for i in range(n):
        ni = (i + 1) % n
        try:
            fs = bm.faces.new((front_v[i], back_v[i], back_v[ni], front_v[ni]))
            fs[layer] = packed
        except ValueError:
            pass


# ==============================================================================
# 11 FAZ U7 HEYKEL FONKSIYONLARI (BIREBIR METRIK OLCEK, 0 UV, COLOR_0)
# ==============================================================================


def _sculpt_brick_mold_1(bm: Any, layer: Any) -> None:
    """1. BrickMold1 (0.40x0.085x0.16m) - Ic acikligi 0.236x0.110x0.075m tekli tugla kalibi (0-Metal)."""
    # Dis AABB: X in [-0.200, +0.200], Y in [0.000, 0.085], Z in [-0.080, +0.080]
    # Ic bosluk: X in [-0.118, +0.118] (0.236m), Z in [-0.055, +0.055] (0.110m), cerceve boyu Y = 0.075m
    for sign_z in (-1.0, 1.0):
        # Uzun yan mese yanaklar (z = +-0.0675, kalinlik 0.025m -> dis +-0.080, ic +-0.055)
        _u7_box(
            bm,
            layer,
            (0.0, 0.0375, sign_z * 0.0675),
            (0.304, 0.075, 0.025),
            (MAT_OAK_WOOD, 0, 178, 244),
            bevel_amt=0.14,
        )
        # Yan zivana cikintilari (through-mortise cheeks)
        for sign_x in (-1.0, 1.0):
            _u7_box(
                bm,
                layer,
                (sign_x * 0.130, 0.0375, sign_z * 0.079),
                (0.018, 0.032, 0.004),
                (MAT_IRONWOOD, 0, 168, 232),
            )

    for sign_x in (-1.0, 1.0):
        # Kisa baslik tahtalari (x = +-0.131, kalinlik 0.026m -> ic +-0.118, dis +-0.144)
        _u7_box(
            bm,
            layer,
            (sign_x * 0.131, 0.0375, 0.0),
            (0.026, 0.075, 0.110),
            (MAT_IRONWOOD, 0, 172, 238),
            bevel_amt=0.12,
        )
        # Ergonomik oyma kulplar (X = +-0.144 .. +-0.200)
        _u7_spine(
            bm,
            layer,
            [
                ((sign_x * 0.142, 0.040, -0.042), 0.013, 0.016),
                ((sign_x * 0.188, 0.044, -0.032), 0.012, 0.015),
                ((sign_x * 0.188, 0.044, 0.032), 0.012, 0.015),
                ((sign_x * 0.142, 0.040, 0.042), 0.013, 0.016),
            ],
            sides=6,
            rgba=(MAT_FORMWORK_BEECH, 0, 192, 248),
        )

    # 4 kosede ustten 1cm tasan sekizgen disbudak kavela pimleri (Y = 0.000 .. 0.085m, 0-metal!)
    for sx in (-0.131, 0.131):
        for sz in (-0.0675, 0.0675):
            _u7_loft(
                bm,
                layer,
                [((sx, 0.000, sz), (0.006, 0.006), 0.0), ((sx, 0.085, sz), (0.005, 0.005), 0.0)],
                sides=6,
                rgba=(MAT_FORMWORK_BEECH, 0, 198, 250),
            )

    # Ic alt kenar ince kumlama izi (kalip yaglama/kumlama halkasi, 0.236x0.110 acikligi korur)
    for sz in (-0.053, 0.053):
        _u7_box(bm, layer, (0.0, 0.004, sz), (0.232, 0.006, 0.004), (MAT_SAND, 0, 140, 175))


def _sculpt_brick_mold_4(bm: Any, layer: Any) -> None:
    """2. BrickMold4 (0.70 x 0.09 x 0.30m) - 4 gozlu (her biri 0.110x0.236x0.075m) bolmeli tugla kalibi."""
    # Dis AABB: X in [-0.350, +0.350] (0.70m), Y in [0.000, 0.090] (0.09m), Z in [-0.150, +0.150] (0.30m)
    # On/arka uzun mese kirisler (Z = +-0.134, kalinlik 0.032m -> ic Z = +-0.118 => 0.236m!)
    for sign_z in (-1.0, 1.0):
        _u7_box(
            bm,
            layer,
            (0.0, 0.0375, sign_z * 0.134),
            (0.556, 0.075, 0.032),
            (MAT_OAK_WOOD, 0, 178, 244),
            bevel_amt=0.14,
        )

    # 2 dis kisa duvar (kalinlik 0.025m: x = +-0.2625 -> ic sinir +-0.250)
    for sign_x in (-1.0, 1.0):
        _u7_box(
            bm,
            layer,
            (sign_x * 0.2625, 0.0375, 0.0),
            (0.025, 0.075, 0.236),
            (MAT_IRONWOOD, 0, 170, 238),
            bevel_amt=0.10,
        )

    # 3 ic ayirici bolme citasi (divider slats, kalinlik 0.020m -> 4 esit 0.110m tugla yuvasi!)
    # Slotlar: [-0.250..-0.140], [-0.120..-0.010], [+0.010..+0.120], [+0.140..+0.250]
    for div_x in (-0.130, 0.0, 0.130):
        _u7_box(
            bm,
            layer,
            (div_x, 0.0375, 0.0),
            (0.020, 0.075, 0.236),
            (MAT_FORMWORK_BEECH, 0, 186, 232),
            bevel_amt=0.10,
        )
        # Bolme zivana kama baslari (on ve arka kiristen cikan)
        for sign_z in (-1.0, 1.0):
            _u7_box(
                bm,
                layer,
                (div_x, 0.038, sign_z * 0.149),
                (0.022, 0.026, 0.005),
                (MAT_IRONWOOD, 0, 166, 234),
            )

    # 4 kose percinli dovme demir L-kusak takviyesi
    for sign_x in (-1.0, 1.0):
        for sign_z in (-1.0, 1.0):
            _u7_box(
                bm,
                layer,
                (sign_x * 0.266, 0.056, sign_z * 0.136),
                (0.032, 0.042, 0.034),
                (MAT_WROUGHT_IRON, 0, 228, 246),
            )

    # Sol ve sag iki-el tasima kulplari (X = +-0.275 .. +-0.350)
    for sign_x in (-1.0, 1.0):
        _u7_spine(
            bm,
            layer,
            [
                ((sign_x * 0.274, 0.044, -0.078), 0.015, 0.016),
                ((sign_x * 0.335, 0.048, -0.062), 0.015, 0.016),
                ((sign_x * 0.335, 0.048, 0.062), 0.015, 0.016),
                ((sign_x * 0.274, 0.044, 0.078), 0.015, 0.016),
            ],
            sides=6,
            rgba=(MAT_FORMWORK_BEECH, 0, 192, 248),
        )

    # Ust kosede capraz duran duz ahsap siyirma citasi (strike stick, Y = 0.075 .. 0.090m)
    _u7_box(
        bm,
        layer,
        (0.11, 0.0825, 0.01),
        (0.028, 0.015, 0.292),
        (MAT_WOOD_PLANK, 0, 196, 252),
        rot_euler=(0.0, 0.28, 0.0),
    )


def _sculpt_curved_tile_mold(bm: Any, layer: Any) -> None:
    """3. CurvedTileMold (0.38 x 0.18 x 0.48m) - Konik kavisli kiremit kemer kalibi + kesme teli yayi."""
    # Alt kizak cercvesi (X in [-0.18, +0.18], Z in [-0.24, +0.24], Y in [0.00, 0.032])
    for sx in (-0.155, 0.155):
        _u7_box(
            bm,
            layer,
            (sx, 0.016, 0.0),
            (0.048, 0.032, 0.480),
            (MAT_IRONWOOD, 0, 170, 236),
            bevel_amt=0.14,
        )
        # Kil kalinlik yan klavuz citalari
        _u7_box(
            bm,
            layer,
            (sx * 0.84, 0.044, 0.0),
            (0.022, 0.026, 0.430),
            (MAT_OAK_WOOD, 0, 180, 242),
        )
    for sz in (-0.21, 0.21):
        _u7_box(
            bm,
            layer,
            (0.0, 0.020, sz),
            (0.280, 0.028, 0.046),
            (MAT_OAK_WOOD, 0, 176, 240),
        )

    # Konik yarim-silindir kiremit sirti (imbrex arch former: Z=-0.19 dar R=0.088 -> Z=+0.19 genis R=0.114)
    arch_segs = 7
    for k in range(arch_segs):
        t0 = k / arch_segs
        t1 = (k + 1) / arch_segs
        tm = 0.5 * (t0 + t1)
        ang = math.pi * (0.10 + 0.80 * tm)
        tilt_z = ang - 0.5 * math.pi
        for z_sec, r_rad, z_len in ((-0.095, 0.094, 0.19), (0.095, 0.110, 0.19)):
            cx = math.cos(ang) * r_rad
            cy = 0.030 + math.sin(ang) * r_rad * 0.92
            mat = MAT_FORMWORK_BEECH if k % 2 == 0 else MAT_WOOD_PLANK
            _u7_box(
                bm,
                layer,
                (cx, cy, z_sec),
                (0.044, 0.018, z_len),
                (mat, 0, 192, 248),
                rot_euler=(0.05, 0.0, tilt_z),
            )

    # On ve arka kemer alin destek takozlari
    for sz, rx in ((-0.192, 0.084), (0.192, 0.100)):
        _u7_loft(
            bm,
            layer,
            [((0.0, 0.032, sz), (rx, 0.014), 0.0), ((0.0, 0.118, sz), (rx * 0.42, 0.014), 0.0)],
            sides=6,
            rgba=(MAT_IRONWOOD, 0, 174, 240),
        )

    # Ustte capraz konumlanmis U-yayli Kesme Teli Kolu (Strike-Wire Cutting Bow, X=-0.19..+0.19, Y->0.18m)
    for sign_x in (-1.0, 1.0):
        _u7_loft(
            bm,
            layer,
            [
                ((sign_x * 0.174, 0.108, -0.055), (0.015, 0.015), 0.0),
                ((sign_x * 0.176, 0.172, -0.055), (0.016, 0.016), 0.0),
            ],
            sides=6,
            rgba=(MAT_IRONWOOD, 0, 184, 248),
        )
        _u7_box(
            bm,
            layer,
            (sign_x * 0.175, 0.138, -0.055),
            (0.030, 0.014, 0.030),
            (MAT_BRONZE, 0, 236, 250),
        )
    # Yay ust gergi kolu ve alttaki gergin celik kesme teli
    _u7_spine(
        bm,
        layer,
        [
            ((-0.175, 0.165, -0.055), 0.008, 0.008),
            ((0.0, 0.180, -0.085), 0.009, 0.009),
            ((0.175, 0.165, -0.055), 0.008, 0.008),
        ],
        sides=5,
        rgba=(MAT_WROUGHT_IRON, 0, 228, 248),
    )
    _u7_spine(
        bm,
        layer,
        [((-0.172, 0.128, -0.055), 0.003, 0.003), ((0.172, 0.128, -0.055), 0.003, 0.003)],
        sides=4,
        rgba=(MAT_STEEL, 0, 252, 255),
    )


def _sculpt_brick_drying_rack(bm: Any, layer: Any) -> None:
    """4. BrickDryingRack (2.20 x 2.15 x 1.15m) - 3 katli izgarali kurutma rafi + sundurmali yagmur catisi."""
    # 4 nem kesici tas kaide + 4 ana kose dikmesi
    for sx in (-0.90, 0.90):
        for sz in (-0.38, 0.38):
            _u7_box(
                bm,
                layer,
                (sx, 0.055, sz),
                (0.18, 0.11, 0.18),
                (MAT_COBBLESTONE, 0, 186, 232),
                bevel_amt=0.15,
            )
            _u7_box(
                bm,
                layer,
                (sx, 0.88, sz),
                (0.10, 1.56, 0.10),
                (MAT_IRONWOOD, 0, 170, 240),
            )
        # Yan capraz payandalar (knee braces)
        for sign_z in (-1.0, 1.0):
            _u7_box(
                bm,
                layer,
                (sx - math.copysign(0.18, sx), 1.50, sign_z * 0.38),
                (0.38, 0.07, 0.07),
                (MAT_OAK_WOOD, 0, 176, 240),
                rot_euler=(0.0, 0.0, math.copysign(0.62, sx)),
            )

    # 3 katli hava akisli izgara kurutma rafi (Y = 0.42, 0.88, 1.34m)
    tier_specs = (
        (0.42, MAT_CLAY, False),  # Alt raf: taze islak yesil kil tuglalar (%22 nem)
        (0.88, MAT_ADOBE_BRICK, False),  # Orta raf: yari kurumus kerpic/yesil tuglalar (%11 nem)
        (1.34, MAT_ROOF_TILE, True),  # Ust raf: kuruyan kavisli kiremitler (%5 nem)
    )
    for ty, prod_mat, is_tile in tier_specs:
        for sx in (-0.90, 0.90):
            _u7_box(bm, layer, (sx, ty, 0.0), (0.09, 0.08, 0.84), (MAT_OAK_WOOD, 0, 174, 234))
        # 4 aralikli boyuna izgara citasi (hava sirkulasyonu bosluklu!)
        for sz in (-0.30, -0.10, 0.10, 0.30):
            _u7_box(
                bm,
                layer,
                (0.0, ty + 0.055, sz),
                (1.94, 0.032, 0.11),
                (MAT_FORMWORK_BEECH, 0, 186, 238),
            )
        # Raf ustunde aralikli hack dizilmis tugla / kiremitler
        for idx, bx in enumerate((-0.68, -0.34, 0.0, 0.34, 0.68)):
            yaw = 0.18 if idx % 2 == 0 else -0.18
            if not is_tile:
                for bz in (-0.17, 0.17):
                    _u7_box(
                        bm,
                        layer,
                        (bx, ty + 0.115, bz),
                        (0.12, 0.082, 0.236),
                        (prod_mat, 0, 172, 236),
                        rot_euler=(0.0, yaw, 0.0),
                    )
            else:
                # Kavisli kiremit cifti (2 egimli fasetle ters V/kemer kesit)
                for side in (-1.0, 1.0):
                    _u7_box(
                        bm,
                        layer,
                        (bx + side * 0.042, ty + 0.115, 0.0),
                        (0.105, 0.022, 0.40),
                        (prod_mat, 0, 184, 244),
                        rot_euler=(0.0, 0.0, -side * 0.46),
                    )

    # Ust yagmur koruyucu genis sacakli besik cati (X = 2.20m, Z = 1.15m, tepe Y = 2.15m)
    for sx in (-0.90, 0.0, 0.90):
        _u7_box(bm, layer, (sx, 1.66, 0.0), (0.09, 0.08, 0.96), (MAT_OAK_WOOD, 0, 176, 240))
        _u7_box(bm, layer, (sx, 1.88, 0.0), (0.09, 0.42, 0.09), (MAT_IRONWOOD, 0, 172, 242))
    _u7_box(bm, layer, (0.0, 2.10, 0.0), (2.20, 0.09, 0.09), (MAT_IRONWOOD, 0, 176, 248))

    # On (+Z) ve Arka (-Z) egimli bindirmeli ahsap zona (shingle) cati panelleri (3 kademeli sira!)
    for sign_z in (-1.0, 1.0):
        pitch = sign_z * 0.54
        for course_idx, (cz_abs, cy, mat) in enumerate(
            ((0.44, 1.73, MAT_TIMBER_SHINGLE), (0.27, 1.86, MAT_WOOD_PLANK), (0.11, 1.99, MAT_TIMBER_SHINGLE))
        ):
            _u7_box(
                bm,
                layer,
                (0.0, cy + course_idx * 0.004, sign_z * cz_abs),
                (2.20, 0.036, 0.25),
                (mat, 0, 182, 246),
                rot_euler=(pitch, 0.0, 0.0),
            )


def _sculpt_carpentry_assembly_bench(bm: Any, layer: Any) -> None:
    """5. CarpentryAssemblyBench (2.20x0.96x1.10m) - Kayin Roubo marangoz tezgahi + mengene + ray."""
    # Dis AABB: X in [-1.10, +1.10] (2.20m), Y in [0.00, 0.96] (0.96m), Z in [-0.55, +0.55] (1.10m)
    # 4 kalin 13x13cm ayak + alt zivanali kayitlar
    for sx in (-0.84, 0.84):
        for sz in (-0.38, 0.34):
            _u7_box(
                bm,
                layer,
                (sx, 0.37, sz),
                (0.13, 0.74, 0.13),
                (MAT_IRONWOOD, 0, 172, 236),
                bevel_amt=0.10,
            )
        _u7_box(bm, layer, (sx, 0.20, -0.02), (0.09, 0.10, 0.78), (MAT_OAK_WOOD, 0, 176, 234))
        # Zivana kama uclari
        for sz in (-0.38, 0.34):
            _u7_box(
                bm,
                layer,
                (sx + math.copysign(0.072, sx), 0.20, sz),
                (0.02, 0.06, 0.06),
                (MAT_FORMWORK_BEECH, 0, 192, 244),
            )

    for sz in (-0.38, 0.34):
        _u7_box(bm, layer, (0.0, 0.20, sz), (1.72, 0.10, 0.08), (MAT_OAK_WOOD, 0, 176, 234))

    # Alt malzeme rafi kalaslari (aralikli 3 kalas)
    for sz in (-0.22, -0.02, 0.18):
        _u7_box(bm, layer, (0.0, 0.265, sz), (1.58, 0.032, 0.16), (MAT_WOOD_PLANK, 0, 178, 228))

    # Sag tarafta 3.2m uzatma kizagi surgu kolu (DOK1 §6.2 & DOK4 §6)
    for sz in (-0.24, 0.20):
        _u7_box(bm, layer, (0.58, 0.69, sz), (0.98, 0.065, 0.065), (MAT_OAK_WOOD, 0, 182, 238))
        _u7_box(bm, layer, (0.98, 0.69, sz), (0.08, 0.085, 0.085), (MAT_WROUGHT_IRON, 0, 228, 244))

    # Kalin lamine Kayin (Beech) Roubo ust tabla (Y = 0.74 .. 0.85m) + arka alet olugu + mese baslik kusaklari
    _u7_box(
        bm,
        layer,
        (0.0, 0.795, 0.09),
        (1.96, 0.11, 0.64),
        (MAT_FORMWORK_BEECH, 0, 194, 250),
        bevel_amt=0.10,
    )
    _u7_box(
        bm,
        layer,
        (0.0, 0.795, -0.39),
        (1.96, 0.11, 0.20),
        (MAT_FORMWORK_BEECH, 0, 190, 248),
        bevel_amt=0.10,
    )
    # Orta cokuk alet kuyusu tabani (tool well)
    _u7_box(bm, layer, (0.0, 0.762, -0.26), (1.94, 0.045, 0.10), (MAT_OAK_WOOD, 0, 168, 212))
    # Sol ve sag zivanali mese tabla basliklari (breadboard ends -> X = +-1.04, toplam X = 2.20m!)
    for sx in (-1.035, 1.035):
        _u7_box(
            bm,
            layer,
            (sx, 0.795, -0.04),
            (0.13, 0.112, 0.92),
            (MAT_OAK_WOOD, 0, 182, 248),
            bevel_amt=0.12,
        )

    # On Sol Bacak Mengenesi (Leg Vise: Z -> +0.55m!) + Celik Mil + Cevirme Kolu
    _u7_box(
        bm,
        layer,
        (-0.84, 0.54, 0.46),
        (0.20, 0.62, 0.08),
        (MAT_FORMWORK_BEECH, 0, 196, 250),
        bevel_amt=0.14,
    )
    _u7_spine(
        bm,
        layer,
        [((-0.84, 0.66, 0.34), 0.026, 0.026), ((-0.84, 0.66, 0.535), 0.026, 0.026)],
        sides=8,
        rgba=(MAT_STEEL, 0, 242, 252),
    )
    _u7_spine(
        bm,
        layer,
        [((-0.84, 0.52, 0.535), 0.014, 0.014), ((-0.84, 0.80, 0.535), 0.014, 0.014)],
        sides=6,
        rgba=(MAT_STEEL, 0, 248, 254),
    )

    # Tabla ustunde 4 kare takoz (Bench Dog Pegs) + 1 dovme demir Holdfast + calisilan kalas
    for dx in (-0.64, -0.18, 0.28, 0.74):
        _u7_box(bm, layer, (dx, 0.872, 0.32), (0.046, 0.048, 0.046), (MAT_IRONWOOD, 0, 186, 250))
    _u7_box(bm, layer, (0.08, 0.872, 0.08), (0.76, 0.036, 0.24), (MAT_WOOD_PLANK, 0, 188, 250))
    _u7_spine(
        bm,
        layer,
        [
            ((0.24, 0.84, -0.06), 0.018, 0.018),
            ((0.24, 0.945, -0.04), 0.018, 0.018),
            ((0.16, 0.905, 0.08), 0.020, 0.014),
        ],
        sides=6,
        rgba=(MAT_WROUGHT_IRON, 0, 234, 250),
    )

    # Arka Yukseltilmis Alet Rayi (Tool Rail: Z=-0.55..-0.45, Y=0.85..0.96m) + Gonye & keski
    for rx in (-0.92, 0.0, 0.92):
        _u7_box(bm, layer, (rx, 0.89, -0.49), (0.06, 0.11, 0.06), (MAT_IRONWOOD, 0, 178, 246))
    _u7_box(bm, layer, (0.0, 0.935, -0.51), (2.06, 0.05, 0.08), (MAT_OAK_WOOD, 0, 186, 250))
    # Rayda asili celik gonye ve tokmak
    _u7_box(bm, layer, (-0.46, 0.90, -0.54), (0.18, 0.035, 0.02), (MAT_IRONWOOD, 0, 185, 248))
    _u7_box(bm, layer, (-0.38, 0.79, -0.54), (0.04, 0.24, 0.012), (MAT_STEEL, 0, 246, 252))
    _u7_box(bm, layer, (0.44, 0.89, -0.535), (0.032, 0.14, 0.022), (MAT_STEEL, 0, 244, 252))


def _sculpt_blacksmith_welding_bench(bm: Any, layer: Any) -> None:
    """6. BlacksmithWeldingBench (1.90x0.98x1.05m) - Demir/bazalt kaynak tablasi + kalip + su olugu."""
    # Dis AABB: X in [-0.95, +0.95] (1.90m), Y in [0.00, 0.98] (0.98m), Z in [-0.525, +0.525] (1.05m)
    # 2 agir bazalt tas ayak + alt percinli demir kusak kirisi
    for px in (-0.64, 0.34):
        _u7_box(
            bm,
            layer,
            (px, 0.06, 0.0),
            (0.36, 0.12, 0.96),
            (MAT_COBBLESTONE, 0, 182, 232),
            bevel_amt=0.15,
        )
        _u7_box(
            bm,
            layer,
            (px, 0.41, 0.0),
            (0.28, 0.60, 0.84),
            (MAT_BASALT, 0, 192, 238),
            bevel_amt=0.12,
        )
        # Kose percinli demir dikme korniyerleri
        for sz in (-0.43, 0.43):
            _u7_box(bm, layer, (px, 0.42, sz), (0.31, 0.58, 0.06), (MAT_WROUGHT_IRON, 0, 226, 244))

    _u7_box(bm, layer, (-0.15, 0.28, 0.0), (0.86, 0.12, 0.14), (MAT_WROUGHT_IRON, 0, 224, 236))

    # Oluklu dokme demir / celik Platen Kaynak Tablasi (X = -0.86 .. +0.56, Y = 0.71 .. 0.82m)
    _u7_box(bm, layer, (-0.15, 0.74, 0.0), (1.42, 0.06, 0.98), (MAT_WROUGHT_IRON, 0, 228, 244))
    # 3 aralikli dokme demir platen blogu (gercek sikistirma yariklari!)
    for sz in (-0.33, 0.0, 0.33):
        _u7_box(
            bm,
            layer,
            (-0.15, 0.795, sz),
            (1.38, 0.06, 0.26),
            (MAT_IRON_CAST, 0, 218, 248),
            bevel_amt=0.14,
        )

    # Sol ucta (-X) entegre dovme celik yan ors / swage boynuzu (X = -0.95 .. -0.82)
    _u7_loft(
        bm,
        layer,
        [
            ((-0.82, 0.78, 0.0), (0.06, 0.16), 0.0),
            ((-0.95, 0.80, 0.0), (0.02, 0.04), 0.0),
        ],
        sides=6,
        rgba=(MAT_DAMASCUS_STEEL, 0, 248, 252),
    )

    # Ustte Kaynak Sabitleme Mengene Kalibi (Clamp Jig: Y = 0.82 .. 0.98m) + Kaynatilan Levhalar
    _u7_box(bm, layer, (-0.32, 0.84, 0.02), (0.42, 0.035, 0.36), (MAT_STEEL, 0, 238, 250))
    _u7_box(bm, layer, (0.08, 0.84, 0.02), (0.36, 0.035, 0.36), (MAT_STEEL, 0, 238, 250))
    # Sicak dovme kaynak dikisi (bakir/terakota sicak kaynak izi, G=0 kurali korunarak!)
    _u7_box(bm, layer, (-0.11, 0.852, 0.02), (0.055, 0.024, 0.37), (MAT_COPPER, 0, 246, 254))

    # Kemerli C-kopru sikistirma kalibi + dikey vida + T-kol (Y -> 0.98m)
    for sz in (-0.24, 0.28):
        _u7_box(bm, layer, (-0.11, 0.88, sz), (0.10, 0.13, 0.07), (MAT_WROUGHT_IRON, 0, 232, 248))
    _u7_box(
        bm,
        layer,
        (-0.11, 0.935, 0.02),
        (0.11, 0.055, 0.58),
        (MAT_WROUGHT_IRON, 0, 236, 250),
        bevel_amt=0.16,
    )
    _u7_loft(
        bm,
        layer,
        [((-0.11, 0.85, 0.02), (0.024, 0.024), 0.0), ((-0.11, 0.98, 0.02), (0.024, 0.024), 0.0)],
        sides=6,
        rgba=(MAT_STEEL, 0, 248, 254),
    )
    _u7_spine(
        bm,
        layer,
        [((-0.24, 0.968, 0.02), 0.012, 0.012), ((0.02, 0.968, 0.02), 0.012, 0.012)],
        sides=6,
        rgba=(MAT_STEEL, 0, 250, 255),
    )

    # Sag ucta (+X = +0.56 .. +0.95m) percinli Su Verme Olugu (Quench Lip Trough) + icerlek su yuzeyi
    _u7_box(bm, layer, (0.755, 0.62, 0.0), (0.39, 0.05, 0.88), (MAT_WROUGHT_IRON, 0, 224, 238))
    for sz in (-0.415, 0.415):
        _u7_box(bm, layer, (0.755, 0.72, sz), (0.39, 0.18, 0.05), (MAT_WROUGHT_IRON, 0, 228, 244))
    _u7_box(
        bm,
        layer,
        (0.925, 0.73, 0.0),
        (0.05, 0.20, 0.88),
        (MAT_WROUGHT_IRON, 0, 232, 246),
        rot_euler=(0.0, 0.0, -0.14),
    )
    # Su yuzeyi duvarlardan net 4cm iceride (sifir derinlik tasmasi!)
    _u7_box(bm, layer, (0.74, 0.75, 0.0), (0.27, 0.04, 0.72), (MAT_WATER, 0, 240, 250))

    # On kenar demir masa askisi + demirci masasi (Z = +0.525m)
    _u7_spine(
        bm,
        layer,
        [((-0.68, 0.75, 0.515), 0.012, 0.012), ((0.18, 0.75, 0.515), 0.012, 0.012)],
        sides=6,
        rgba=(MAT_STEEL, 0, 236, 248),
    )
    for tx in (-0.44, -0.40):
        _u7_box(bm, layer, (tx, 0.63, 0.518), (0.018, 0.28, 0.016), (MAT_WROUGHT_IRON, 0, 232, 246))


def _sculpt_tool_broadaxe(bm: Any, layer: Any) -> None:
    """7. ToolBroadaxe (0.34 x 0.78 x 0.14m) - Parmak payli egri sapli, tek yuzu duz yontma genis baltasi."""
    # Dis AABB: X in [-0.17, +0.17] (0.34m), Y in [0.00, 0.78] (0.78m), Z in [-0.07, +0.07] (0.14m)
    # Yana (+Z) bukulmus (offset/cranked) disbudak sap: kütük yuzeyine (-Z) parmak carpmamasi icin!
    _u7_spine(
        bm,
        layer,
        [
            ((-0.075, 0.00, 0.048), 0.026, 0.020),
            ((-0.075, 0.08, 0.046), 0.019, 0.016),
            ((-0.075, 0.28, 0.042), 0.020, 0.017),
            ((-0.075, 0.44, 0.012), 0.021, 0.018),
            ((-0.075, 0.58, -0.024), 0.024, 0.020),
            ((-0.075, 0.75, -0.026), 0.026, 0.021),
        ],
        sides=8,
        rgba=(MAT_OAK_WOOD, 0, 178, 244),
    )
    # Deri tutamak sargisi + ust kama
    _u7_spine(
        bm,
        layer,
        [((-0.075, 0.12, 0.045), 0.023, 0.020), ((-0.075, 0.27, 0.042), 0.023, 0.020)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 148, 238),
        cap_start=False,
        cap_end=False,
    )
    _u7_box(bm, layer, (-0.075, 0.758, -0.026), (0.014, 0.016, 0.034), (MAT_FORMWORK_BEECH, 0, 198, 250))

    # Dovme demir kovan + arka kare dipcik (Poll: X = -0.17 .. -0.02, Z = -0.068 .. +0.018)
    _u7_box(
        bm,
        layer,
        (-0.095, 0.62, -0.026),
        (0.15, 0.12, 0.086),
        (MAT_WROUGHT_IRON, 0, 228, 246),
        bevel_amt=0.16,
    )

    # Tek yuzu tam duz (-Z = -0.066 plumb), diger yuzu (+Z) pahli genis sakalli (bearded) balta govdesi!
    blade_poly = [
        (-0.03, 0.56),
        (0.09, 0.45),
        (0.135, 0.44),
        (0.140, 0.78),
        (0.08, 0.76),
        (-0.03, 0.68),
    ]
    _u7_prism_extrude_z(bm, layer, blade_poly, -0.066, -0.024, (MAT_STEEL, 0, 238, 250))

    # Tek tarafli keskin agiz pahi (Single-Bevel Chisel Edge: X = +0.125 .. +0.170, Y = 0.43 .. 0.78m)
    bevel_edge_poly = [
        (0.125, 0.44),
        (0.170, 0.43),
        (0.170, 0.78),
        (0.125, 0.78),
    ]
    _u7_prism_extrude_z(bm, layer, bevel_edge_poly, -0.066, -0.052, (MAT_DAMASCUS_STEEL, 0, 254, 255))


def _sculpt_tool_froe_wedge(bm: Any, layer: Any) -> None:
    """8. ToolFroeWedge (0.42x0.48x0.14m) - Dik sapli L-bicakli yarma froe + cemberli ahsap kama."""
    # Dis AABB: X in [-0.21, +0.21] (0.42m), Y in [0.00, 0.48] (0.48m), Z in [-0.07, +0.07] (0.14m)
    # 1. Dik ahsap Froe sapi (X = -0.155, Y = 0.00 .. 0.48m, Z = -0.022)
    _u7_loft(
        bm,
        layer,
        [
            ((-0.155, 0.00, -0.022), (0.022, 0.022), 0.0),
            ((-0.155, 0.16, -0.022), (0.025, 0.025), 0.0),
            ((-0.155, 0.34, -0.022), (0.022, 0.022), 0.0),
            ((-0.155, 0.48, -0.022), (0.028, 0.028), 0.0),
        ],
        sides=8,
        rgba=(MAT_OAK_WOOD, 0, 178, 244),
    )
    _u7_loft(
        bm,
        layer,
        [((-0.155, 0.27, -0.022), (0.026, 0.026), 0.0), ((-0.155, 0.41, -0.022), (0.026, 0.026), 0.0)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 148, 238),
        cap_bottom=False,
        cap_top=False,
    )

    # 2. Kivrilmis dovme demir Froe goz halkasi (Rolled Eye: X = -0.21 .. -0.11, Y = 0.13 .. 0.23m)
    _u7_loft(
        bm,
        layer,
        [((-0.158, 0.125, -0.022), (0.050, 0.046), 0.0), ((-0.158, 0.230, -0.022), (0.050, 0.046), 0.0)],
        sides=8,
        rgba=(MAT_WROUGHT_IRON, 0, 228, 246),
    )

    # 3. Sapa 90 derece dik yatay L-yarma namlusu (kalin tokmak vurma sirti + alt keskin kama agzi)
    _u7_box(
        bm,
        layer,
        (0.045, 0.205, -0.022),
        (0.33, 0.046, 0.026),
        (MAT_WROUGHT_IRON, 0, 232, 248),
        bevel_amt=0.14,
    )
    froe_edge = [
        (-0.115, 0.185),
        (-0.115, 0.125),
        (0.195, 0.125),
        (0.210, 0.155),
        (0.210, 0.185),
    ]
    _u7_prism_extrude_z(bm, layer, froe_edge, -0.028, -0.016, (MAT_DAMASCUS_STEEL, 0, 250, 254))

    # 4. Esli Demir Cemberli Demiragaci Yarma Kamasi (Hardwood Splitting Glut / Mallet Wedge: Z = +0.035)
    wedge_poly = [
        (-0.045, 0.00),
        (0.025, 0.00),
        (0.065, 0.25),
        (-0.065, 0.25),
    ]
    _u7_prism_extrude_z(bm, layer, wedge_poly, 0.005, 0.070, (MAT_IRONWOOD, 0, 182, 244))
    # Kama tepe darbe cemberi (celik bilezik) + deri bag kayisi
    _u7_box(
        bm,
        layer,
        (0.0, 0.238, 0.0375),
        (0.136, 0.026, 0.070),
        (MAT_STEEL, 0, 242, 252),
        bevel_amt=0.16,
    )
    _u7_box(bm, layer, (-0.08, 0.20, 0.008), (0.12, 0.018, 0.046), (MAT_LEATHER, 0, 150, 236))


def _sculpt_iron_hinge_hardware(bm: Any, layer: Any) -> None:
    """9. IronHingeHardware (0.52x0.16x0.09m) - Pim yatakli, delikli ve mizrak uclu dovme mentese."""
    # Dis AABB: X in [-0.26, +0.26] (0.52m), Y in [0.00, 0.16] (0.16m), Z in [-0.045, +0.045] (0.09m)
    # 1. Sol sove baglanti plakasi (Jamb Pintle Bracket: X = -0.26 .. -0.175)
    _u7_box(
        bm,
        layer,
        (-0.218, 0.078, -0.012),
        (0.084, 0.140, 0.024),
        (MAT_WROUGHT_IRON, 0, 226, 244),
        bevel_amt=0.14,
    )
    # Sove plakasi uzerinde 2 kare gomme civata yuvasi
    for py in (0.036, 0.120):
        _u7_box(bm, layer, (-0.222, py, 0.004), (0.026, 0.026, 0.012), (MAT_COAL, 0, 180, 145))

    # L-yatak kolu + dikey celik mentese pimi (Pintle Pin: X = -0.155, Y = 0.00 .. 0.16m)
    _u7_box(bm, layer, (-0.175, 0.018, 0.008), (0.056, 0.032, 0.052), (MAT_WROUGHT_IRON, 0, 228, 242))
    _u7_loft(
        bm,
        layer,
        [((-0.155, 0.00, 0.012), (0.018, 0.018), 0.0), ((-0.155, 0.160, 0.012), (0.018, 0.018), 0.0)],
        sides=8,
        rgba=(MAT_STEEL, 0, 248, 254),
    )
    _u7_loft(
        bm,
        layer,
        [((-0.155, 0.146, 0.012), (0.026, 0.026), 0.0), ((-0.155, 0.158, 0.012), (0.024, 0.024), 0.0)],
        sides=8,
        rgba=(MAT_BRONZE, 0, 240, 252),
    )

    # 3 bogumlu mentese kovan yatagi (3-knuckle barrel)
    for ky, mat in ((0.044, MAT_WROUGHT_IRON), (0.084, MAT_STEEL), (0.124, MAT_WROUGHT_IRON)):
        _u7_loft(
            bm,
            layer,
            [
                ((-0.155, ky - 0.017, 0.012), (0.033, 0.033), 0.0),
                ((-0.155, ky + 0.017, 0.012), (0.033, 0.033), 0.0),
            ],
            sides=8,
            rgba=(mat, 0, 236, 248),
        )

    # Uzun daralan dovme demir yaprak kol (Tapered Strap Leaf: X = -0.135 .. +0.185)
    _u7_box(
        bm,
        layer,
        (-0.045, 0.082, 0.004),
        (0.18, 0.084, 0.024),
        (MAT_WROUGHT_IRON, 0, 232, 248),
        bevel_amt=0.14,
    )
    _u7_box(
        bm,
        layer,
        (0.115, 0.082, 0.004),
        (0.15, 0.066, 0.022),
        (MAT_WROUGHT_IRON, 0, 235, 248),
        bevel_amt=0.14,
    )

    # Mizrak / Zambak dovme uc (Spearhead Finial: X = +0.185 .. +0.260)
    finial_poly = [
        (0.182, 0.056),
        (0.212, 0.036),
        (0.260, 0.082),
        (0.212, 0.128),
        (0.182, 0.108),
    ]
    _u7_prism_extrude_z(bm, layer, finial_poly, -0.006, 0.014, (MAT_DAMASCUS_STEEL, 0, 248, 252))

    # 4 adet havsali kare civata deligi halkasi + koyu delik boslugu (Bolt Holes)
    for hx in (-0.095, -0.015, 0.070, 0.150):
        _u7_loft(
            bm,
            layer,
            [
                ((hx, 0.082, -0.012), (0.018, 0.018), 0.5 * math.pi),
                ((hx, 0.082, 0.022), (0.018, 0.018), 0.5 * math.pi),
            ],
            sides=6,
            rgba=(MAT_STEEL, 0, 242, 250),
        )
        _u7_box(bm, layer, (hx, 0.082, 0.005), (0.016, 0.016, 0.038), (MAT_COAL, 0, 140, 130))


def _sculpt_leather_strap_hinge(bm: Any, layer: Any) -> None:
    """10. LeatherStrapHinge (0.38x0.15x0.08m) - 0-Metal dikisli ham deri mentese + ahsap kavela."""
    # Dis AABB: X in [-0.19, +0.19] (0.38m), Y in [0.00, 0.15] (0.15m), Z in [-0.04, +0.04] (0.08m)
    # 1. Merkez dikey demiragaci mentese mili (Hardwood Pivot Dowel: X = -0.03, Y = 0.00 .. 0.15m)
    _u7_loft(
        bm,
        layer,
        [((-0.030, 0.00, 0.0), (0.018, 0.018), 0.0), ((-0.030, 0.150, 0.0), (0.018, 0.018), 0.0)],
        sides=8,
        rgba=(MAT_IRONWOOD, 0, 178, 244),
    )
    # Alt ve ust ahsap kama pimleri (cotter pins)
    for cy in (0.014, 0.136):
        _u7_box(bm, layer, (-0.030, cy, 0.0), (0.012, 0.010, 0.052), (MAT_FORMWORK_BEECH, 0, 195, 250))

    # 2. Mil etrafina katlanmis kalin ham deri bogum + capraz sinir/kiris sargisi
    _u7_loft(
        bm,
        layer,
        [((-0.030, 0.026, 0.0), (0.032, 0.030), 0.0), ((-0.030, 0.124, 0.0), (0.032, 0.030), 0.0)],
        sides=8,
        rgba=(MAT_LEATHER, 0, 152, 240),
    )
    for ly in (0.044, 0.106):
        _u7_loft(
            bm,
            layer,
            [
                ((-0.030, ly - 0.007, 0.0), (0.035, 0.033), 0.0),
                ((-0.030, ly + 0.007, 0.0), (0.035, 0.033), 0.0),
            ],
            sides=8,
            rgba=(MAT_RAWHIDE_CORD, 0, 168, 246),
        )

    # 3. Sol sove deri kanadi (-X) ve sag daralan kapi deri kayisi (+X)
    _u7_box(
        bm,
        layer,
        (-0.118, 0.075, 0.0),
        (0.144, 0.092, 0.024),
        (MAT_LEATHER, 0, 154, 242),
        bevel_amt=0.18,
    )
    _u7_box(
        bm,
        layer,
        (0.082, 0.075, 0.0),
        (0.192, 0.084, 0.024),
        (MAT_LEATHER, 0, 156, 244),
        bevel_amt=0.18,
    )
    # Yuvarlatilmis deri kayis ucu (+X -> +0.19m)
    tip_poly = [
        (0.165, 0.036),
        (0.190, 0.056),
        (0.190, 0.094),
        (0.165, 0.114),
    ]
    _u7_prism_extrude_z(bm, layer, tip_poly, -0.011, 0.011, (MAT_LEATHER, 0, 158, 244))

    # 4. Belirgin el dikisi sinir iplikleri (Saddle-Stitching: MAT_BONE_SINEW)
    for sx in (-0.165, -0.115, -0.075, 0.020, 0.065, 0.110, 0.155):
        for sy in (0.042, 0.108):
            _u7_box(bm, layer, (sx, sy, 0.0), (0.022, 0.007, 0.028), (MAT_BONE_SINEW, 0, 205, 252))

    # 5. 4 adet sekizgen konik ahsap kavela pimi + mese rondela (Wooden Dowel Pegs: Z = -0.04 .. +0.04m)
    for px in (-0.145, -0.092, 0.048, 0.126):
        _u7_box(bm, layer, (px, 0.075, 0.0), (0.032, 0.032, 0.030), (MAT_OAK_WOOD, 0, 182, 246))
        _u7_spine(
            bm,
            layer,
            [((px, 0.075, -0.040), 0.010, 0.010), ((px, 0.075, 0.040), 0.013, 0.013)],
            sides=6,
            rgba=(MAT_FORMWORK_BEECH, 0, 198, 252),
        )


def _sculpt_pallet_sled(bm: Any, layer: Any) -> None:
    """11. PalletSled (1.36x0.38x1.95m) - Dolu palet tasimak icin celik tabanli ahsap kizak + halka."""
    # Dis AABB: X in [-0.68, +0.68] (1.36m), Y in [0.00, 0.38] (0.38m), Z in [-0.975, +0.975] (1.95m)
    # 1. Iki kalin demiragaci kizak tabani + on yukari kavisli burun (Curved Skids + Steel Wear Shoes)
    for sx in (-0.54, 0.54):
        # Duz alt kizak govdesi (Z = -0.94 .. +0.52)
        _u7_box(
            bm,
            layer,
            (sx, 0.085, -0.21),
            (0.14, 0.13, 1.46),
            (MAT_IRONWOOD, 0, 174, 240),
            bevel_amt=0.12,
        )
        # Alt boyuna celik kayma pabucu (Steel Runner Shoe: Y = 0.00 .. 0.022m)
        _u7_box(bm, layer, (sx, 0.011, -0.21), (0.12, 0.022, 1.48), (MAT_STEEL, 0, 238, 246))
        # On yukari kavisli burun (Prow Nose: Z = +0.46 .. +0.86, Y -> 0.34m)
        _u7_box(
            bm,
            layer,
            (sx, 0.185, 0.65),
            (0.14, 0.12, 0.44),
            (MAT_IRONWOOD, 0, 178, 244),
            bevel_amt=0.12,
            rot_euler=(-0.52, 0.0, 0.0),
        )
        _u7_box(
            bm,
            layer,
            (sx, 0.115, 0.67),
            (0.12, 0.022, 0.44),
            (MAT_STEEL, 0, 242, 248),
            rot_euler=(-0.52, 0.0, 0.0),
        )

    # 2. 4 adet kertikli enine mese travers (Cross-Bunks: X = -0.68 .. +0.68m)
    for bz in (-0.78, -0.32, 0.14, 0.54):
        _u7_box(
            bm,
            layer,
            (0.0, 0.175, bz),
            (1.36, 0.075, 0.12),
            (MAT_OAK_WOOD, 0, 180, 244),
            bevel_amt=0.12,
        )

    # 3. 5 adet aralikli boyuna yuk platformu kalasi (Deck Planks: Y = 0.21 .. 0.25m)
    for px in (-0.48, -0.24, 0.0, 0.24, 0.48):
        _u7_box(
            bm,
            layer,
            (px, 0.23, -0.14),
            (0.18, 0.04, 1.44),
            (MAT_WOOD_PLANK, 0, 184, 246),
        )

    # 4. 4 kosede pahli palet kilit takozlari + demir kose kusaklari (Pallet-Stop Chocks)
    for sx in (-0.61, 0.61):
        for sz in (-0.82, 0.54):
            _u7_box(
                bm,
                layer,
                (sx, 0.285, sz),
                (0.11, 0.09, 0.11),
                (MAT_IRONWOOD, 0, 176, 246),
                bevel_amt=0.16,
            )
            _u7_box(bm, layer, (sx, 0.24, sz), (0.13, 0.05, 0.13), (MAT_WROUGHT_IRON, 0, 230, 248))

    # 5. On Burun Traversi + Dovme Ceki Catali + Sekizgen Demir Ceki Halkasi (Z->+0.975, Y->0.38m)
    _u7_box(
        bm,
        layer,
        (0.0, 0.285, 0.79),
        (1.24, 0.09, 0.11),
        (MAT_OAK_WOOD, 0, 182, 248),
        bevel_amt=0.14,
    )
    _u7_box(bm, layer, (0.0, 0.305, 0.835), (0.26, 0.11, 0.11), (MAT_WROUGHT_IRON, 0, 234, 250))

    # Sekizgen kapali demir ceki halkasi (XZ/XY egimli aci: TOP, FRONT, SIDE ve ISO'da net gorunur)
    ring_pts = []
    segs = 8
    for i in range(segs + 1):
        ang = (2.0 * math.pi * i) / segs
        rx = math.sin(ang) * 0.095
        c_ang = math.cos(ang)
        ry = 0.328 + c_ang * 0.036
        rz = 0.905 + c_ang * 0.068
        ring_pts.append(((rx, ry, rz), 0.018, 0.018))
    _u7_spine(bm, layer, ring_pts, sides=6, rgba=(MAT_STEEL, 0, 248, 254), cap_start=False, cap_end=False)

    # Arka baglama halkalari (Z = -0.975)
    for sx in (-0.54, 0.54):
        _u7_box(bm, layer, (sx, 0.095, -0.955), (0.06, 0.06, 0.04), (MAT_WROUGHT_IRON, 0, 232, 246))


U7_SCULPT_DISPATCH: dict[str, Any] = {
    "BrickMold1": _sculpt_brick_mold_1,
    "BrickMold4": _sculpt_brick_mold_4,
    "CurvedTileMold": _sculpt_curved_tile_mold,
    "BrickDryingRack": _sculpt_brick_drying_rack,
    "CarpentryAssemblyBench": _sculpt_carpentry_assembly_bench,
    "BlacksmithWeldingBench": _sculpt_blacksmith_welding_bench,
    "ToolBroadaxe": _sculpt_tool_broadaxe,
    "ToolFroeWedge": _sculpt_tool_froe_wedge,
    "IronHingeHardware": _sculpt_iron_hinge_hardware,
    "LeatherStrapHinge": _sculpt_leather_strap_hinge,
    "PalletSled": _sculpt_pallet_sled,
}


def is_u7_asset(asset_id: str) -> bool:
    """Verilen assetId Faz U7 11-varlik tablosunda yer aliyorsa True dondurur."""
    return asset_id in U7_SCULPT_DISPATCH


def sculpt_u7_asset_bmesh(bm: Any, layer: Any, asset_id: str) -> bool:
    """bpy_sculpt_worker veya dogrudan Blender calistirmasi icin U7 bmesh heykelini uretir."""
    fn = U7_SCULPT_DISPATCH.get(asset_id)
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
        "asset": {"version": "2.0", "generator": "Stratocraft-Blender42-FazU7-Factory"},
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


def _build_all_u7_inside_blender() -> list[dict[str, Any]]:
    """Headless Blender 4.2 sureci icinde 11 Faz U7 modelini uretir."""
    import bmesh  # type: ignore[import-not-found]
    import bpy  # type: ignore[import-not-found]

    manifest_path = FACTORY_DIR / "Stratocraft_Asset_Manifest.json"
    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    u7_entries = [item for item in manifest_data["assets"] if item["assetId"] in U7_SCULPT_DISPATCH]

    built: list[dict[str, Any]] = []
    for raw in u7_entries:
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
        sculpt_u7_asset_bmesh(bm, layer, asset_id)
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
            dec = obj.modifiers.new(name="SC_U7BudgetDecimate", type="DECIMATE")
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

        hx_half = max(0.5 * tx, 1e-4)
        hz_half = max(0.5 * tz, 1e-4)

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
                r, _g, b, a = _unpack_rgba(packed)
            else:
                r, b, a = default_mat, 185, 242
            if r == 0:
                r = default_mat

            # Geometrik Cavity + Yukseklik + Yarimkure Vertex AO Firinlamasi (G=0 kesin!)
            cx_f = (p0[0] + p1[0] + p2[0]) / 3.0
            cy_f = (p0[1] + p1[1] + p2[1]) / 3.0
            cz_f = (p0[2] + p1[2] + p2[2]) / 3.0
            avg_y01 = max(0.0, min(1.0, cy_f / max(ty, 1e-4)))
            radial_exposure = max(abs(cx_f) / hx_half, abs(cz_f) / hz_half)
            cavity_factor = 0.84 + 0.16 * min(1.0, radial_exposure)
            sky_hemi = 0.88 + 0.12 * float(fn.y)
            ao_geom = int(round((172.0 + avg_y01 * 72.0) * cavity_factor * sky_hemi))

            facet_jitter = ((f_idx * 43) % 25) - 12
            b_final = max(20, min(255, b + facet_jitter))
            a_final = max(115, min(255, min(a, ao_geom)))
            col_tup = (r, 0, b_final, a_final)

            base_i = len(positions)
            positions.extend((p0, p1, p2))
            normals.extend((n_tup, n_tup, n_tup))
            colors.extend((col_tup, col_tup, col_tup))
            indices.extend((base_i, base_i + 1, base_i + 2))

        bm_out.free()
        sockets = compute_u7_socket_positions(asset_id, req_sockets, tx, ty, tz)
        sub_folder = category_to_u7_folder(category)
        out_glb = REPO_ROOT / "Assets" / "Art" / "Generated" / sub_folder / f"{asset_id}.glb"
        _write_glb_binary_color32(out_glb, asset_id, positions, normals, colors, indices, sockets)
        tris = len(indices) // 3
        print(f"[FazU7-Blender42] Built {asset_id} -> {sub_folder}/{asset_id}.glb ({tris}/{poly_budget} tri)")
        built.append({"asset_id": asset_id, "path": str(out_glb), "triangles": tris})

    return built


def build_u7_python_fallback_glb(spec: Any, out_glb_path: Path) -> Path:
    """Blender bulunmayan CI ortamlarinda ManifestEntry icin Color32 (G=0) soketli yedek GLB uretir."""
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
        (hx, ty * 0.28, hz),
        (accent_mat, 0, 185, 224),
        profile="sculpted",
    )
    _append_box_part(
        positions,
        normals,
        colors,
        indices,
        (-hx * 0.78, ty * 0.24, -hz * 0.78),
        (hx * 0.78, ty * 0.78, hz * 0.78),
        (mat_id, 0, 210, 240),
        profile="sculpted",
    )
    _append_box_part(
        positions,
        normals,
        colors,
        indices,
        (-hx * 0.94, ty * 0.74, -hz * 0.94),
        (hx * 0.94, ty, hz * 0.94),
        (mat_id, 0, 234, 250),
        profile="crystal",
    )

    sockets = compute_u7_socket_positions(spec.asset_id, spec.required_sockets, tx, ty, tz)
    return write_color32_glb(
        out_glb_path=out_glb_path,
        mesh_name=spec.asset_id,
        positions=np.array(positions, dtype=np.float32),
        normals=np.array(normals, dtype=np.float32),
        colors_rgba_u8=np.array(colors, dtype=np.uint8),
        indices_u16=np.array(indices, dtype=np.uint16),
        sockets=sockets,
    )


def run_u7_generate_validate_and_render_sheets() -> int:
    """Headless Blender 4.2 baslatir, 11 U7 GLB dogrular ve BuildLogs/Previews PNG uretir."""
    import subprocess

    import pygltflib

    from asset_validator import validate_glb_asset
    from contact_sheet_renderer import render_4angle_contact_sheet
    from generators.base_generator import ManifestEntry
    from generators.blender.blender_runner import resolve_blender_executable

    blender_exe = resolve_blender_executable()
    if blender_exe is None:
        print("[FazU7 HATA] Headless Blender 4.2 bulunamadi!", file=sys.stderr)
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
        print(f"[FazU7 Blender HATA] code={proc.returncode}\n{proc.stderr}", file=sys.stderr)
        return 1

    manifest_path = FACTORY_DIR / "Stratocraft_Asset_Manifest.json"
    manifest_data = json.loads(manifest_path.read_text(encoding="utf-8"))
    entries = [
        ManifestEntry.from_dict(raw)
        for raw in manifest_data["assets"]
        if raw["assetId"] in U7_SCULPT_DISPATCH
    ]

    previews_dir = REPO_ROOT / "BuildLogs" / "Previews"
    previews_dir.mkdir(parents=True, exist_ok=True)

    pass_count = 0
    embedded_tex_count = 0
    for entry in entries:
        sub_folder = category_to_u7_folder(entry.category)
        glb_path = REPO_ROOT / "Assets" / "Art" / "Generated" / sub_folder / f"{entry.asset_id}.glb"
        sheet_path = previews_dir / f"{entry.asset_id}_contact_sheet.png"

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
                f"[PASS] {entry.asset_id:24s} | {res.triangle_count:3d}/{entry.poly_budget_lod0:3d} tri | "
                f"Mats={res.detected_material_ids} | {rel_glb} | {rel_png}"
            )
        else:
            print(f"[FAIL] {entry.asset_id}: errors={res.errors}, embedded_tex={tex_n}", file=sys.stderr)

    tex_dir = REPO_ROOT / "Assets" / "Art" / "Generated" / "Textures"
    total_tex_mb = sum(
        p.stat().st_size
        for p in tex_dir.glob("*")
        if p.is_file() and not p.name.endswith(".meta") and not p.name.endswith(".asset")
    ) / (1024.0 * 1024.0)
    print(
        f"\n[FazU7 OZET] Dogrulanan={pass_count}/{len(entries)} PASS | "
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
        _build_all_u7_inside_blender()
        return 0
    return run_u7_generate_validate_and_render_sheets()


if __name__ == "__main__":
    raise SystemExit(main())
