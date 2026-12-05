using System.IO;
using ImpostorSystem.EditorTools;
using UnityEditor;
using UnityEngine;

namespace ImpostorSystem.Editor
{
    // Per-view strip rectangles and fan rim of a baked species, decoded from its bake outputs.
    // A strip bake has no outline, so the fan is derived from its albedo alpha exactly as a radial bake would,
    // using the padding recorded in the material; bakes that predate the record get no fan rather than a guess.
    internal sealed class ImpostorTopologyPreview
    {
        private const int LutRows = 15;

        public readonly Texture albedo;
        public readonly int grid;
        public readonly float lowerAngle;
        public readonly bool paddingRecorded;

        private readonly Color32[] lut;
        private readonly Color32[] outline;

        private static int StripCount => ImpostorLODPrefabBuilder.SliceLevels[0];

        private static int FanCount => 2 * ImpostorLODPrefabBuilder.SliceLevels[0];

        private int Views => grid * grid;

        private ImpostorTopologyPreview(Texture albedo, int grid, float lowerAngle, bool paddingRecorded, Color32[] lut, Color32[] outline)
        {
            this.albedo = albedo;
            this.grid = grid;
            this.lowerAngle = lowerAngle;
            this.paddingRecorded = paddingRecorded;
            this.lut = lut;
            this.outline = outline;
        }

        public static string KeyOf(Material material)
        {
            if (!ImpostorMaterialContract.IsValid(material))
                return string.Empty;

            return AssetDatabase.GetAssetPath(material) + "|" +
                   material.GetTag(ImpostorMaterialContract.RevisionTag, false) + "|" +
                   material.GetFloat("_GridSize") + "|" +
                   ImpostorMaterialContract.GetBakedTopology(material) + "|" + BakedPadding(material);
        }

        // Negative (the shader default) means the material was baked before padding was recorded.
        public static int? BakedPadding(Material material)
        {
            float padding = material.GetFloat("_BoundsPaddingPixels");
            return padding >= 0f ? Mathf.RoundToInt(padding) : (int?)null;
        }

        public static ImpostorTopologyPreview Load(Material material)
        {
            if (!ImpostorMaterialContract.IsValid(material))
                return null;

            int grid = Mathf.RoundToInt(material.GetFloat("_GridSize"));
            int views = grid * grid;
            Color32[] lut = ReadPng(material.GetTexture("_SliceBoundsLUT"), out int lutWidth, out int lutHeight);
            if (lut == null || grid < 1 || lutWidth != views || lutHeight != LutRows)
                return null;

            Color32[] outline = null;
            int? padding = BakedPadding(material);
            if (ImpostorMaterialContract.GetBakedTopology(material) == SilhouetteTopology.Radial16Fan)
            {
                outline = ReadPng(material.GetTexture("_RadialOutline"), out int width, out int height);
                if (outline == null || width != views || height != ImpostorRadialOutline.Rows)
                    return null;
            }
            else if (padding.HasValue)
            {
                Color32[] pixels = ReadPng(material.GetTexture("_AlbedoAlphaAtlas"), out int width, out int height);
                if (pixels != null && width == height && width % grid == 0)
                    outline = ImpostorRadialOutline.Build(pixels, grid, width / grid, padding.Value);
            }

            return new ImpostorTopologyPreview(material.GetTexture("_AlbedoAlphaAtlas"), grid,
                material.GetFloat("_LowerHemisphereAngle"), padding.HasValue, lut, outline);
        }

        public bool HasFan => outline != null;

