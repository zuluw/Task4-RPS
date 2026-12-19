using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using Task4.Options;

namespace Task4.Services;

public class HelpBotService
{
    private const int MinimumMovesForComparison = 2;

    private const int MinimumFuzzyLength = 4;

    private const int MaxFuzzyDistance = 1;

    private const int HalvingDivisor = 2;

    private readonly IHttpClientFactory _httpClientFactory;

    private readonly AiOptions _options;

    private readonly ILogger<HelpBotService> _logger;

    public HelpBotService(
        IHttpClientFactory httpClientFactory,
        IOptions<AiOptions> aiOptions,
        ILogger<HelpBotService> logger)
    {
        _httpClientFactory = httpClientFactory;
        _options = aiOptions.Value;
        _logger = logger;
    }

    public async Task<string> AnswerQuestionAsync(string question, IReadOnlyList<string> moves)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return "Ask about matchups, rules, or strategy.";
        }
        string? externalReply = await TryAskExternalAiAsync(question, moves);
        if (!string.IsNullOrWhiteSpace(externalReply))
        {
            return externalReply;
        }
        return AnswerWithLocalEngine(question, moves);
    }

    private async Task<string?> TryAskExternalAiAsync(string question, IReadOnlyList<string> moves)
    {
        if (string.IsNullOrWhiteSpace(_options.ApiKey) || string.IsNullOrWhiteSpace(_options.ApiUrl))
        {
            return null;
        }
        try
        {
            using var client = _httpClientFactory.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
            using var requestMessage = BuildAiRequest(question, moves);
            using var response = await client.SendAsync(requestMessage);
            if (!response.IsSuccessStatusCode)
            {
                string errorBody = await response.Content.ReadAsStringAsync();
                _logger.LogWarning("AI provider returned {StatusCode}: {Body}", response.StatusCode, errorBody);
                return null;
            }
            return await ExtractReplyContentAsync(response);
        }
        catch (Exception exception)
        {
            _logger.LogWarning(exception, "Failed to query external AI provider.");
            return null;
        }
    }

    private HttpRequestMessage BuildAiRequest(string question, IReadOnlyList<string> moves)
    {
        var requestMessage = new HttpRequestMessage(HttpMethod.Post, _options.ApiUrl);
        requestMessage.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _options.ApiKey);
        requestMessage.Content = JsonContent.Create(new
        {
            model = _options.Model,
            messages = new[]
            {
                new { role = "system", content = BuildSystemPrompt(moves) },
                new { role = "user", content = question }
            },
            temperature = _options.Temperature
        });
        return requestMessage;
    }

    private static async Task<string?> ExtractReplyContentAsync(HttpResponseMessage response)
    {
        using var stream = await response.Content.ReadAsStreamAsync();
        using var document = await JsonDocument.ParseAsync(stream);
        if (!document.RootElement.TryGetProperty("choices", out var choices) || choices.GetArrayLength() == 0)
        {
            return null;
        }
        return choices[0]
            .GetProperty("message")
            .GetProperty("content")
            .GetString()?
            .Trim();
    }

    private static string BuildSystemPrompt(IReadOnlyList<string> moves)
    {
        string rulesDescription = BuildRulesDescription(moves);
        return
            "You are a concise help bot for a generalized non-transitive Rock-Paper-Scissors web game. " +
            "Answer ONLY questions about this game using the active rules below, in under 3 plain sentences. " +
            "If asked about unrelated topics, briefly decline and offer to explain the game rules. " +
            "Active moves order: " + string.Join(", ", moves) + ". " +
            "Exact rules: " + rulesDescription + " " +
            "Fairness: server picks uniformly at random and commits with HMAC-SHA256(key, computerMove) before player clicks.";
    }

    private static string BuildRulesDescription(IReadOnlyList<string> moves)
    {
        var builder = new StringBuilder();
        int count = moves.Count;
        int half = (count - 1) / HalvingDivisor;
        for (int index = 0; index < count; index++)
        {
            var beats = new List<string>();
            for (int offset = 1; offset <= half; offset++)
            {
                int targetIndex = (index - offset + count) % count;
                beats.Add(moves[targetIndex]);
            }
            builder.Append($"{moves[index]} beats [{string.Join(", ", beats)}]; ");
        }
        return builder.ToString().Trim();
    }

    private static string AnswerWithLocalEngine(string question, IReadOnlyList<string> moves)
    {
        string normalizedQuestion = question.Trim().ToLowerInvariant();
        if (Regex.IsMatch(normalizedQuestion, @"\b(strateg|optimal|best|odds|chance|tip|tactic)\b"))
        {
            int half = (moves.Count - 1) / HalvingDivisor;
            return $"All {moves.Count} moves are symmetric: each beats {half} and loses to {half}. " +
                   $"With a uniform random computer choice, the optimal strategy is choosing randomly with 1/{moves.Count} probability.";
        }
        if (Regex.IsMatch(normalizedQuestion, @"\b(hmac|fair|cheat|verify|proof|key|hash)\b"))
        {
            return "Before you move, the server generates a random key and shows HMAC-SHA256(key, computerMove). " +
                   "After you move, it reveals computerMove and key so you can verify the hash matches.";
        }
        var mentioned = FindMentionedMoves(normalizedQuestion, moves);
        if (mentioned.Count >= MinimumMovesForComparison)
        {
            return AnswerTwoMovesQuestion(normalizedQuestion, moves, mentioned[0], mentioned[1]);
        }
        if (mentioned.Count == 1)
        {
            return AnswerSingleMoveQuestion(normalizedQuestion, moves, mentioned[0]);
        }
        return BuildFallbackOverview(moves);
    }

    private static string AnswerTwoMovesQuestion(
        string normalizedQuestion,
        IReadOnlyList<string> moves,
        (int Index, string Name) firstMove,
        (int Index, string Name) secondMove)
    {
        string outcome = GameService.GetOutcome(moves, firstMove.Index, secondMove.Index);
        if (outcome == "Draw")
        {
            return $"{firstMove.Name} vs {secondMove.Name} is a Draw.";
        }
        bool asksLose = Regex.IsMatch(normalizedQuestion, @"\b(lose|weak|beaten by|defeated by)\b");
        if (asksLose)
        {
            return outcome == "Lose"
                ? $"Yes, {firstMove.Name} loses to {secondMove.Name}."
                : $"No, {firstMove.Name} beats {secondMove.Name}.";
        }
        return outcome == "Win"
            ? $"Yes, {firstMove.Name} beats {secondMove.Name}."
            : $"No, {secondMove.Name} beats {firstMove.Name}.";
    }

    private static string AnswerSingleMoveQuestion(
        string normalizedQuestion,
        IReadOnlyList<string> moves,
        (int Index, string Name) targetMove)
    {
        var beatsTarget = new List<string>();
        var losesToTarget = new List<string>();
        for (int index = 0; index < moves.Count; index++)
        {
            if (index == targetMove.Index)
            {
                continue;
            }
            if (GameService.GetOutcome(moves, index, targetMove.Index) == "Win")
            {
                beatsTarget.Add(moves[index]);
            }
            else
            {
                losesToTarget.Add(moves[index]);
            }
        }
        string escapedName = Regex.Escape(targetMove.Name.ToLowerInvariant());
        bool asksWhatTargetBeats = Regex.IsMatch(normalizedQuestion, $@"\bdoes\s+{escapedName}\s+(beat|win|defeat)\b")
                                   || Regex.IsMatch(normalizedQuestion, @"\b(lose to|loses to)\b");
        if (asksWhatTargetBeats)
        {
            return $"{targetMove.Name} beats: {string.Join(", ", losesToTarget)}.";
        }
        return $"Wins against {targetMove.Name}: {string.Join(", ", beatsTarget)}. ({targetMove.Name} beats: {string.Join(", ", losesToTarget)}.)";
    }

    private static string BuildFallbackOverview(IReadOnlyList<string> moves)
    {
        int halfCount = (moves.Count - 1) / HalvingDivisor;
        return $"Moves ({moves.Count}): {string.Join(" -> ", moves)}. Each move beats {halfCount} others. " +
               $"Try: \"What wins against {moves[0]}?\", \"Does {moves[1]} beat {moves[0]}?\", or \"Best strategy?\"";
    }

    private static List<(int Index, string Name)> FindMentionedMoves(string lowerQuestion, IReadOnlyList<string> moves)
    {
        var matches = new List<(int Position, int Index, string Name)>();
        string[] words = Regex.Matches(lowerQuestion, @"[a-z0-9]+").Select(match => match.Value).ToArray();
        for (int index = 0; index < moves.Count; index++)
        {
            string lowerMove = moves[index].ToLowerInvariant();
            var exactMatch = Regex.Match(lowerQuestion, $@"\b{Regex.Escape(lowerMove)}\b");
            if (exactMatch.Success)
            {
                matches.Add((exactMatch.Index, index, moves[index]));
                continue;
            }
            if (lowerMove.Length < MinimumFuzzyLength)
            {
                continue;
            }
            foreach (var word in words)
            {
                if (CalculateLevenshteinDistance(word, lowerMove) <= MaxFuzzyDistance)
                {
                    matches.Add((lowerQuestion.IndexOf(word, StringComparison.Ordinal), index, moves[index]));
                    break;
                }
            }
        }
        return matches
            .OrderBy(item => item.Position)
            .Select(item => (item.Index, item.Name))
            .Distinct()
            .ToList();
    }

    private static int CalculateLevenshteinDistance(string source, string target)
    {
        int[,] distances = new int[source.Length + 1, target.Length + 1];
        for (int row = 0; row <= source.Length; row++)
        {
            distances[row, 0] = row;
        }
        for (int column = 0; column <= target.Length; column++)
        {
            distances[0, column] = column;
        }
        for (int row = 1; row <= source.Length; row++)
        {
            for (int column = 1; column <= target.Length; column++)
            {
                int cost = source[row - 1] == target[column - 1] ? 0 : 1;
                int deleteCost = distances[row - 1, column] + 1;
                int insertCost = distances[row, column - 1] + 1;
                int substituteCost = distances[row - 1, column - 1] + cost;
                distances[row, column] = Math.Min(Math.Min(deleteCost, insertCost), substituteCost);
            }
        }
        return distances[source.Length, target.Length];
    }
}
