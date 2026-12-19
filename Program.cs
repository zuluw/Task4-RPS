using Task4.Endpoints;
using Task4.Options;
using Task4.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<GameOptions>(builder.Configuration.GetSection(GameOptions.SectionName));
builder.Services.Configure<AiOptions>(builder.Configuration.GetSection(AiOptions.SectionName));
builder.Services.AddHttpClient();
builder.Services.AddSingleton<GameService>();
builder.Services.AddSingleton<HelpBotService>();

var application = builder.Build();

application.UseDefaultFiles();
application.UseStaticFiles();

application.MapGameEndpoints();

string? port = Environment.GetEnvironmentVariable("PORT");
if (!string.IsNullOrEmpty(port))
{
    application.Run($"http://0.0.0.0:{port}");
}
else
{
    application.Run();
}
