using CommandExecutor.Models;
using Microsoft.EntityFrameworkCore;

namespace TestConsole
{
    class Test
    {
        public class WordsContext : DbContext
        {
            public DbSet<WordInfo> Words { get; set; }
            protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
            {
                optionsBuilder.UseSqlite("Data Source=words.db");
            }
        }

        static void Main(string[] args)
        {
            Console.WriteLine(System.IO.Directory.GetCurrentDirectory());
            try
            {
                var db = new WordsContext();

                if(db.Database.EnsureCreated())
                {
                    Console.WriteLine("Database created.");
                } else
                {
                    Console.WriteLine("Database could not be created.");
                }
                
                db.Add(new WordInfo { Word = "test", Description = "Test description" });
                db.SaveChanges();
                Console.WriteLine("Success added");

                var word = db.Words.First();
                Console.WriteLine("Got word: " + word.Word + ", description: " + word.Description);
            }
            catch (Exception e)
            {
                if (e.InnerException != null)
                {
                    Console.WriteLine("Error: " + e.InnerException.Message);
                }
            }
        }
    }
}