namespace Task4.Models.Requests;

public record GenerateMoveRequest(List<string>? ExistingMoves, int Count);
