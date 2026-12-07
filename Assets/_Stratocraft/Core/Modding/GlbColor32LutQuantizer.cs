#nullable enable
using System;
using System.Buffers.Binary;
using System.Numerics;
using System.Text;
using Stratocraft.Core.Constants;

namespace Stratocraft.Core.Modding
{
    public struct BakedColor32Vertex
    {
        public Vector3 Position;
        public byte MaterialId;
        public byte TemperatureByte;
        public byte SharpnessByte;
        public byte CavityAoByte;
    }

    public sealed class BakedStudioGlbMesh
    {
        public BakedColor32Vertex[] Vertices = Array.Empty<BakedColor32Vertex>();
        public int[] Indices = Array.Empty<int>();
        public Vector3 BoundsMin;
        public Vector3 BoundsMax;
        public int CreatedTextureCount;
        public long AddedTextureVramBytes;
        public byte DominantMaterialId;
    }

    /// <summary>
    /// Faz M3 (INV-03): Harici .glb ikili dosyalarini veya RGB renkleri ek HICBIR Texture2D
    /// ve ek doku VRAM'i (0 B VRAM) harcamadan StratocraftUberShader Color32 (R=MaterialID)
    /// formatina kuantize eden saf C# boru hatti.
    /// </summary>
    public static class GlbColor32LutQuantizer
    {
        private const uint GlbMagic = 0x46546C67u; // "glTF"
        private const uint ChunkJson = 0x4E4F534Au; // "JSON"
        private const uint ChunkBin = 0x004E4942u; // "BIN\0"

        private static readonly byte[] s_QuantizableMaterialIds =
        {
            MaterialIdCatalog.Stone,
            MaterialIdCatalog.Dirt,
            MaterialIdCatalog.Grass,
            MaterialIdCatalog.Sand,
            MaterialIdCatalog.NaturalObsidian,
            MaterialIdCatalog.Basalt,
            MaterialIdCatalog.Cobblestone,
            MaterialIdCatalog.Gravel,
            MaterialIdCatalog.Marble,
            MaterialIdCatalog.Clay,
            MaterialIdCatalog.Limestone,
            MaterialIdCatalog.Bronze,
            MaterialIdCatalog.Steel,
            MaterialIdCatalog.DamascusSteel,
            MaterialIdCatalog.OakWood,
            MaterialIdCatalog.Ironwood,
            MaterialIdCatalog.SpiritWood,
            MaterialIdCatalog.YggdrasilBranch,
            MaterialIdCatalog.StoneBrick,
            MaterialIdCatalog.WoodPlank,
            MaterialIdCatalog.ReinforcedSteelBlock,
            MaterialIdCatalog.ObsidianBrick,
            MaterialIdCatalog.ThatchTile,
            MaterialIdCatalog.IronGrating,
            MaterialIdCatalog.CutAshlarStone,
            MaterialIdCatalog.DressedMarbleBlock,
            MaterialIdCatalog.FiredClayBrick,
            MaterialIdCatalog.RoofClayTile,
            MaterialIdCatalog.AdobeBrickBlock,
            MaterialIdCatalog.WattleDaubPanelBlock,
            MaterialIdCatalog.LimeMortarStoneWall,
            MaterialIdCatalog.ChinkedLogBlock,
            MaterialIdCatalog.IronTieBeamBlock,
            MaterialIdCatalog.LeadedGlassPane,
            MaterialIdCatalog.TimberShingleRoof,
            MaterialIdCatalog.EnglishBondBrickMasonry,
            MaterialIdCatalog.CobMudBrick,
            MaterialIdCatalog.RammedEarthCompacted,
            MaterialIdCatalog.DriedRammedEarth,
            MaterialIdCatalog.PlywoodOsbPanel,
            MaterialIdCatalog.TreatedTimberBeam,
            MaterialIdCatalog.GroovedLogTimber,
            MaterialIdCatalog.LimeWashPlaster,
            MaterialIdCatalog.SteelRebarMesh,
            MaterialIdCatalog.WetPortlandConcrete,
            MaterialIdCatalog.CuredReinforcedConcrete,
            MaterialIdCatalog.StructuralSteelHBeam,
            MaterialIdCatalog.CorrugatedSteelDeck,
            MaterialIdCatalog.StrawChinkingBundle,
            MaterialIdCatalog.CrushedLimeAggregate,
            MaterialIdCatalog.FormworkTimberBoard
        };

