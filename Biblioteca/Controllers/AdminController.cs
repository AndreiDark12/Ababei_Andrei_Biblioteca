using Biblioteca.Data;
using Biblioteca.Models;
using Biblioteca.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Biblioteca.Controllers;

public class AdminController(
    LibraryContext db,
    RecommenderTrainer trainer,
    ILogger<AdminController> logger) : Controller
{
    public async Task<IActionResult> Index()
    {
        ViewBag.Ratings = await db.Rating.CountAsync();
        return View();
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportRatings(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            TempData["Msg"] = "Alegeți un fișier CSV.";
            return RedirectToAction(nameof(Index));
        }

        var ratings = new List<Rating>();
        using var reader = new StreamReader(file.OpenReadStream());
        await reader.ReadLineAsync(); // Sărim antetul.
        string? line;
        while ((line = await reader.ReadLineAsync()) is not null)
        {
            var parts = line.Split(',');
            if (parts.Length < 3 ||
                !int.TryParse(parts[0], out var readerId) ||
                !int.TryParse(parts[1], out var bookId) ||
                !int.TryParse(parts[2], out var stars))
            {
                continue;
            }

            ratings.Add(new Rating
            {
                ReaderId = readerId,
                BookID = bookId,
                Stars = stars,
                CreatedAt = DateTime.UtcNow
            });
        }

        db.Rating.AddRange(ratings);
        await db.SaveChangesAsync();
        TempData["Msg"] = $"Au fost importate {ratings.Count} evaluări.";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Retrain()
    {
        var (rmse, count) = await trainer.TrainAsync();
        TempData["Msg"] = $"Model reantrenat pe {count} evaluări. RMSE = {rmse:0.00}";
        return RedirectToAction(nameof(Index));
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> CompareRecommenders()
    {
        var result = await trainer.CompareAsync(HttpContext.RequestAborted);
        var message = $"Precision@5 — C1 note: {result.RatingsPrecisionAt5:P1}; " +
            $"C2 descrieri: {result.DescriptionsPrecisionAt5:P1}; " +
            $"C3 hibrid: {result.HybridPrecisionAt5:P1} ({result.ReadersEvaluated} cititori evaluați).";
        logger.LogInformation("Comparație recomandări: {Result}", message);
        TempData["Msg"] = message;
        return RedirectToAction(nameof(Index));
    }
}
