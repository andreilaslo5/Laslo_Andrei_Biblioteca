using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.ML;
using OllamaSharp;
using Scalar.AspNetCore;
using Biblioteca.Api;
using Biblioteca.Data;
using Biblioteca.Models;
using Biblioteca.Services;
var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<LibraryContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("LibraryContext") ?? throw new InvalidOperationException("Connection string 'LibraryContext' not found.")));

// Add services to the container.
builder.Services.AddControllersWithViews();

builder.Services.AddValidation(); // validare automată pentru Minimal API (vezi Api/ValidationFilter.cs)
builder.Services.AddOpenApi();

// Ollama ascultă local, pe portul 11434; numele modelului este cel din ollama list
IChatClient chat = new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2");
builder.Services.AddChatClient(chat);

// Misiunea 3 (Î4): modelul de recomandare antrenat în Biblioteca.ML.Training
builder.Services
    .AddPredictionEnginePool<BookRating, BookRatingPrediction>()
    .FromFile(modelName: "BookRecommender",
              filePath: "MLModels/BookRecommender.zip",
              watchForChanges: true);

// Î5 · Misiunea 4: al doilea pool, pentru clasificatorul de gen antrenat în Biblioteca.ML.Genre
builder.Services.AddPredictionEnginePool<BookText, GenrePrediction>()
    .FromFile(modelName: "GenreClassifier",
              filePath: "MLModels/GenreClassifier.zip", watchForChanges: true);

// Î5 · Misiunea 2: reantrenarea modelului de recomandare din aplicație
builder.Services.AddScoped<RecommenderTrainer>();

// Î6 · Misiunea 2: recomandatorul servit și prin gRPC; logica este una singură, în RecommendationService
builder.Services.AddGrpc();
builder.Services.AddScoped<RecommendationService>();

// Î7 · Misiunea 1: Biblioteca devine server MCP (tool-urile sunt în Mcp/LibraryTools.cs)
builder.Services.AddMcpServer()
    .WithHttpTransport()
    .WithToolsFromAssembly();

// Î8 · Misiunea 2: modelul de embeddings (Ollama) și indexul vectorial (regulament + descrierile cărților)
builder.Services.AddSingleton<IEmbeddingGenerator<string, Embedding<float>>>(
    new OllamaApiClient(new Uri("http://localhost:11434"), "embeddinggemma"));
builder.Services.AddSingleton<DocumentIndex>();

// Î9 · A2: clientul de chat Ollama pentru pagina Întreabă, înregistrat cu cheie
// (fără cheie l-ar înlocui pe IChatClient-ul folosit la /pitch și /ask)
builder.Services.AddKeyedSingleton<IChatClient>("ollama",
    new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2"));

var app = builder.Build();
app.MapGrpcService<RecommenderGrpcService>();
app.MapMcp("/mcp");   // endpoint-ul MCP: http://localhost:5174/mcp
app.MapLibraryApi();

app.MapPost("/api/v2/books/{id:int}/pitch", async (int id, LibraryContext db, IChatClient ai) =>
{
    var b = await db.Book.Include(x => x.Author).Include(x => x.Genre)
        .FirstOrDefaultAsync(x => x.ID == id);
    if (b is null) return Results.NotFound();
    List<ChatMessage> messages =
    [
        new(ChatRole.System, "Ești bibliotecar. Răspunde în română, în cel mult 2 propoziții."),
        new(ChatRole.User, $"Recomandă „{b.Title}” de {b.Author?.FullName} " +
                           $"({b.Genre?.Name}). Descriere: {b.Description}")
    ];
    ChatResponse r = await ai.GetResponseAsync(messages);
    return Results.Ok(new { b.Title, Pitch = r.Text });
});

app.MapGet("/api/v2/ask", async (string q, IChatClient ai) =>
    (await ai.GetResponseAsync(q)).Text);

// Î5 · Misiunea 3 / Î6: recomandări pentru un cititor. Logica (inclusiv regula de rezervă R3, N = 20)
// este în Services/RecommendationService.cs și este folosită și de REST, și de gRPC.
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, RecommendationService recs, CancellationToken ct) =>
{
    var list = await recs.RecommendAsync(id, top ?? 5, ct);
    return TypedResults.Ok(list.Select(r =>
        new RecommendationDto(r.BookId, r.Title, r.Score, r.Fallback)).ToList());
})
.WithTags("Recomandări");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    db.Database.Migrate(); // aplică migrările (înlocuiește Update-Database)
    LibrarySeed.Seed(db);
}

// Î8: construim indexul o singură dată, la pornire (după seed, ca să avem descrierile cărților)
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    var index = app.Services.GetRequiredService<DocumentIndex>();
    await index.BuildAsync(db, Path.Combine(app.Environment.ContentRootPath, "Docs", "regulament.md"));
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();              // /openapi/v1.json
    app.MapScalarApiReference();   // /scalar
}
else
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseAuthorization();

app.MapStaticAssets();

app.MapControllerRoute(
    name: "start",
    pattern: "start",
    defaults: new { controller = "Home", action = "Index" });

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