        /// <summary>
        /// Verilen sRGB (R, G, B) rengini MaterialIdCatalog.GetBaseColorRgb24 tekil paletindeki en yakin materyale cevirir (0 B GC).
        /// </summary>
        public static byte QuantizeRgbToMaterialId(byte r, byte g, byte b)
        {
            byte bestId = MaterialIdCatalog.Stone;
            int bestDistSq = int.MaxValue;
            for (int i = 0; i < s_QuantizableMaterialIds.Length; i++)
            {
                byte matId = s_QuantizableMaterialIds[i];
                uint rgb = MaterialIdCatalog.GetBaseColorRgb24(matId);
                int er = (int)((rgb >> 16) & 0xFFu);
                int eg = (int)((rgb >> 8) & 0xFFu);
                int eb = (int)(rgb & 0xFFu);
                int dr = r - er;
                int dg = g - eg;
                int db = b - eb;
                // Algisal yesil agirlikli Oklid mesafesi
                int distSq = 2 * dr * dr + 4 * dg * dg + 3 * db * db;
                if (distSq < bestDistSq)
                {
                    bestDistSq = distSq;
                    bestId = matId;
                }
            }
            return bestId;
        }

        /// <summary>
        /// glTF 2.0 ikili (.glb) dosyasini cozumler, tum vertex'leri Color32 MaterialID olarak pisirir
        /// ve ASLA Texture2D uretmez (CreatedTextureCount == 0, AddedTextureVramBytes == 0).
        /// </summary>
        public static bool BakeGlbBinaryToColor32Mesh(
            ReadOnlySpan<byte> glbBytes,
            out BakedStudioGlbMesh baked,
            out string error)
        {
            baked = new BakedStudioGlbMesh();
            error = string.Empty;

            if (glbBytes.Length < 28)
            {
                error = "GLB dosyasi cok kisa (< 28 bayt).";
                return false;
            }

            uint magic = BinaryPrimitives.ReadUInt32LittleEndian(glbBytes.Slice(0, 4));
            uint version = BinaryPrimitives.ReadUInt32LittleEndian(glbBytes.Slice(4, 4));
            uint declaredLength = BinaryPrimitives.ReadUInt32LittleEndian(glbBytes.Slice(8, 4));
            if (magic != GlbMagic || version != 2u || declaredLength > (uint)glbBytes.Length)
            {
                error = "Gecersiz glTF 2.0 (.glb) basligi.";
                return false;
            }

            ReadOnlySpan<byte> jsonSpan = ReadOnlySpan<byte>.Empty;
            ReadOnlySpan<byte> binSpan = ReadOnlySpan<byte>.Empty;

            int cursor = 12;
            while (cursor + 8 <= glbBytes.Length)
            {
                uint chunkLen = BinaryPrimitives.ReadUInt32LittleEndian(glbBytes.Slice(cursor, 4));
                uint chunkType = BinaryPrimitives.ReadUInt32LittleEndian(glbBytes.Slice(cursor + 4, 4));
                cursor += 8;
                if (cursor + chunkLen > glbBytes.Length)
                {
                    error = "GLB chunk boyutu dosya sinirini asiyor.";
                    return false;
                }

                if (chunkType == ChunkJson && jsonSpan.IsEmpty)
                    jsonSpan = glbBytes.Slice(cursor, (int)chunkLen);
                else if (chunkType == ChunkBin && binSpan.IsEmpty)
                    binSpan = glbBytes.Slice(cursor, (int)chunkLen);

                cursor += (int)chunkLen;
            }

            if (jsonSpan.IsEmpty || binSpan.IsEmpty)
            {
                error = "GLB icerisinde JSON veya BIN blogu eksik.";
                return false;
            }

            string jsonText = Encoding.UTF8.GetString(jsonSpan);
            int posAccessorIdx = ExtractJsonIntProperty(jsonText, "\"POSITION\"", -1);
            int idxAccessorIdx = ExtractJsonIntProperty(jsonText, "\"indices\"", -1);
            int colAccessorIdx = ExtractJsonIntProperty(jsonText, "\"COLOR_0\"", -1);

            if (posAccessorIdx < 0)
            {
                error = "GLB POSITION attribute'u bulunamadi.";
                return false;
            }

            if (!TryReadAccessorSlice(jsonText, binSpan, posAccessorIdx, out ReadOnlySpan<byte> posRaw, out int posCount, out int posCompType, out _))
            {
                error = "GLB POSITION accessor okunamadi.";
                return false;
            }
            if (posCompType != 5126 || posRaw.Length < posCount * 12)
            {
                error = "POSITION VEC3 float formatinda degil.";
                return false;
            }

            // Opsiyonel temel renk (baseColorFactor) veya vertex COLOR_0
            byte fallbackR = 176, fallbackG = 128, fallbackB = 76;
            if (TryReadBaseColorFactor(jsonText, out byte bR, out byte bG, out byte bB))
            {
                fallbackR = bR;
                fallbackG = bG;
                fallbackB = bB;
            }
            byte defaultMat = QuantizeRgbToMaterialId(fallbackR, fallbackG, fallbackB);

            bool hasVertexColors = colAccessorIdx >= 0 &&
                                   TryReadAccessorSlice(jsonText, binSpan, colAccessorIdx, out ReadOnlySpan<byte> colRaw, out int colCount, out int colCompType, out string colTypeStr) &&
                                   colCount == posCount;
            if (!hasVertexColors)
            {
                colRaw = ReadOnlySpan<byte>.Empty;
                colCompType = 0;
                colTypeStr = string.Empty;
            }
            else
            {
                TryReadAccessorSlice(jsonText, binSpan, colAccessorIdx, out colRaw, out _, out colCompType, out colTypeStr);
            }

            BakedColor32Vertex[] verts = new BakedColor32Vertex[posCount];
            Vector3 bMin = new Vector3(float.MaxValue);
            Vector3 bMax = new Vector3(float.MinValue);

            for (int i = 0; i < posCount; i++)
            {
                int pOff = i * 12;
                float x = BitConverter.ToSingle(posRaw.Slice(pOff, 4));
                float y = BitConverter.ToSingle(posRaw.Slice(pOff + 4, 4));
                float z = BitConverter.ToSingle(posRaw.Slice(pOff + 8, 4));
                Vector3 p = new Vector3(x, y, z);
                bMin = Vector3.Min(bMin, p);
                bMax = Vector3.Max(bMax, p);

                byte matId = defaultMat;
                if (hasVertexColors)
                {
                    int comps = colTypeStr == "VEC4" ? 4 : 3;
                    if (colCompType == 5121 && colRaw.Length >= (i + 1) * comps)
                    {
                        int cOff = i * comps;
                        matId = QuantizeRgbToMaterialId(colRaw[cOff], colRaw[cOff + 1], colRaw[cOff + 2]);
                    }
                    else if (colCompType == 5126 && colRaw.Length >= (i + 1) * comps * 4)
                    {
                        int cOff = i * comps * 4;
                        byte cr = (byte)System.Math.Clamp((int)MathF.Round(BitConverter.ToSingle(colRaw.Slice(cOff, 4)) * 255f), 0, 255);
                        byte cg = (byte)System.Math.Clamp((int)MathF.Round(BitConverter.ToSingle(colRaw.Slice(cOff + 4, 4)) * 255f), 0, 255);
                        byte cb = (byte)System.Math.Clamp((int)MathF.Round(BitConverter.ToSingle(colRaw.Slice(cOff + 8, 4)) * 255f), 0, 255);
                        matId = QuantizeRgbToMaterialId(cr, cg, cb);
                    }
                }

                verts[i] = new BakedColor32Vertex
                {
                    Position = p,
                    MaterialId = matId,
                    TemperatureByte = 0,
                    SharpnessByte = 128,
                    CavityAoByte = 0xE2
                };
            }

            int[] indices;
            if (idxAccessorIdx >= 0 && TryReadAccessorSlice(jsonText, binSpan, idxAccessorIdx, out ReadOnlySpan<byte> idxRaw, out int idxCount, out int idxCompType, out _))
            {
                indices = new int[idxCount];
                for (int i = 0; i < idxCount; i++)
                {
                    indices[i] = idxCompType switch
                    {
                        5123 => BinaryPrimitives.ReadUInt16LittleEndian(idxRaw.Slice(i * 2, 2)),
                        5125 => (int)BinaryPrimitives.ReadUInt32LittleEndian(idxRaw.Slice(i * 4, 4)),
                        _ => idxRaw[i]
                    };
                }
            }
            else
            {
                indices = new int[posCount];
                for (int i = 0; i < posCount; i++) indices[i] = i;
            }

            baked = new BakedStudioGlbMesh
            {
                Vertices = verts,
                Indices = indices,
                BoundsMin = posCount > 0 ? bMin : Vector3.Zero,
                BoundsMax = posCount > 0 ? bMax : Vector3.Zero,
                CreatedTextureCount = 0,
                AddedTextureVramBytes = 0L,
                DominantMaterialId = defaultMat
            };
            return true;
        }

