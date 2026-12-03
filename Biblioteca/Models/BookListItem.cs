namespace Biblioteca.Models;

public record BookListItem(int ID, string Title, string Author, string Genre,
                           decimal Price, int Orders);
