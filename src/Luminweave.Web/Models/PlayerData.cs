using System.Text.Json.Serialization;
using Luminweave.Core;

namespace Luminweave.Web.Models;

public sealed record GameSettings
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public bool SoundEnabled { get; init; } = true;

    public double Volume { get; init; } = 0.65;

    public bool HapticsEnabled { get; init; } = true;

    public bool ReduceMotion { get; init; }

    public bool HighContrast { get; init; }

    public bool TutorialCompleted { get; init; }
}

public sealed record PlayerProfile
{
    public const int CurrentSchemaVersion = 1;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public int CompletedExpeditions { get; init; }

    public int BestResolvedCount { get; init; }

    public int LongestWave { get; init; }

    public GlyphSignature? Heirloom { get; init; }

    public IReadOnlyList<ArchivedSpecimen> Specimens { get; init; } = [];
}

public sealed record ArchivedSpecimen(
    string Id,
    string Name,
    DateTimeOffset ArchivedAt,
    ulong Seed,
    int ResolvedCount,
    int LargestSpecimen,
    int Perimeter,
    int Holes,
    int LongestWave,
    double HarmonyRatio,
    GlyphSignature Heirloom,
    IReadOnlyList<ArchivedFragment> Fragments,
    ArchivedReplayInputs? ReplayInputs = null)
{
    /// <summary>
    /// False for records created before replay inputs were persisted. Those records can still use
    /// a best-effort reconstruction, but the UI must not promise bit-for-bit replay.
    /// </summary>
    [JsonIgnore]
    public bool HasExactReplay => ReplayInputs?.IsSupported == true;
}

public sealed record ArchivedReplayInputs(
    int SchemaVersion,
    int RulesVersion,
    int RandomAlgorithmVersion,
    GlyphSignature? StartingHeirloom)
{
    public const int CurrentSchemaVersion = 1;

    [JsonIgnore]
    public bool IsSupported =>
        SchemaVersion == CurrentSchemaVersion &&
        RulesVersion == GameRules.RulesVersion &&
        RandomAlgorithmVersion == GameRules.RandomAlgorithmVersion;
}

public sealed record ArchivedFragment(
    int Q,
    int R,
    GlyphSignature Glyphs,
    int Rotation,
    bool IsResolved,
    FragmentKind Kind);

public sealed record SavedExpedition(
    int SchemaVersion,
    ulong Seed,
    GlyphSignature? Heirloom,
    bool IsTutorial,
    IReadOnlyList<PlacementMove> Moves,
    int RulesVersion = 0,
    int RandomAlgorithmVersion = 0,
    string? ExpeditionId = null)
{
    public const int CurrentSchemaVersion = 3;

    [JsonIgnore]
    public bool IsSupported => SchemaVersion switch
    {
        // Schema 1 was created only by rules/generator version 1. Retire it automatically
        // when either algorithm advances instead of silently replaying it differently.
        1 => GameRules.RulesVersion == 1 && GameRules.RandomAlgorithmVersion == 1,
        2 =>
            RulesVersion == GameRules.RulesVersion &&
            RandomAlgorithmVersion == GameRules.RandomAlgorithmVersion,
        CurrentSchemaVersion =>
            RulesVersion == GameRules.RulesVersion &&
            RandomAlgorithmVersion == GameRules.RandomAlgorithmVersion &&
            !string.IsNullOrWhiteSpace(ExpeditionId),
        _ => false
    };
}

public sealed record PlacementMove(int Q, int R, int Rotation);
