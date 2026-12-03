using System.ComponentModel.DataAnnotations;

namespace Biblioteca.ViewModels;

public class BookEditViewModel
{
    public int ID { get; set; }
    [Required, StringLength(200)] public string Title { get; set; } = "";
    [Range(1450, 2100)] public int Year { get; set; }
    [Range(1.0, 10000.0)] public decimal Price { get; set; }
    public string? Description { get; set; }
    public int? AuthorID { get; set; }
    public int? GenreID { get; set; }
}
