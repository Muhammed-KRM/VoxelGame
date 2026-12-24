"""Stratocraft Otonom 3B Varlik Uretici Modulu (Faz 0 -> Faz 10).

PEP 562 tembel (lazy) paket disa aktarimi kullanir: boylece Headless Blender 4.2 gomulu
Python yorumlayicisi icinde `generators.r6_construction_revision_glb_builder` veya
`generators.u7_realism_craft_glb_builder` yuklendiginde gomulu Python'da bulunmayan
PIL / pygltflib / trimesh bagimliliklari erken tetiklenmez.
"""

from __future__ import annotations

import importlib
from typing import TYPE_CHECKING, Any

if TYPE_CHECKING:
    from .armor_15piece_generator import (
        ARMOR_15_SLOTS,
        Armor15PieceGenerator,
        bake_armor_gap_map_64x64,
        build_15piece_armor_mesh,
        build_15piece_armor_set,
    )
    from .base_generator import BaseAssetGenerator, ManifestEntry, build_calibration_glb
    from .neural_sculpt_pipeline import NeuralSculptPipeline, has_local_neural_sculpt_gpu
    from .procedural_creature_builder import ProceduralCreatureBuilder, generate_creature_or_boss
    from .voxel_template_generator import (
        SVOX_MAGIC,
        SVOX_VERSION,
        SparseVoxelEntry,
        VoxelTemplateDefinition,
        build_25_mine_and_6_core_definitions,
        build_75_battery_definitions,
        compile_25_mine_and_13_cage_templates,
        compile_75_battery_templates,
    )
    from .weapon_hilt_generator import WeaponHiltGenerator, build_modular_weapon_hilt
    from .workshop_and_clan_generator import (
        WorkshopAndClanGenerator,
        build_siege_weapon_5stage_dfa,
        build_workshop_or_clan_structure,
    )

_LAZY_ATTR_MODULES: dict[str, str] = {
    "ARMOR_15_SLOTS": ".armor_15piece_generator",
    "Armor15PieceGenerator": ".armor_15piece_generator",
    "bake_armor_gap_map_64x64": ".armor_15piece_generator",
    "build_15piece_armor_mesh": ".armor_15piece_generator",
    "build_15piece_armor_set": ".armor_15piece_generator",
    "BaseAssetGenerator": ".base_generator",
    "ManifestEntry": ".base_generator",
    "build_calibration_glb": ".base_generator",
    "NeuralSculptPipeline": ".neural_sculpt_pipeline",
    "has_local_neural_sculpt_gpu": ".neural_sculpt_pipeline",
    "ProceduralCreatureBuilder": ".procedural_creature_builder",
    "generate_creature_or_boss": ".procedural_creature_builder",
    "SVOX_MAGIC": ".voxel_template_generator",
    "SVOX_VERSION": ".voxel_template_generator",
    "SparseVoxelEntry": ".voxel_template_generator",
    "VoxelTemplateDefinition": ".voxel_template_generator",
    "build_25_mine_and_6_core_definitions": ".voxel_template_generator",
    "build_75_battery_definitions": ".voxel_template_generator",
    "compile_25_mine_and_13_cage_templates": ".voxel_template_generator",
    "compile_75_battery_templates": ".voxel_template_generator",
    "WeaponHiltGenerator": ".weapon_hilt_generator",
    "build_modular_weapon_hilt": ".weapon_hilt_generator",
    "WorkshopAndClanGenerator": ".workshop_and_clan_generator",
    "build_siege_weapon_5stage_dfa": ".workshop_and_clan_generator",
    "build_workshop_or_clan_structure": ".workshop_and_clan_generator",
}

__all__ = [
    "ARMOR_15_SLOTS",
    "Armor15PieceGenerator",
    "BaseAssetGenerator",
    "ManifestEntry",
    "NeuralSculptPipeline",
    "ProceduralCreatureBuilder",
    "SVOX_MAGIC",
    "SVOX_VERSION",
    "SparseVoxelEntry",
    "VoxelTemplateDefinition",
    "WeaponHiltGenerator",
    "WorkshopAndClanGenerator",
    "bake_armor_gap_map_64x64",
    "build_15piece_armor_mesh",
    "build_15piece_armor_set",
    "build_25_mine_and_6_core_definitions",
    "build_75_battery_definitions",
    "build_calibration_glb",
    "build_modular_weapon_hilt",
    "build_siege_weapon_5stage_dfa",
    "build_workshop_or_clan_structure",
    "compile_25_mine_and_13_cage_templates",
    "compile_75_battery_templates",
    "generate_creature_or_boss",
    "has_local_neural_sculpt_gpu",
]


def __getattr__(name: str) -> Any:
    mod_rel = _LAZY_ATTR_MODULES.get(name)
    if mod_rel is None:
        raise AttributeError(f"module {__name__!r} has no attribute {name!r}")
    module = importlib.import_module(mod_rel, __name__)
    value = getattr(module, name)
    globals()[name] = value
    return value


def __dir__() -> list[str]:
    return sorted(set(globals().keys()) | set(__all__))
