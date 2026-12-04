#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Numerics;
using System.Text;
using Stratocraft.Core.Constants;
using Stratocraft.Core.Modding;

namespace Stratocraft.Core.Persistence
{
    public struct ModSavedEntityState
    {
        public uint EntityUid;
        public string CanonicalId;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 BoundsMeters;
        public float MassKg;
        public byte FallbackMaterialId;
        public uint CustomMetadataBits;
        public bool IsTombstonePlaceholder;
        public ushort ResolvedRuntimeId;
    }

    /// <summary>
    /// Faz M6 (INV-04, TM18): SaveManifest paleti ve Tombstone kalicilik koprusu.
    /// Bir mod kaldirildiginda kayitli varligi silmez; son bilinen boyut/kutle/pozisyonla
    /// guvenli bir Tombstone yer tutucusu olarak saklar. Mod geri yuklendiginde varligi
    /// ozgun PhysicalProductCard kimligi ve boyutlariyla %100 diriltir.
    /// </summary>
    public static class ModTombstonePersistence
    {
        private const uint FileMagic = 0x4C504D53u; // "SMPL"
        private const ushort FormatVersion = 1;

        public static byte[] SerializeWorldEntities(ReadOnlySpan<ModSavedEntityState> entities)
        {
            var palette = new List<string>(16);
            var indexByCanonical = new Dictionary<string, ushort>(StringComparer.Ordinal);

            for (int i = 0; i < entities.Length; i++)
            {
                string cid = string.IsNullOrWhiteSpace(entities[i].CanonicalId)
                    ? "stratocraft:unknown"
                    : entities[i].CanonicalId.Trim().ToLowerInvariant();
                if (!indexByCanonical.ContainsKey(cid))
                {
                    indexByCanonical[cid] = (ushort)palette.Count;
                    palette.Add(cid);
                }
            }

            using var ms = new MemoryStream(256 + entities.Length * 56);
            using var bw = new BinaryWriter(ms, Encoding.UTF8, leaveOpen: true);

            bw.Write(FileMagic);
            bw.Write(FormatVersion);
            bw.Write((ushort)palette.Count);
            for (int i = 0; i < palette.Count; i++)
            {
                byte[] utf8 = Encoding.UTF8.GetBytes(palette[i]);
                bw.Write((ushort)utf8.Length);
                bw.Write(utf8);
            }

            bw.Write(entities.Length);
            for (int i = 0; i < entities.Length; i++)
            {
                ref readonly ModSavedEntityState e = ref entities[i];
                string cid = string.IsNullOrWhiteSpace(e.CanonicalId)
                    ? "stratocraft:unknown"
                    : e.CanonicalId.Trim().ToLowerInvariant();

                bw.Write(e.EntityUid);
                bw.Write(indexByCanonical[cid]);
                bw.Write(e.Position.X);
                bw.Write(e.Position.Y);
                bw.Write(e.Position.Z);
                bw.Write(e.Rotation.X);
                bw.Write(e.Rotation.Y);
                bw.Write(e.Rotation.Z);
                bw.Write(e.Rotation.W);
                bw.Write(e.BoundsMeters.X);
                bw.Write(e.BoundsMeters.Y);
                bw.Write(e.BoundsMeters.Z);
                bw.Write(e.MassKg);
                bw.Write(e.FallbackMaterialId);
                bw.Write(e.CustomMetadataBits);
            }

            bw.Flush();
            return ms.ToArray();
        }

        public static ModSavedEntityState[] DeserializeWorldEntities(ReadOnlySpan<byte> serializedBytes, ModRegistry activeRegistry)
        {
            if (serializedBytes.Length < 12) return Array.Empty<ModSavedEntityState>();

            using var ms = new MemoryStream(serializedBytes.ToArray());
            using var br = new BinaryReader(ms, Encoding.UTF8, leaveOpen: true);

            uint magic = br.ReadUInt32();
            ushort version = br.ReadUInt16();
            if (magic != FileMagic || version != FormatVersion)
                throw new InvalidDataException("Gecersiz ModTombstonePersistence kayit basligi.");

            ushort paletteCount = br.ReadUInt16();
            string[] palette = new string[paletteCount];
            for (int i = 0; i < paletteCount; i++)
            {
                ushort strLen = br.ReadUInt16();
                byte[] bytes = br.ReadBytes(strLen);
                palette[i] = Encoding.UTF8.GetString(bytes);
            }

            int entityCount = br.ReadInt32();
            var result = new ModSavedEntityState[entityCount];

            for (int i = 0; i < entityCount; i++)
            {
                uint uid = br.ReadUInt32();
                ushort palIdx = br.ReadUInt16();
                Vector3 pos = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                Quaternion rot = new Quaternion(br.ReadSingle(), br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                Vector3 bounds = new Vector3(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
                float massKg = br.ReadSingle();
                byte fallbackMat = br.ReadByte();
                uint customBits = br.ReadUInt32();

                string cid = palIdx < palette.Length ? palette[palIdx] : "stratocraft:unknown";
                CompiledProductRecord liveRec = default;
                bool foundActive = activeRegistry != null &&
                                   activeRegistry.TryGetByCanonicalId(cid, out liveRec);

                result[i] = new ModSavedEntityState
                {
                    EntityUid = uid,
                    CanonicalId = cid,
                    Position = pos,
                    Rotation = rot,
                    BoundsMeters = foundActive ? liveRec.BoundsMeters : bounds,
                    MassKg = foundActive ? liveRec.MassKg : massKg,
                    FallbackMaterialId = foundActive ? liveRec.DefaultMaterialId : (fallbackMat == 0 ? MaterialIdCatalog.Stone : fallbackMat),
                    CustomMetadataBits = customBits,
                    IsTombstonePlaceholder = !foundActive,
                    ResolvedRuntimeId = foundActive ? liveRec.RuntimeId : (ushort)0
                };
            }

            return result;
        }
    }
}
