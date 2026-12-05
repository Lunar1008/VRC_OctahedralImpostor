using UnityEngine;

namespace ImpostorSystem.Editor
{
    internal static class ImpostorRadialOutline
    {
        private const int Sectors = 16 + 8 + 4;
        private const int Banks = 5;
        internal const int Rows = Sectors * Banks;

        // Each sector stores a supporting half-plane in capture space, plus clearance to the two
        // tile edges beyond which clamped atlas sampling could extend that half-plane indefinitely.
        internal static Color32[] Build(Color32[] pixels, int grid, int tile, int padding)
        {
            int views = grid * grid;
            var data = new Color32[views * Rows];
            var normals = new Vector2[Sectors];
            int row = 0;
            for (int n = 16; n >= 4; n /= 2)
                for (int i = 0; i < n; i++, row++)
                {
                    float a = Mathf.PI * (0.25f + (2 * i + 1f) / n);
                    normals[row] = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                }

            var spans = new Vector2Int[views * tile];
            for (int view = 0; view < views; view++)
            {
                for (int y = 0; y < tile; y++)
                {
                    int start = (view / grid * tile + y) * grid * tile + view % grid * tile;
                    int lo = tile, hi = -1;
                    for (int x = 0; x < tile; x++)
                        if (pixels[start + x].a != 0)
                        {
                            lo = Mathf.Min(lo, x);
                            hi = x;
                        }
                    spans[view * tile + y] = new Vector2Int(lo, hi);
                }
            }

            for (int view = 0; view < views; view++)
            {
                var support = new float[Rows];
                var clearance = new Vector4[Banks];
                for (int b = 0; b < Banks; b++)
                    clearance[b] = Vector4.one * tile;
                int vx = view % grid, vy = view / grid;
                for (int ty = Mathf.Max(0, vy - 1); ty <= Mathf.Min(grid - 1, vy + 1); ty++)
                for (int tx = Mathf.Max(0, vx - 1); tx <= Mathf.Min(grid - 1, vx + 1); tx++)
                for (int y = 0; y < tile; y++)
                {
                    Vector2Int span = spans[(ty * grid + tx) * tile + y];
                    if (span.y < span.x) continue;
                    int left = span.x + (tx - vx) * tile, right = span.y + 1 + (tx - vx) * tile;
                    int bottom = y + (ty - vy) * tile, top = bottom + 1;
                    int gap = Mathf.Max(Mathf.Max(left - tile, -right), Mathf.Max(bottom - tile, -top));
                    // Filter/compression blocks may straddle tile seams. Bank b includes all
                    // outside samples within 2^b / 16 tile widths, projected onto the tile.
                    int bank = 0;
                    while (bank < Banks - 1 && gap * 16 > (tile << bank)) bank++;
                    left = Mathf.Clamp(left, 0, tile);
                    right = Mathf.Clamp(right, 0, tile);
                    bottom = Mathf.Clamp(bottom, 0, tile);
                    top = Mathf.Clamp(top, 0, tile);
                    clearance[bank] = Vector4.Min(clearance[bank], new Vector4(left, tile - right, bottom, tile - top));
                    for (int j = 0; j < Sectors; j++)
                    {
                        Vector2 n = normals[j];
                        float x = (n.x > 0 ? right + padding : left - padding) * 2f / tile - 1f;
                        float v = (n.y > 0 ? top + padding : bottom - padding) * 2f / tile - 1f;
                        int index = bank * Sectors + j;
                        support[index] = Mathf.Max(support[index], n.x * x + n.y * v);
                    }
                }
                for (int b = 0; b < Banks; b++)
                {
                    if (b > 0) clearance[b] = Vector4.Min(clearance[b], clearance[b - 1]);
                    for (int j = 0; j < Sectors; j++)
                    {
                        int index = b * Sectors + j;
                        if (b > 0) support[index] = Mathf.Max(support[index], support[index - Sectors]);
                        Vector2 n = normals[j];
                        float cx = n.x >= 0f ? clearance[b].y : clearance[b].x;
                        float cy = n.y >= 0f ? clearance[b].w : clearance[b].z;
                        data[index * views + view] = new Color32(
                            (byte)Mathf.CeilToInt(255f * Mathf.Min(1f, support[index] / 2f)),
                            (byte)(255 * cx / tile), (byte)(255 * cy / tile), 255);
                    }
                }
            }
            return data;
        }
    }
}
