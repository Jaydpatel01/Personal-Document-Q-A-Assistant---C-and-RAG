using PersonalDocumentQA.Models;

namespace PersonalDocumentQA.Services;

public interface IVectorStore
{
    Task StoreDocumentAsync(Document document);
    Task<List<SimilarityResult>> SearchSimilarAsync(float[] queryEmbedding, int maxResults = 5, float minSimilarity = 0.5f);
    Task<List<DocumentChunk>> GetAllChunksAsync();
    Task ClearAsync();
}

public class InMemoryVectorStore : IVectorStore
{
    private readonly List<DocumentChunk> _chunks = new();
    private readonly object _lock = new();

    public Task StoreDocumentAsync(Document document)
    {
        lock (_lock)
        {
            // Remove existing chunks for this document
            _chunks.RemoveAll(c => c.DocumentId == document.Id);
            
            // Add new chunks
            _chunks.AddRange(document.Chunks);
        }
        
        return Task.CompletedTask;
    }

    public Task<List<SimilarityResult>> SearchSimilarAsync(float[] queryEmbedding, int maxResults = 5, float minSimilarity = 0.5f)
    {
        if (queryEmbedding == null || queryEmbedding.Length == 0)
        {
            return Task.FromResult(new List<SimilarityResult>());
        }

        List<SimilarityResult> results;
        
        lock (_lock)
        {
            results = _chunks
                .Where(c => c.Embedding != null && c.Embedding.Length > 0)
                .Select(chunk => new SimilarityResult
                {
                    Chunk = chunk,
                    SimilarityScore = CalculateCosineSimilarity(queryEmbedding, chunk.Embedding)
                })
                .Where(r => r.SimilarityScore >= minSimilarity)
                .OrderByDescending(r => r.SimilarityScore)
                .Take(maxResults)
                .ToList();
        }

        return Task.FromResult(results);
    }

    public Task<List<DocumentChunk>> GetAllChunksAsync()
    {
        lock (_lock)
        {
            return Task.FromResult(_chunks.ToList());
        }
    }

    public Task ClearAsync()
    {
        lock (_lock)
        {
            _chunks.Clear();
        }
        
        return Task.CompletedTask;
    }

    private static float CalculateCosineSimilarity(float[] vectorA, float[] vectorB)
    {
        if (vectorA.Length != vectorB.Length)
        {
            return 0f;
        }

        float dotProduct = 0f;
        float normA = 0f;
        float normB = 0f;

        for (int i = 0; i < vectorA.Length; i++)
        {
            dotProduct += vectorA[i] * vectorB[i];
            normA += vectorA[i] * vectorA[i];
            normB += vectorB[i] * vectorB[i];
        }

        if (normA == 0f || normB == 0f)
        {
            return 0f;
        }

        return dotProduct / (float)(Math.Sqrt(normA) * Math.Sqrt(normB));
    }
}