"""Faz R6 (DOK4 23 Yeni Insaat, Tasima, Sivi Beton ve Mekanik QoL .glb Varligi) Kalite Kapisi Testleri."""

from __future__ import annotations

import json
from pathlib import Path

import pygltflib

from asset_validator import validate_glb_asset
from generators.base_generator import ManifestEntry
from generators.r6_construction_revision_glb_builder import (
    R6_ASSET_IDS,
    category_to_r6_folder,
)


def test_all_23_r6_assets_exist_in_manifest_and_pass_validator() -> None:
    """DOK4 Faz R6 tablosundaki 23 .glb varliginin tamami %100 gecerli ve 0 dokulu olmalidir."""
    factory_dir = Path(__file__).resolve().parents[1]
    repo_root = factory_dir.parents[1]
    manifest_file = factory_dir / "Stratocraft_Asset_Manifest.json"
    sheets_dir = repo_root / "Screenshots" / "RevVerification" / "R6" / "ContactSheets"

    data = json.loads(manifest_file.read_text(encoding="utf-8"))
    by_id = {
        str(item["assetId"]): ManifestEntry.from_dict(item)
        for item in data.get("assets", [])
    }

    assert len(R6_ASSET_IDS) == 23
    for asset_id in R6_ASSET_IDS:
        assert asset_id in by_id, f"Manifestoda R6 varligi eksik: {asset_id}"
        entry = by_id[asset_id]
        assert entry.phase == 6

        sub_folder = category_to_r6_folder(entry.category)
        glb_path = repo_root / "Assets" / "Art" / "Generated" / sub_folder / f"{asset_id}.glb"
        sheet_png = sheets_dir / f"{asset_id}_contact_sheet.png"

        res = validate_glb_asset(glb_path, entry, contact_sheet_png=sheet_png)
        assert res.is_valid, f"{asset_id} dogrulama hatasi: {res.errors}"
        assert res.has_color32 is True
        assert 0 not in res.detected_material_ids

        gltf = pygltflib.GLTF2().load(str(glb_path))
        assert len(gltf.textures or []) == 0, f"{asset_id} gomulu texture icermemeli!"
        assert len(gltf.images or []) == 0, f"{asset_id} gomulu image icermemeli!"
        for mesh in gltf.meshes:
            for prim in mesh.primitives:
                assert prim.attributes.TEXCOORD_0 is None, f"{asset_id} UV TEXCOORD_0 icermemeli!"
