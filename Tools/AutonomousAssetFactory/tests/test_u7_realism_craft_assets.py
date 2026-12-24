"""Faz U7 (DOK4 §8.1 11 Yeni Kalip, Raf, Tezgah, Alet, Mentese ve Kizak .glb) Testleri."""

from __future__ import annotations

import json
import subprocess
from pathlib import Path

import numpy as np
import pygltflib

from asset_validator import _read_accessor_array, validate_glb_asset
from contact_sheet_renderer import render_4angle_contact_sheet
from generators.base_generator import ManifestEntry
from generators.blender.blender_runner import resolve_blender_executable
from generators.r6_construction_revision_glb_builder import category_to_r6_folder
from generators.u7_realism_craft_glb_builder import (
    U7_ASSET_IDS,
    category_to_u7_folder,
    run_u7_generate_validate_and_render_sheets,
)


def test_embedded_blender_python_imports_bpy_sculpt_worker_without_pil() -> None:
    """Headless Blender 4.2 gomulu Python yorumlayicisi PIL olmadan bpy_sculpt_worker yukleyebilmelidir."""
    blender_exe = resolve_blender_executable()
    assert blender_exe is not None, "Headless Blender 4.2 bulunamadi!"

    factory_dir = Path(__file__).resolve().parents[1]
    expr = (
        f"import sys; sys.path.insert(0, r'{factory_dir}'); "
        "import generators.blender.bpy_sculpt_worker as w; "
        "assert hasattr(w, 'generate_sculpted_job'); "
        "assert w.is_u7_asset('BrickMold1') and w.is_u7_asset('PalletSled'); "
        "print('EMBEDDED_BPY_LAZY_IMPORT_OK')"
    )
    proc = subprocess.run(
        [
            str(blender_exe),
            "--background",
            "--factory-startup",
            "--python-exit-code",
            "1",
            "--python-expr",
            expr,
        ],
        capture_output=True,
        text=True,
        timeout=60,
        check=False,
    )
    assert proc.returncode == 0, f"Blender bpy_sculpt_worker import hatasi:\n{proc.stderr}"
    assert "EMBEDDED_BPY_LAZY_IMPORT_OK" in proc.stdout


def test_all_11_u7_assets_exist_in_manifest_and_pass_validator() -> None:
    """DOK4 §8.1 kapsamindaki 11 yeni .glb varligi %100 gecerli, UV-suz, G=0 ve 0 dokulu olmalidir."""
    factory_dir = Path(__file__).resolve().parents[1]
    repo_root = factory_dir.parents[1]
    manifest_file = factory_dir / "Stratocraft_Asset_Manifest.json"
    previews_dir = repo_root / "BuildLogs" / "Previews"

    data = json.loads(manifest_file.read_text(encoding="utf-8"))
    by_id = {str(item["assetId"]): ManifestEntry.from_dict(item) for item in data.get("assets", [])}

    assert len(U7_ASSET_IDS) == 11
    # Taze git worktree icinde BuildLogs/Previews gitignored oldugundan eksikse otomatik uret
    first_entry = by_id[U7_ASSET_IDS[0]]
    first_glb = (
        repo_root
        / "Assets"
        / "Art"
        / "Generated"
        / category_to_u7_folder(first_entry.category)
        / f"{first_entry.asset_id}.glb"
    )
    if not first_glb.exists() or not (previews_dir / f"{first_entry.asset_id}_contact_sheet.png").exists():
        assert run_u7_generate_validate_and_render_sheets() == 0

    for asset_id in U7_ASSET_IDS:
        assert asset_id in by_id, f"Manifestoda U7 varligi eksik: {asset_id}"
        entry = by_id[asset_id]
        assert entry.phase == 7

        sub_folder = category_to_u7_folder(entry.category)
        glb_path = repo_root / "Assets" / "Art" / "Generated" / sub_folder / f"{asset_id}.glb"
        sheet_png = previews_dir / f"{asset_id}_contact_sheet.png"
        if not sheet_png.exists():
            render_4angle_contact_sheet(glb_path, sheet_png, prefer_blender_cli=False)

        res = validate_glb_asset(glb_path, entry, contact_sheet_png=sheet_png)
        assert res.is_valid, f"{asset_id} dogrulama hatasi: {res.errors}"
        assert res.has_color32 is True
        assert 0 not in res.detected_material_ids
        assert len(res.detected_material_ids) >= 2, f"{asset_id} cok-malzemeli low-poly olmali!"

        gltf = pygltflib.GLTF2().load(str(glb_path))
        blob = gltf.binary_blob() or b""
        assert len(gltf.textures or []) == 0, f"{asset_id} gomulu texture icermemeli!"
        assert len(gltf.images or []) == 0, f"{asset_id} gomulu image icermemeli!"
        for mesh in gltf.meshes:
            for prim in mesh.primitives:
                assert prim.attributes.TEXCOORD_0 is None, f"{asset_id} UV TEXCOORD_0 icermemeli!"
                cols = _read_accessor_array(gltf, blob, prim.attributes.COLOR_0)
                assert np.all(cols[:, 1] == 0), f"{asset_id} COLOR_0.G kanali 0 olmali!"
                assert int(cols[:, 3].max()) >= 200, f"{asset_id} Baked Vertex AO eksik!"


def test_upgraded_r6_site_models_pass_validator() -> None:
    """Gorsel kalitesi yukseltilen 3 R6 santiye modeli dogrulamadan %100 gecmelidir."""
    factory_dir = Path(__file__).resolve().parents[1]
    repo_root = factory_dir.parents[1]
    manifest_file = factory_dir / "Stratocraft_Asset_Manifest.json"
    previews_dir = repo_root / "BuildLogs" / "Previews"

    data = json.loads(manifest_file.read_text(encoding="utf-8"))
    by_id = {str(item["assetId"]): ManifestEntry.from_dict(item) for item in data.get("assets", [])}

    for asset_id in ("ConcreteMixingTrough", "MortarSlakingTrough", "SiteBrazier"):
        entry = by_id[asset_id]
        sub_folder = category_to_r6_folder(entry.category)
        glb_path = repo_root / "Assets" / "Art" / "Generated" / sub_folder / f"{asset_id}.glb"
        sheet_png = previews_dir / f"{asset_id}_contact_sheet.png"
        if not sheet_png.exists():
            render_4angle_contact_sheet(glb_path, sheet_png, prefer_blender_cli=False)

        res = validate_glb_asset(glb_path, entry, contact_sheet_png=sheet_png)
        assert res.is_valid, f"{asset_id} yukseltme sonrasi dogrulama hatasi: {res.errors}"
        assert len(res.detected_material_ids) >= 4
