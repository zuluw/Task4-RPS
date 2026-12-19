namespace Task4.Models.Responses;

public record PlayResultResponse(
    string PlayerMove,
    string ComputerMove,
    string Result,
    string Key,
    string Hmac);
