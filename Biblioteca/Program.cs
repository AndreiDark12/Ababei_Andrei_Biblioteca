using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Biblioteca.Data;
using Biblioteca.Api;
using Scalar.AspNetCore;
using Microsoft.Extensions.AI;
using OllamaSharp;
using Microsoft.Extensions.ML;
using Biblioteca.Models;
using Biblioteca.Services;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<LibraryContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("LibraryContext") ?? throw new InvalidOperationException("Connection string 'LibraryContext' not found.")));

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddScoped<RecommenderTrainer>();
builder.Services.AddValidation();   // validare automată pentru Minimal API
builder.Services.AddOpenApi();

// Ollama ascultă local, pe portul 11434; numele modelului este cel din ollama list
IChatClient chat = new OllamaApiClient(new Uri("http://localhost:11434"), "llama3.2");
builder.Services.AddChatClient(chat);

// Modelul ML.NET de recomandări (antrenat în Biblioteca.ML.Training)
builder.Services
    .AddPredictionEnginePool<BookRating, BookRatingPrediction>()
    .FromFile(modelName: "BookRecommender",
              filePath: "MLModels/BookRecommender.zip",
              watchForChanges: true);

builder.Services
    .AddPredictionEnginePool<BookText, GenrePrediction>()
    .FromFile(modelName: "GenreClassifier",
              filePath: "MLModels/GenreClassifier.zip",
              watchForChanges: true);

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

app.MapGet("/api/v2/readers/{id:int}/recommendations",
    async (int id, int? top, LibraryContext db,
           PredictionEnginePool<BookRating, BookRatingPrediction> pool) =>
    {
        var take = Math.Clamp(top ?? 5, 1, 20);

        var ratedBookIds = await db.Rating
            .Where(r => r.ReaderId == id)
            .Select(r => r.BookID)
            .ToListAsync();

        var candidates = await db.Book.AsNoTracking()
            .Where(book => !ratedBookIds.Contains(book.ID))
            .Select(book => new { book.ID, book.Title })
            .ToListAsync();

        var recommendations = candidates
            .Select(book => new RecommendationDto(book.ID, book.Title,
                pool.Predict("BookRecommender", new BookRating
                {
                    UserId = id,
                    BookId = book.ID
                }).Score, false))
            .Where(recommendation => !float.IsNaN(recommendation.Score))
            .OrderByDescending(recommendation => recommendation.Score)
            .Take(take)
            .ToList();

        if (recommendations.Count == 0)
        {
            var ratingStats = await db.Rating.AsNoTracking()
                .GroupBy(rating => rating.BookID)
                .Select(group => new
                {
                    BookId = group.Key,
                    Count = group.Count(),
                    Average = group.Average(rating => (double)rating.Stars)
                })
                .ToDictionaryAsync(stat => stat.BookId);

            recommendations = candidates
                .Where(book => ratingStats.TryGetValue(book.ID, out var stat) && stat.Count >= 2)
                .Select(book => new RecommendationDto(book.ID, book.Title,
                    (float)ratingStats[book.ID].Average, true))
                .OrderByDescending(recommendation => recommendation.Score)
                .Take(take)
                .ToList();
        }

        return TypedResults.Ok(recommendations);
    })
    .WithTags("Recomandări");

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();               // /openapi/v1.json
    app.MapScalarApiReference();    // /scalar
}

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<LibraryContext>();
    db.Database.Migrate();
    LibrarySeed.Seed(db);
}

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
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
