namespace Task4.Options;

public class AiOptions
{
    public const string SectionName = "Ai";

    public string ApiUrl { get; set; } = string.Empty;

    public string Model { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 12;

    public double Temperature { get; set; } = 0.2;

    public string ApiKey { get; set; } = string.Empty;
}
