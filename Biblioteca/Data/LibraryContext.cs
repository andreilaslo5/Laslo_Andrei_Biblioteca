using Microsoft.EntityFrameworkCore;
using Biblioteca.Models;

namespace Biblioteca.Data
{
    public class LibraryContext(DbContextOptions<LibraryContext> options) : DbContext(options)
    {
        public DbSet<Book> Book { get; set; } = default!;
        public DbSet<Author> Author { get; set; } = default!;
        public DbSet<Genre> Genre { get; set; } = default!;
        public DbSet<Publisher> Publisher { get; set; } = default!;
        public DbSet<Customer> Customer { get; set; } = default!;
        public DbSet<Order> Order { get; set; } = default!;
        public DbSet<Rating> Rating { get; set; } = default!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // SQLite nu poate sorta/compara coloane decimal (le păstrează ca TEXT);
            // stocăm prețul ca REAL, ca OrderBy(b => b.Price) să fie tradus în SQL.
            modelBuilder.Entity<Book>().Property(b => b.Price).HasConversion<double>();
        }
    }
}
