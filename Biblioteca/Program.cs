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

var app = builder.Build();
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

// Î5 · Misiunea 3: recomandări pentru un cititor, cu regulă de rezervă pentru cold start
// ?rule=R1|R2|R3 permite compararea regulilor; implicit R3 (regula aleasă)
app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, string? rule, LibraryContext db,
           PredictionEnginePool<BookRating, BookRatingPrediction> pool) =>
{
    var n = Math.Clamp(top ?? 5, 1, 20);
    var rated = await db.Rating.Where(r => r.ReaderId == id)
        .Select(r => r.BookID).ToListAsync();

    var candidates = await db.Book.AsNoTracking()
        .Where(b => !rated.Contains(b.ID))
        .Select(b => new { b.ID, b.Title }).ToListAsync();

    var recs = candidates
        .Select(b => new RecommendationDto(b.ID, b.Title,
            pool.Predict("BookRecommender",
                new BookRating { UserId = id, BookId = b.ID }).Score, false))
        .Where(r => !float.IsNaN(r.Score))
        .OrderByDescending(r => r.Score)
        .Take(n).ToList();

    if (recs.Count == 0) // cold start: regula echipei
    {
        const int minRatings = 20; // pragul N pentru R3
        var chosen = (rule ?? "R3").ToUpperInvariant();

        var stats = from r in db.Rating
                    group r by r.BookID into g
                    select new { BookId = g.Key, Count = g.Count(), Avg = g.Average(x => (double)x.Stars) };
        var books = from s in stats
                    join b in db.Book on s.BookId equals b.ID
                    where !rated.Contains(b.ID)
                    select new { b.ID, b.Title, s.Count, s.Avg };

        books = chosen switch
        {
            // R1 · cărțile cu cele mai multe evaluări
            "R1" => books.OrderByDescending(x => x.Count).ThenBy(x => x.ID),
            // R2 · cea mai mare medie a notelor, fără prag
            "R2" => books.OrderByDescending(x => x.Avg).ThenBy(x => x.ID),
            // R3 · cea mai mare medie, doar pentru cărțile cu minimum N evaluări
            _ => books.Where(x => x.Count >= minRatings)
                      .OrderByDescending(x => x.Avg).ThenBy(x => x.ID)
        };

        var list = await books.Take(n).ToListAsync();
        recs = list.Select(x => new RecommendationDto(x.ID, x.Title,
            chosen == "R1" ? x.Count : (float)Math.Round(x.Avg, 2), true)).ToList();
    }

    return TypedResults.Ok(recs);
})
.WithTags("Recomandări");

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    db.Database.Migrate(); // aplică migrările (înlocuiește Update-Database)
    LibrarySeed.Seed(db);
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
