namespace Biblioteca.Models
{
    // Proiect · întrebarea 4: pagina „Recomandări” pentru un cititor
    public class RecommendationsViewModel
    {
        public int ReaderId { get; set; } = 1;
        public int Top { get; set; } = 5;
        public int RatedCount { get; set; }
        public string Method { get; set; } = "";
        public List<RecommendationResult> Items { get; set; } = [];
    }
}
