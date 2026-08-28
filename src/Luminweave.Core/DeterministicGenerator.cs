namespace Luminweave.Core;

/// <summary>
/// SplitMix64. Its algorithm is pinned by GameRules.RandomAlgorithmVersion so a seed is a durable replay code.
/// </summary>
internal readonly record struct DeterministicRandom(ulong State)
{
    private const ulong Increment = 0x9E3779B97F4A7C15UL;

    public (DeterministicRandom Next, ulong Value) NextUInt64()
    {
        var nextState = unchecked(State + Increment);
        var value = nextState;
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
        value ^= value >> 31;
        return (new DeterministicRandom(nextState), value);
    }

    public (DeterministicRandom Next, int Value) NextInt(int exclusiveMaximum)
    {
        if (exclusiveMaximum <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(exclusiveMaximum));
        }

        var (next, value) = NextUInt64();
        return (next, (int)(value % (uint)exclusiveMaximum));
    }
}

internal static class FragmentGenerator
{
    // The opening set carries abundant resonance edges. It makes a first bloom around turns 4-6
    // likely while still leaving rotation and position as meaningful player choices.
    private static readonly int[][] OpeningPatterns =
    [
        [0, 0, 1, 0, -1, 2],
        [0, 1, 0, 0, 2, -1],
        [0, 0, 0, 1, -1, 0],
        [0, 2, 0, 0, 1, 0],
        [0, 0, 1, 0, 0, 2],
        [0, 1, 0, 2, 0, 0]
    ];

    public static (DeterministicRandom Random, Fragment Fragment) Draw(
        DeterministicRandom random,
        ulong seed,
        int index,
        GlyphFamily resonanceFamily)
    {
        var secondary = NextFamily(resonanceFamily);
        var tertiary = NextFamily(secondary);
        GlyphFamily[] glyphs;

        if (index < OpeningPatterns.Length)
        {
            glyphs = OpeningPatterns[index]
                .Select(code => code switch
                {
                    -1 => GlyphFamily.None,
                    0 => resonanceFamily,
                    1 => secondary,
                    _ => tertiary
                })
                .ToArray();
        }
        else
        {
            glyphs = new GlyphFamily[6];
            for (var side = 0; side < glyphs.Length; side++)
            {
                (random, var roll) = random.NextInt(100);
                glyphs[side] = roll switch
                {
                    < 12 => GlyphFamily.None,
                    < 48 => resonanceFamily,
                    < 74 => secondary,
                    _ => tertiary
                };
            }

            // Every fragment offers at least two live decisions.
            if (glyphs.Count(glyph => glyph != GlyphFamily.None) < 2)
            {
                glyphs[0] = resonanceFamily;
                glyphs[3] = secondary;
            }
        }

        // Rotate the printed signature without consuming a separate mutable bag.
        (random, var rotation) = random.NextInt(6);
        var signature = new GlyphSignature(
            glyphs[0], glyphs[1], glyphs[2], glyphs[3], glyphs[4], glyphs[5])
            .RotateClockwise(rotation);
        var id = $"LW{GameRules.RulesVersion}-{seed:X16}-{index:D2}";
        return (random, new Fragment(id, signature));
    }

    public static GlyphFamily ResonanceFromSeed(ulong seed) =>
        (GlyphFamily)(1 + (seed % 3));

    public static GlyphFamily ResonanceFromSignature(GlyphSignature signature)
    {
        var families = new[] { GlyphFamily.Petal, GlyphFamily.Wave, GlyphFamily.Spark };
        return families
            .OrderByDescending(signature.Count)
            .ThenBy(family => family)
            .First();
    }

    private static GlyphFamily NextFamily(GlyphFamily family) => family switch
    {
        GlyphFamily.Petal => GlyphFamily.Wave,
        GlyphFamily.Wave => GlyphFamily.Spark,
        _ => GlyphFamily.Petal
    };
}
