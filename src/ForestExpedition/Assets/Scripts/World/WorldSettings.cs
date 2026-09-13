using System;

namespace ForestExpedition.World
{
    [Serializable]
    public sealed class WorldSettings
    {
        public int Seed = 18427;
        public int ChunkSize = 96;
        public int HeightResolution = 65;
        public int TextureResolution = 64;
        public int ViewRadius = 3;
        public float TerrainBase = -20f;
        public float TerrainHeight = 80f;
        public float TreeSpacing = 8f;
        public float GrassSpacing = 2.4f;
        public float RebaseDistance = 768f;
    }
}
