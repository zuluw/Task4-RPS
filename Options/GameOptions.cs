namespace Task4.Options;

public class GameOptions
{
    public const string SectionName = "Game";

    public string[] DefaultMoves { get; set; } = [];

    public int MinimumMovesCount { get; set; } = 3;

    public int SecretKeySizeBytes { get; set; } = 32;

    public int MaxCachedRounds { get; set; } = 500;

    public int RoundExpirationHours { get; set; } = 1;

    public int MaxNameGenerationAttempts { get; set; } = 50;

    public int MinRandomSuffix { get; set; } = 10;

    public int MaxRandomSuffix { get; set; } = 999;

    public int DefaultGeneratedCount { get; set; } = 1;

    public int MaxGeneratedCount { get; set; } = 10;

    public string Locale { get; set; } = "en";
}
