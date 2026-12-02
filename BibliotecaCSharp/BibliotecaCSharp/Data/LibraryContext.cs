using Microsoft.EntityFrameworkCore;

public class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
{
    public DbSet<BibliotecaCSharp.Models.Genre> Genre { get; set; } = default!;
    public DbSet<BibliotecaCSharp.Models.Book> Book { get; set; } = default!;
}
