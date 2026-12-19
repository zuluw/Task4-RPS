using Task4.Models.Requests;
using Task4.Models.Responses;
using Task4.Services;

namespace Task4.Endpoints;

public static class GameEndpoints
{
    public static void MapGameEndpoints(this WebApplication application)
    {
        application.MapGet("/api/config", (GameService gameService) =>
        {
            return Results.Ok(new ConfigResponse(gameService.DefaultMoves));
        });

        application.MapPost("/api/moves/generate", (GenerateMoveRequest request, GameService gameService) =>
        {
            var names = gameService.GenerateMoveNames(request.ExistingMoves, request.Count);
            return Results.Ok(new GeneratedMovesResponse(names));
        });

        application.MapPost("/api/round/start", (StartRoundRequest request, GameService gameService) =>
        {
            if (!gameService.TryValidateMoves(request.Moves, out var cleanMoves, out var error))
            {
                return Results.BadRequest(new ErrorResponse(error));
            }
            return Results.Ok(gameService.StartRound(cleanMoves));
        });

        application.MapPost("/api/round/play", (PlayRoundRequest request, GameService gameService) =>
        {
            if (string.IsNullOrWhiteSpace(request.RoundId) || string.IsNullOrWhiteSpace(request.PlayerMove))
            {
                return Results.BadRequest(new ErrorResponse("RoundId and playerMove are required."));
            }
            if (!gameService.TryPlayRound(request.RoundId, request.PlayerMove, out var result, out var error))
            {
                return Results.BadRequest(new ErrorResponse(error));
            }
            return Results.Ok(result);
        });

        application.MapPost("/api/bot/ask", async (BotQuestionRequest request, GameService gameService, HelpBotService helpBotService) =>
        {
            if (!gameService.TryValidateMoves(request.Moves, out var cleanMoves, out var error))
            {
                return Results.BadRequest(new ErrorResponse(error));
            }
            string answer = await helpBotService.AnswerQuestionAsync(request.Question ?? string.Empty, cleanMoves);
            return Results.Ok(new HelpBotResponse(answer));
        });
    }
}
