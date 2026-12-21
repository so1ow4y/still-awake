using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace StillAwake
{
    // Tools/hitmaps.py packs one bit per sample, bottom row first. Both picking and
    // highlighting use this data, so the room artwork never needs a readable texture.
    public sealed class HitMap
    {
        static Dictionary<string, HitMap> maps;
        readonly byte[] bits;
        readonly int width, height;
        public readonly PxRect Area;
        Sprite sprite;

        HitMap(BinaryReader input)
        {
            Area = new PxRect(input.ReadSingle(), input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
            width = input.ReadUInt16();
            height = input.ReadUInt16();
            bits = input.ReadBytes((width * height + 7) / 8);
        }

        public static HitMap Find(string frame, string id)
        {
            if (maps == null)
            {
                maps = new Dictionary<string, HitMap>();
                var data = Resources.Load<TextAsset>("Rooms/hitmaps");
                using var input = new BinaryReader(new MemoryStream(data.bytes));
                while (input.BaseStream.Position < input.BaseStream.Length)
                    maps.Add(input.ReadString(), new HitMap(input));
            }
            maps.TryGetValue(frame + "/" + id, out var result);
            return result;
        }

        bool Solid(int index) => (bits[index >> 3] & (1 << (index & 7))) != 0;

        public bool Contains(Vector2 uv)
        {
            int x = Mathf.FloorToInt(uv.x * width);
            int y = Mathf.FloorToInt(uv.y * height);
            return x >= 0 && y >= 0 && x < width && y < height && Solid(y * width + x);
        }

        public Sprite Highlight()
        {
            if (sprite != null) return sprite;
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, false)
                { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            var pixels = new Color32[width * height];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32(255, 255, 255, Solid(i) ? (byte)255 : (byte)0);
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            sprite = Sprite.Create(texture, new Rect(0, 0, width, height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect);
            return sprite;
        }
    }
}