        private static Color32[] ReadPng(Texture texture, out int width, out int height)
        {
            width = height = 0;
            string path = texture != null ? AssetDatabase.GetAssetPath(texture) : string.Empty;
            if (!path.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                return null;

            var decoded = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
            try
            {
                if (!decoded.LoadImage(File.ReadAllBytes(path), false))
                    return null;
                width = decoded.width;
                height = decoded.height;
                return decoded.GetPixels32();
            }
            finally
            {
                Object.DestroyImmediate(decoded);
            }
        }

        public int ViewCount => Views;

        public int FindView(float elevationDegrees, float azimuthDegrees)
        {
            float elevation = elevationDegrees * Mathf.Deg2Rad;
            float azimuth = azimuthDegrees * Mathf.Deg2Rad;
            var direction = new Vector3(
                Mathf.Cos(elevation) * Mathf.Sin(azimuth),
                Mathf.Sin(elevation),
                Mathf.Cos(elevation) * Mathf.Cos(azimuth));
            float minY = ImpostorBakeMath.LowerAngleToMinY(lowerAngle);

            int best = 0;
            float bestDot = float.NegativeInfinity;
            for (int view = 0; view < Views; view++)
            {
                float dot = Vector3.Dot(ImpostorBakeMath.GetViewDirection(view, grid, minY), direction);
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = view;
                }
            }

            return best;
        }

        public Rect TileUv(int view)
        {
            float size = 1f / grid;
            return new Rect(view % grid * size, view / grid * size, size, size);
        }

        public Rect?[] Strips(int view)
        {
            var strips = new Rect?[StripCount];
            for (int slice = 0; slice < StripCount; slice++)
            {
                if (TryDecodeStrip(lut[slice * Views + view], slice, StripCount, out Rect rect))
                    strips[slice] = rect;
            }

            return strips;
        }

        public Vector2[] Fan(int view)
        {
            var support = new float[FanCount];
            for (int sector = 0; sector < FanCount; sector++)
                support[sector] = outline[sector * Views + view].r / 255f * 2f;
            return FanRim(support);
        }

        // Tile UV rectangle of one strip; empty strips are encoded with uMin > uMax.
        public static bool TryDecodeStrip(Color32 entry, int slice, int sliceCount, out Rect uv)
        {
            if (entry.r > entry.g)
            {
                uv = default;
                return false;
            }

            uv = Rect.MinMaxRect(
                entry.r / 255f, (slice + entry.b / 255f) / sliceCount,
                entry.g / 255f, (slice + entry.a / 255f) / sliceCount);
            return true;
        }

        // Rim vertices in tile space [-1, 1]^2 for the baked view itself, mirroring ImpostorFanPoint:
        // each rim ray is scaled until both adjacent wedge edges clear their sector's supporting half-plane.
        public static Vector2[] FanRim(float[] support)
        {
            int count = support.Length;
            float step = 2f * Mathf.PI / count;
            var rim = new Vector2[count];
            for (int index = 0; index < count; index++)
            {
                float angle = Mathf.PI * 0.25f + index * step;
                Vector2 ray = Square(angle);
                Vector2 previous = Square(angle - step);
                Vector2 next = Square(angle + step);
                float left = Sector(support[(index + count - 1) % count], Direction(angle - 0.5f * step), previous, ray);
                float right = Sector(support[index], Direction(angle + 0.5f * step), ray, next);
                rim[index] = ray * Mathf.Max(left, right);
            }

            return rim;
        }

        private static Vector2 Direction(float angle) => new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));

        private static Vector2 Square(float angle)
        {
            Vector2 ray = Direction(angle);
            return ray / Mathf.Max(Mathf.Abs(ray.x), Mathf.Abs(ray.y));
        }

        private static float Sector(float support, Vector2 normal, Vector2 a, Vector2 b)
        {
            float slope = Mathf.Min(Vector2.Dot(normal, a), Vector2.Dot(normal, b));
            return slope - support <= 0f ? 1f : Mathf.Clamp01(support / Mathf.Max(slope, 1e-20f));
        }

        public static float StripCoverage(Rect?[] strips)
        {
            float area = 0f;
            foreach (Rect? strip in strips)
            {
                if (strip.HasValue)
                    area += strip.Value.width * strip.Value.height;
            }

            return area;
        }

        public static float FanCoverage(Vector2[] rim)
        {
            float area = 0f;
            for (int index = 0; index < rim.Length; index++)
            {
                Vector2 a = rim[index];
                Vector2 b = rim[(index + 1) % rim.Length];
                area += 0.5f * (a.x * b.y - a.y * b.x);
            }

            return Mathf.Abs(area) / 4f;
        }
    }
}
