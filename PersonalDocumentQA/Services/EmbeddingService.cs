using PersonalDocumentQA.Models;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PersonalDocumentQA.Services;

public interface IEmbeddingService
{
    Task<float[]> GenerateEmbeddingAsync(string text);
    Task ProcessDocumentEmbeddingsAsync(Document document);
}

public class EmbeddingService : IEmbeddingService
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string? _openAiApiKey;
    private readonly bool _useOpenAI;

    public EmbeddingService(IHttpClientFactory httpClientFactory, IConfiguration configuration)
    {
        _httpClientFactory = httpClientFactory;
        _openAiApiKey = configuration["OpenAI:ApiKey"];
        _useOpenAI = !string.IsNullOrWhiteSpace(_openAiApiKey);
    }

    public async Task<float[]> GenerateEmbeddingAsync(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Array.Empty<float>();
        }

        if (_useOpenAI)
        {
            return await GenerateOpenAIEmbeddingAsync(text);
        }
        else
        {
            return GenerateSimpleEmbedding(text);
        }
    }

    public async Task ProcessDocumentEmbeddingsAsync(Document document)
    {
        var tasks = document.Chunks.Select(async chunk =>
        {
            chunk.Embedding = await GenerateEmbeddingAsync(chunk.Content);
        });

        await Task.WhenAll(tasks);
    }

    private async Task<float[]> GenerateOpenAIEmbeddingAsync(string text)
    {
        try
        {
            using var httpClient = _httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_openAiApiKey}");

            var requestBody = new
            {
                input = text,
                model = "text-embedding-3-small"
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            var response = await httpClient.PostAsync("https://api.openai.com/v1/embeddings", content);
            
            if (!response.IsSuccessStatusCode)
            {
                Console.WriteLine($"OpenAI API error: {response.StatusCode}. Falling back to simple embedding.");
                return GenerateSimpleEmbedding(text);
            }

            var responseJson = await response.Content.ReadAsStringAsync();
            var responseObj = JsonSerializer.Deserialize<JsonElement>(responseJson);
            
            var embeddingArray = responseObj
                .GetProperty("data")[0]
                .GetProperty("embedding")
                .EnumerateArray()
                .Select(x => (float)x.GetDouble())
                .ToArray();

            return embeddingArray;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error generating OpenAI embedding: {ex.Message}. Falling back to simple embedding.");
            return GenerateSimpleEmbedding(text);
        }
    }

    private float[] GenerateSimpleEmbedding(string text)
    {
        // Simple TF-IDF-like embedding for demonstration
        // This is a very basic implementation for when OpenAI API is not available
        
        var words = text.ToLowerInvariant()
            .Split(new[] { ' ', '\t', '\n', '\r', '.', ',', '!', '?', ';', ':' }, 
                   StringSplitOptions.RemoveEmptyEntries)
            .Where(word => word.Length > 2)
            .ToList();

        if (!words.Any())
        {
            return new float[384]; // Return zero vector of consistent size
        }

        // Create a simple hash-based embedding
        var embedding = new float[384];
        var random = new Random(42); // Deterministic for consistency

        foreach (var word in words)
        {
            var hash = word.GetHashCode();
            var index = Math.Abs(hash) % embedding.Length;
            
            // Simple frequency-based weighting
            var frequency = words.Count(w => w == word) / (float)words.Count;
            embedding[index] += frequency;
            
            // Add some neighboring indices for better representation
            for (int i = 1; i <= 3; i++)
            {
                var neighborIndex = (index + i) % embedding.Length;
                embedding[neighborIndex] += frequency * 0.5f / i;
                
                neighborIndex = (index - i + embedding.Length) % embedding.Length;
                embedding[neighborIndex] += frequency * 0.5f / i;
            }
        }

        // Normalize the vector
        var magnitude = (float)Math.Sqrt(embedding.Sum(x => x * x));
        if (magnitude > 0)
        {
            for (int i = 0; i < embedding.Length; i++)
            {
                embedding[i] /= magnitude;
            }
        }

        return embedding;
    }
}