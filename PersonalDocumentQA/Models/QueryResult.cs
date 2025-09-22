namespace PersonalDocumentQA.Models;

public class QueryResult
{
    public string Question { get; set; } = string.Empty;
    public string Answer { get; set; } = string.Empty;
    public List<DocumentChunk> RelevantChunks { get; set; } = new();
    public double ConfidenceScore { get; set; }
    public TimeSpan ProcessingTime { get; set; }
}

public class SimilarityResult
{
    public DocumentChunk Chunk { get; set; } = new();
    public float SimilarityScore { get; set; }
}