        /// <summary>
        /// Verilen ucgen/renk verisinden gecerli bir glTF 2.0 .glb ikili tamponu uretir (test ve disa aktarma yardimcisi).
        /// </summary>
        public static byte[] BuildMinimalValidGlbBinary(
            ReadOnlySpan<Vector3> positions,
            ReadOnlySpan<ushort> indices,
            byte baseColorR,
            byte baseColorG,
            byte baseColorB,
            bool embedIgnoredTextureMetadata = false)
        {
            int posByteLen = positions.Length * 12;
            int idxByteLen = indices.Length * 2;
            int idxPad = (4 - (idxByteLen & 3)) & 3;
            int totalBinLen = posByteLen + idxByteLen + idxPad;

            byte[] bin = new byte[totalBinLen];
            for (int i = 0; i < positions.Length; i++)
            {
                int off = i * 12;
                BitConverter.TryWriteBytes(bin.AsSpan(off, 4), positions[i].X);
                BitConverter.TryWriteBytes(bin.AsSpan(off + 4, 4), positions[i].Y);
                BitConverter.TryWriteBytes(bin.AsSpan(off + 8, 4), positions[i].Z);
            }
            for (int i = 0; i < indices.Length; i++)
            {
                BinaryPrimitives.WriteUInt16LittleEndian(bin.AsSpan(posByteLen + i * 2, 2), indices[i]);
            }

            float fr = baseColorR / 255.0f;
            float fg = baseColorG / 255.0f;
            float fb = baseColorB / 255.0f;
            string extraTex = embedIgnoredTextureMetadata ? ",\"images\":[{\"uri\":\"ignored_pbr.png\"}]" : string.Empty;
            string frStr = fr.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            string fgStr = fg.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            string fbStr = fb.ToString("F4", System.Globalization.CultureInfo.InvariantCulture);
            string json =
                $"{{\"asset\":{{\"version\":\"2.0\"}}" +
                $",\"meshes\":[{{\"primitives\":[{{\"attributes\":{{\"POSITION\":0}},\"indices\":1}}]}}]" +
                $",\"materials\":[{{\"pbrMetallicRoughness\":{{\"baseColorFactor\":[{frStr},{fgStr},{fbStr},1.0]}}}}]" +
                $",\"buffers\":[{{\"byteLength\":{totalBinLen}}}]" +
                $",\"bufferViews\":[{{\"buffer\":0,\"byteOffset\":0,\"byteLength\":{posByteLen}}},{{\"buffer\":0,\"byteOffset\":{posByteLen},\"byteLength\":{idxByteLen}}}]" +
                $",\"accessors\":[{{\"bufferView\":0,\"componentType\":5126,\"count\":{positions.Length},\"type\":\"VEC3\"}},{{\"bufferView\":1,\"componentType\":5123,\"count\":{indices.Length},\"type\":\"SCALAR\"}}]" +
                $"{extraTex}}}";

            byte[] jsonRaw = Encoding.UTF8.GetBytes(json);
            int jsonPad = (4 - (jsonRaw.Length & 3)) & 3;
            int jsonChunkLen = jsonRaw.Length + jsonPad;
            int totalGlbLen = 12 + 8 + jsonChunkLen + 8 + totalBinLen;

            byte[] glb = new byte[totalGlbLen];
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(0, 4), GlbMagic);
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(4, 4), 2u);
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(8, 4), (uint)totalGlbLen);

            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(12, 4), (uint)jsonChunkLen);
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(16, 4), ChunkJson);
            Array.Copy(jsonRaw, 0, glb, 20, jsonRaw.Length);
            for (int p = 0; p < jsonPad; p++) glb[20 + jsonRaw.Length + p] = (byte)' ';

            int binHeaderOff = 20 + jsonChunkLen;
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binHeaderOff, 4), (uint)totalBinLen);
            BinaryPrimitives.WriteUInt32LittleEndian(glb.AsSpan(binHeaderOff + 4, 4), ChunkBin);
            Array.Copy(bin, 0, glb, binHeaderOff + 8, totalBinLen);

            return glb;
        }

        private static bool TryReadAccessorSlice(
            string json,
            ReadOnlySpan<byte> binSpan,
            int accessorIdx,
            out ReadOnlySpan<byte> slice,
            out int count,
            out int componentType,
            out string typeStr)
        {
            slice = ReadOnlySpan<byte>.Empty;
            count = 0;
            componentType = 0;
            typeStr = "VEC3";

            if (!TryGetArrayObjectBody(json, "\"accessors\"", accessorIdx, out string accBody))
                return false;

            int bvIdx = ExtractJsonIntProperty(accBody, "\"bufferView\"", -1);
            int accOffset = ExtractJsonIntProperty(accBody, "\"byteOffset\"", 0);
            componentType = ExtractJsonIntProperty(accBody, "\"componentType\"", 0);
            count = ExtractJsonIntProperty(accBody, "\"count\"", 0);
            typeStr = ExtractJsonStringProperty(accBody, "\"type\"", "VEC3");

            if (bvIdx < 0 || count <= 0) return false;
            if (!TryGetArrayObjectBody(json, "\"bufferViews\"", bvIdx, out string bvBody))
                return false;

            int bvOffset = ExtractJsonIntProperty(bvBody, "\"byteOffset\"", 0);
            int totalOffset = bvOffset + accOffset;
            if (totalOffset < 0 || totalOffset >= binSpan.Length) return false;

            slice = binSpan.Slice(totalOffset);
            return true;
        }

        private static bool TryGetArrayObjectBody(string json, string arrayKey, int index, out string objBody)
        {
            objBody = string.Empty;
            int keyIdx = json.IndexOf(arrayKey, StringComparison.Ordinal);
            if (keyIdx < 0) return false;
            int arrStart = json.IndexOf('[', keyIdx);
            if (arrStart < 0) return false;

            int curObj = 0;
            int depth = 0;
            int objStart = -1;
            for (int i = arrStart + 1; i < json.Length; i++)
            {
                char ch = json[i];
                if (ch == ']' && depth == 0) break;
                if (ch == '{')
                {
                    if (depth == 0) objStart = i;
                    depth++;
                }
                else if (ch == '}')
                {
                    depth--;
                    if (depth == 0 && objStart >= 0)
                    {
                        if (curObj == index)
                        {
                            objBody = json.Substring(objStart, i - objStart + 1);
                            return true;
                        }
                        curObj++;
                        objStart = -1;
                    }
                }
            }
            return false;
        }

        private static int ExtractJsonIntProperty(string json, string key, int fallback)
        {
            int k = json.IndexOf(key, StringComparison.Ordinal);
            if (k < 0) return fallback;
            int colon = json.IndexOf(':', k + key.Length);
            if (colon < 0) return fallback;

            int i = colon + 1;
            while (i < json.Length && char.IsWhiteSpace(json[i])) i++;
            int sign = 1;
            if (i < json.Length && json[i] == '-') { sign = -1; i++; }
            int val = 0;
            bool any = false;
            while (i < json.Length && char.IsDigit(json[i]))
            {
                any = true;
                val = val * 10 + (json[i] - '0');
                i++;
            }
            return any ? val * sign : fallback;
        }

        private static string ExtractJsonStringProperty(string json, string key, string fallback)
        {
            int k = json.IndexOf(key, StringComparison.Ordinal);
            if (k < 0) return fallback;
            int colon = json.IndexOf(':', k + key.Length);
            if (colon < 0) return fallback;
            int q1 = json.IndexOf('"', colon + 1);
            if (q1 < 0) return fallback;
            int q2 = json.IndexOf('"', q1 + 1);
            if (q2 <= q1) return fallback;
            return json.Substring(q1 + 1, q2 - q1 - 1);
        }

        private static bool TryReadBaseColorFactor(string json, out byte r, out byte g, out byte b)
        {
            r = g = b = 128;
            int k = json.IndexOf("\"baseColorFactor\"", StringComparison.Ordinal);
            if (k < 0) return false;
            int lb = json.IndexOf('[', k);
            int rb = lb >= 0 ? json.IndexOf(']', lb) : -1;
            if (lb < 0 || rb <= lb) return false;

            string[] parts = json.Substring(lb + 1, rb - lb - 1).Split(',');
            if (parts.Length < 3) return false;
            if (!float.TryParse(parts[0].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fr)) return false;
            if (!float.TryParse(parts[1].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fg)) return false;
            if (!float.TryParse(parts[2].Trim(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fb)) return false;

            r = (byte)System.Math.Clamp((int)MathF.Round(fr * 255f), 0, 255);
            g = (byte)System.Math.Clamp((int)MathF.Round(fg * 255f), 0, 255);
            b = (byte)System.Math.Clamp((int)MathF.Round(fb * 255f), 0, 255);
            return true;
        }
    }
}
