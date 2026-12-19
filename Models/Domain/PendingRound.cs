namespace Task4.Models.Domain;

public record PendingRound(
    List<string> Moves,
    string ComputerMove,
    string KeyHex,
    string HmacHex,
    DateTime CreatedAt);
