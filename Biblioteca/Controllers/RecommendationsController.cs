using Biblioteca.Data;
using Biblioteca.Models;
using Microsoft.AspNetCore.Mvc;
using Biblioteca.Services;

namespace Biblioteca.Controllers;

public class RecommendationsController(RecommendationService recommendations) : Controller
{
    public async Task<IActionResult> Index(int userId = 1, CancellationToken ct = default)
    {
        var top = await recommendations.RecommendAsync(userId, 5, ct);
        ViewBag.UserId = userId;
        return View(top);
    }
}
