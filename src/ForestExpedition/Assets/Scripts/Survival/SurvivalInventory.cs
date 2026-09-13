using System;

namespace ForestExpedition.Survival
{
    /// <summary>Atomic exchanges with a nonnegative, conserved per-item acquisition/spending ledger.</summary>
    public sealed class SurvivalInventory
    {
        public const int Capacity = 80;
        public const int ItemKinds = 7;
        private readonly int[] counts = new int[ItemKinds];
        private readonly long[] acquired = new long[ItemKinds], spent = new long[ItemKinds];
        public int TotalCount { get { int sum = 0; foreach (int count in counts) sum += count; return sum; } }
        public int Count(SurvivalItem item) => counts[Index(item)];
        public long Acquired(SurvivalItem item) => acquired[Index(item)];
        public long Spent(SurvivalItem item) => spent[Index(item)];

        public static SurvivalInventory Starter()
        {
            var result = new SurvivalInventory();
            result.TryExchange(Array.Empty<ItemAmount>(), new[] { new ItemAmount(SurvivalItem.TentKit, 1),
                new ItemAmount(SurvivalItem.FireKit, 1), new ItemAmount(SurvivalItem.Wood, 4), new ItemAmount(SurvivalItem.Ration, 3) });
            // The starter scope is installed: acquisition and installation are recorded even
            // though it currently occupies no space in the pack.
            result.acquired[(int)SurvivalItem.RifleScope] = result.spent[(int)SurvivalItem.RifleScope] = 1;
            return result;
        }

        public bool TryExchange(ItemAmount[] costs, ItemAmount[] rewards)
        {
            if (costs == null || rewards == null) throw new ArgumentNullException("Inventory exchanges need both sides.");
            var outgoing = new int[ItemKinds]; var incoming = new int[ItemKinds];
            Sum(costs, outgoing); Sum(rewards, incoming);
            int total = TotalCount;
            for (int i = 0; i < ItemKinds; i++)
            {
                if (outgoing[i] > counts[i]) return false;
                total += incoming[i] - outgoing[i];
                if (acquired[i] > long.MaxValue - incoming[i] || spent[i] > long.MaxValue - outgoing[i]) return false;
            }
            if (total > Capacity) return false;
            for (int i = 0; i < ItemKinds; i++)
            {
                counts[i] += incoming[i] - outgoing[i]; acquired[i] += incoming[i]; spent[i] += outgoing[i];
            }
            return true;
        }

        public InventoryEntrySnapshot[] CaptureSnapshot()
        {
            var entries = new InventoryEntrySnapshot[ItemKinds];
            for (int i = 0; i < ItemKinds; i++) entries[i] = new InventoryEntrySnapshot
                { Item = (SurvivalItem)i, Count = counts[i], Acquired = acquired[i], Spent = spent[i] };
            return entries;
        }

        public static SurvivalInventory Restore(InventoryEntrySnapshot[] entries)
        {
            if (entries == null || (entries.Length != ItemKinds && entries.Length != ItemKinds - 1)) throw new ArgumentException("Incomplete inventory snapshot.");
            var result = new SurvivalInventory(); var seen = new bool[ItemKinds];
            foreach (InventoryEntrySnapshot entry in entries)
            {
                if (entry == null) throw new ArgumentException("Null inventory entry.");
                int i = Index(entry.Item);
                if (seen[i] || entry.Count < 0 || entry.Count > Capacity || entry.Acquired < 0 || entry.Spent < 0
                    || entry.Spent > entry.Acquired || entry.Acquired - entry.Spent != entry.Count)
                    throw new ArgumentException("Inventory ledger does not balance.");
                seen[i] = true; result.counts[i] = entry.Count; result.acquired[i] = entry.Acquired; result.spent[i] = entry.Spent;
            }
            for (int i = 0; i < ItemKinds - 1; i++)
                if (!seen[i]) throw new ArgumentException("Incomplete inventory snapshot.");
            if (!seen[(int)SurvivalItem.RifleScope])
                result.acquired[(int)SurvivalItem.RifleScope] = result.spent[(int)SurvivalItem.RifleScope] = 1;
            if (result.TotalCount > Capacity) throw new ArgumentException("Inventory exceeds capacity.");
            return result;
        }

        private static void Sum(ItemAmount[] values, int[] totals)
        {
            foreach (ItemAmount value in values)
            {
                if (value.Count <= 0 || value.Count > Capacity) throw new ArgumentOutOfRangeException(nameof(values));
                int i = Index(value.Item); totals[i] = checked(totals[i] + value.Count);
            }
        }
        private static int Index(SurvivalItem item)
        { int index = (int)item; if (index < 0 || index >= ItemKinds) throw new ArgumentOutOfRangeException(nameof(item)); return index; }
    }
}
