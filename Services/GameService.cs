using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using Bogus;
using Microsoft.Extensions.Options;
using Task4.Models.Domain;
using Task4.Models.Responses;
using Task4.Options;

namespace Task4.Services;

public class GameService
{
    private const int EvenDivisor = 2;

    private const int NotFoundIndex = -1;

    private const int ColorSourceIndex = 0;

    private const int MaterialSourceIndex = 1;

    private const int HackerNounSourceIndex = 2;

    private const int NameSourceIndex = 3;

    private const int NameSourcesCount = 4;

    private readonly GameOptions _options;

    private readonly ConcurrentDictionary<string, PendingRound> _rounds = new();

    private readonly Faker _faker;

    private readonly object _fakerLock = new();

    public GameService(IOptions<GameOptions> gameOptions)
    {
        _options = gameOptions.Value;
        _faker = new Faker(_options.Locale);
    }

    public IReadOnlyList<string> DefaultMoves => _options.DefaultMoves;

    public bool TryValidateMoves(IEnumerable<string>? rawMoves, out List<string> cleanMoves, out string error)
    {
        cleanMoves = [];
        error = string.Empty;
        if (rawMoves is null)
        {
            error = "Moves list is required.";
            return false;
        }
        if (!TryNormalizeUniqueMoves(rawMoves, cleanMoves, out error))
        {
            return false;
        }
        if (cleanMoves.Count < _options.MinimumMovesCount || cleanMoves.Count % EvenDivisor == 0)
        {
            error = $"Number of moves must be an odd number >= {_options.MinimumMovesCount}.";
            return false;
        }
        return true;
    }

    public static string GetOutcome(IReadOnlyList<string> moves, int playerIndex, int computerIndex)
    {
        if (playerIndex == computerIndex)
        {
            return "Draw";
        }
        int count = moves.Count;
        int half = (count - 1) / EvenDivisor;
        int difference = (playerIndex - computerIndex + count) % count;
        return difference <= half ? "Win" : "Lose";
    }

    public List<string> GenerateMoveNames(IEnumerable<string>? existingMoves, int count)
    {
        int targetCount = Math.Clamp(count, _options.DefaultGeneratedCount, _options.MaxGeneratedCount);
        var usedNames = BuildUsedNamesSet(existingMoves);
        var generated = new List<string>();
        lock (_fakerLock)
        {
            for (int index = 0; index < targetCount; index++)
            {
                string candidate = PickUniqueCandidate(usedNames);
                usedNames.Add(candidate);
                generated.Add(candidate);
            }
        }
        return generated;
    }

    public StartRoundResponse StartRound(List<string> moves)
    {
        CleanupOldRounds();
        int computerIndex = RandomNumberGenerator.GetInt32(moves.Count);
        string computerMove = moves[computerIndex];
        byte[] keyBytes = RandomNumberGenerator.GetBytes(_options.SecretKeySizeBytes);
        string keyHex = Convert.ToHexString(keyBytes).ToLowerInvariant();
        string hmacHex = ComputeHmacSha256(keyHex, computerMove);
        string roundId = Guid.NewGuid().ToString("N");
        _rounds[roundId] = new PendingRound(moves, computerMove, keyHex, hmacHex, DateTime.UtcNow);
        return new StartRoundResponse(roundId, hmacHex);
    }

    public bool TryPlayRound(string roundId, string playerMove, out PlayResultResponse? result, out string error)
    {
        result = null;
        error = string.Empty;
        if (!_rounds.TryRemove(roundId, out var round))
        {
            error = "Round not found or already finished. Please start a new round.";
            return false;
        }
        int playerIndex = round.Moves.FindIndex(move => string.Equals(move, playerMove, StringComparison.OrdinalIgnoreCase));
        int computerIndex = round.Moves.FindIndex(move => string.Equals(move, round.ComputerMove, StringComparison.OrdinalIgnoreCase));
        if (playerIndex == NotFoundIndex)
        {
            error = $"Unknown move '{playerMove}'.";
            return false;
        }
        string outcome = GetOutcome(round.Moves, playerIndex, computerIndex);
        result = new PlayResultResponse(round.Moves[playerIndex], round.ComputerMove, outcome, round.KeyHex, round.HmacHex);
        return true;
    }

    private static bool TryNormalizeUniqueMoves(IEnumerable<string> rawMoves, List<string> cleanMoves, out string error)
    {
        error = string.Empty;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var rawMove in rawMoves)
        {
            var name = (rawMove ?? string.Empty).Trim();
            if (string.IsNullOrEmpty(name))
            {
                error = "Move names cannot be empty.";
                return false;
            }
            if (!seen.Add(name))
            {
                error = $"Duplicate move name: '{name}'.";
                return false;
            }
            cleanMoves.Add(name);
        }
        return true;
    }

    private static HashSet<string> BuildUsedNamesSet(IEnumerable<string>? existingMoves)
    {
        var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (existingMoves is null)
        {
            return usedNames;
        }
        foreach (var existingMove in existingMoves)
        {
            string trimmed = (existingMove ?? string.Empty).Trim();
            if (!string.IsNullOrEmpty(trimmed))
            {
                usedNames.Add(trimmed);
            }
        }
        return usedNames;
    }

    private string PickUniqueCandidate(HashSet<string> usedNames)
    {
        for (int attempt = 0; attempt < _options.MaxNameGenerationAttempts; attempt++)
        {
            string candidate = FormatSingleWord(DrawWordFromFaker());
            if (!string.IsNullOrEmpty(candidate) && !usedNames.Contains(candidate))
            {
                return candidate;
            }
        }
        string fallbackBase = FormatSingleWord(_faker.Name.FirstName());
        return $"{fallbackBase}{RandomNumberGenerator.GetInt32(_options.MinRandomSuffix, _options.MaxRandomSuffix)}";
    }

    private string DrawWordFromFaker()
    {
        int source = RandomNumberGenerator.GetInt32(NameSourcesCount);
        return source switch
        {
            ColorSourceIndex => _faker.Commerce.Color(),
            MaterialSourceIndex => _faker.Commerce.ProductMaterial(),
            HackerNounSourceIndex => _faker.Hacker.Noun(),
            NameSourceIndex => _faker.Name.FirstName(),
            _ => _faker.Lorem.Word()
        };
    }

    private static string FormatSingleWord(string rawWord)
    {
        string firstToken = rawWord.Trim().Split(' ')[0];
        var lettersOnly = new string(firstToken.Where(char.IsAsciiLetter).ToArray());
        if (string.IsNullOrEmpty(lettersOnly))
        {
            return string.Empty;
        }
        return char.ToUpperInvariant(lettersOnly[0]) + lettersOnly[1..].ToLowerInvariant();
    }

    private static string ComputeHmacSha256(string key, string message)
    {
        byte[] keyBytes = Encoding.UTF8.GetBytes(key);
        byte[] messageBytes = Encoding.UTF8.GetBytes(message);
        byte[] hash = HMACSHA256.HashData(keyBytes, messageBytes);
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    private void CleanupOldRounds()
    {
        if (_rounds.Count < _options.MaxCachedRounds)
        {
            return;
        }
        var cutoff = DateTime.UtcNow.AddHours(-_options.RoundExpirationHours);
        foreach (var entry in _rounds)
        {
            if (entry.Value.CreatedAt < cutoff)
            {
                _rounds.TryRemove(entry.Key, out _);
            }
        }
    }
}
