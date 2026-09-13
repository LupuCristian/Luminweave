using System;

namespace ForestExpedition.Player
{
    /// <summary>Detached ammunition data for saves and diagnostic restoration.</summary>
    [Serializable]
    public struct RifleAmmoState
    {
        public int ammunition;
        public int reserve;
        public bool infiniteReserve;

        public RifleAmmoState(int magazine, int stored, bool unlimited)
        { ammunition = magazine; reserve = stored; infiniteReserve = unlimited; }
    }
}
