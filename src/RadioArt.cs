using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using TaleWorlds.Engine.GauntletUI;
using TaleWorlds.Library;
using TaleWorlds.TwoDimension;
using NativeTexture = TaleWorlds.Engine.Texture;

namespace BannerlordRadio
{
    internal sealed class RadioArt
    {
        private readonly string _directory;
        private readonly Dictionary<string, RadioSprite> _sprites = new Dictionary<string, RadioSprite>();
        private NativeTexture _atlas;

        internal RadioArt(string directory) => _directory = directory;

        internal void Register()
        {
            if (_atlas == null)
                LoadAtlas();

            var sprites = UIResourceManager.SpriteData.Sprites;
            foreach (var entry in _sprites)
                sprites[entry.Key] = entry.Value;
        }

        private void LoadAtlas()
        {
            // The engine gives anonymous textures the same render identity. One atlas
            // keeps that identity unique and lets each sprite use its own UV rectangle.
            _atlas = NativeTexture.CreateFromMemory(File.ReadAllBytes(Path.Combine(_directory, "RadioAtlas.png")));
            if (_atlas == null || _atlas.Width < 1 || _atlas.Height < 1)
                throw new InvalidDataException("Radyo doku atlası yüklenemedi.");

            var texture = new Texture(new EngineTexture(_atlas));
            foreach (string line in File.ReadLines(Path.Combine(_directory, "RadioAtlas.txt")))
            {
                string[] fields = line.Split(',');
                int x = int.Parse(fields[1], CultureInfo.InvariantCulture);
                int y = int.Parse(fields[2], CultureInfo.InvariantCulture);
                int width = int.Parse(fields[3], CultureInfo.InvariantCulture);
                int height = int.Parse(fields[4], CultureInfo.InvariantCulture);
                string name = "BannerlordRadio." + fields[0];
                _sprites.Add(name, new RadioSprite(name, texture, x, y, width, height));
            }
        }

        internal void Release()
        {
            var sprites = UIResourceManager.SpriteData?.Sprites;
            foreach (var entry in _sprites)
            {
                if (sprites != null && sprites.TryGetValue(entry.Key, out var installed) && installed == entry.Value)
                    sprites.Remove(entry.Key);
            }
            _sprites.Clear();
            _atlas?.Release();
            _atlas = null;
        }

        private sealed class RadioSprite : Sprite
        {
            private readonly Vec2 _min;
            private readonly Vec2 _max;
            public override Texture Texture { get; }

            internal RadioSprite(string name, Texture texture, int x, int y, int width, int height)
                : base(name, width, height, Slice(name))
            {
                Texture = texture;
                _min = new Vec2((float)x / texture.Width, (float)y / texture.Height);
                _max = new Vec2((float)(x + width) / texture.Width, (float)(y + height) / texture.Height);
            }

            public override Vec2 GetMinUvs() => _min;
            public override Vec2 GetMaxUvs() => _max;

            private static SpriteNinePatchParameters Slice(string name) =>
                name.EndsWith(".Plate", StringComparison.Ordinal) || name.EndsWith(".Selected", StringComparison.Ordinal)
                    ? new SpriteNinePatchParameters(18, 18, 15, 15)
                    : SpriteNinePatchParameters.Empty;
        }
    }
}
