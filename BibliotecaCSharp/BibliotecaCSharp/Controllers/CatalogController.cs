using BibliotecaCSharp.Models;
using Microsoft.AspNetCore.Mvc;

namespace BibliotecaCSharp.Controllers;

public class CatalogController : Controller
{
    private static readonly List<Book> _books =
    [
        new() { ID = 1, Title = "Ion", Author = "Liviu Rebreanu", Price = 39.90m },
        new() { ID = 2, Title = "Baltagul", Author = "Mihail Sadoveanu", Price = 29.50m },
        new() { ID = 3, Title = "Enigma Otiliei", Author = "George Călinescu", Price = 45.00m },
        new() { ID = 4, Title = "Pădurea spânzuraților", Author = "Liviu Rebreanu", Price = 42.00m },
        new() { ID = 5, Title = "Maitreyi", Author = "Mircea Eliade", Price = 35.00m },
    ];

    public IActionResult Index() => View(_books);

    [HttpGet("carti/{id:int}")]
    public IActionResult Details(int id)
    {
        var book = _books.FirstOrDefault(b => b.ID == id);
        if (book is null)
            return NotFound();

        return View(book);
    }

    [HttpGet("carti/autor/{name}")]
    public IActionResult ByAuthor(string name) =>
        View("Index", _books.Where(b =>
            b.Author.Contains(name, StringComparison.OrdinalIgnoreCase)));
}