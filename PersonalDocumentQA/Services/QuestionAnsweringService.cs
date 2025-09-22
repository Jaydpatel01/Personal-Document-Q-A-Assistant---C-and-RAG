using PersonalDocumentQA.Models;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;

namespace PersonalDocumentQA.Services;

public interface IQuestionAnsweringService
{
    Task<QueryResult> AnswerQuestionAsync(string question);
}

public class QuestionAnsweringService : IQuestionAnsweringService
{
    private readonly IEmbeddingService _embeddingService;
    private readonly IVectorStore _vectorStore;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly string? _openAiApiKey;
    private readonly bool _useOpenAI;

    public QuestionAnsweringService(
        IEmbeddingService embeddingService,
        IVectorStore vectorStore,
        IHttpClientFactory httpClientFactory,
        IConfiguration configuration)
    {
        _embeddingService = embeddingService;
        _vectorStore = vectorStore;
        _httpClientFactory = httpClientFactory;
        _openAiApiKey = configuration["OpenAI:ApiKey"];
        _useOpenAI = !string.IsNullOrWhiteSpace(_openAiApiKey);
    }

    public async Task<QueryResult> AnswerQuestionAsync(string question)
    {
        var stopwatch = Stopwatch.StartNew();
        
        try
        {
            // Generate embedding for the question
            var questionEmbedding = await _embeddingService.GenerateEmbeddingAsync(question);
            
            // Find relevant document chunks with improved search
            var similarChunks = await _vectorStore.SearchSimilarAsync(questionEmbedding, maxResults: 8, minSimilarity: 0.2f);
            
            // If we have very few results, try a more permissive search
            if (similarChunks.Count < 3)
            {
                similarChunks = await _vectorStore.SearchSimilarAsync(questionEmbedding, maxResults: 8, minSimilarity: 0.1f);
            }
            
            if (!similarChunks.Any())
            {
                return new QueryResult
                {
                    Question = question,
                    Answer = "I couldn't find any relevant information in the documents to answer your question. Please try rephrasing your question or ensure you have loaded relevant documents.",
                    RelevantChunks = new List<DocumentChunk>(),
                    ConfidenceScore = 0.0,
                    ProcessingTime = stopwatch.Elapsed
                };
            }

            // Take the best matching chunks but ensure good coverage
            var selectedChunks = similarChunks
                .Take(5)
                .Where(s => s.SimilarityScore > 0.15f)
                .ToList();
                
            if (!selectedChunks.Any())
            {
                selectedChunks = similarChunks.Take(3).ToList(); // Take at least some chunks
            }

            // Generate answer using the relevant chunks
            var relevantChunks = selectedChunks.Select(s => s.Chunk).ToList();
            var answer = await GenerateAnswerAsync(question, relevantChunks);
            
            // Calculate confidence score based on similarity scores and number of chunks found
            var avgSimilarity = selectedChunks.Any() ? selectedChunks.Average(s => s.SimilarityScore) : 0f;
            var confidenceScore = Math.Min((avgSimilarity * 100) + (selectedChunks.Count * 5), 100.0);

            return new QueryResult
            {
                Question = question,
                Answer = answer,
                RelevantChunks = relevantChunks,
                ConfidenceScore = confidenceScore,
                ProcessingTime = stopwatch.Elapsed
            };
        }
        catch (Exception ex)
        {
            return new QueryResult
            {
                Question = question,
                Answer = $"An error occurred while processing your question: {ex.Message}",
                RelevantChunks = new List<DocumentChunk>(),
                ConfidenceScore = 0.0,
                ProcessingTime = stopwatch.Elapsed
            };
        }
        finally
        {
            stopwatch.Stop();
        }
    }

    private async Task<string> GenerateAnswerAsync(string question, List<DocumentChunk> relevantChunks)
    {
        if (_useOpenAI)
        {
            return await GenerateOpenAIAnswerAsync(question, relevantChunks);
        }
        else
        {
            return GenerateSimpleAnswer(question, relevantChunks);
        }
    }

    private async Task<string> GenerateOpenAIAnswerAsync(string question, List<DocumentChunk> relevantChunks)
    {
        try
        {
            using var httpClient = _httpClientFactory.CreateClient();
            httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {_openAiApiKey}");

            // Prepare context with better formatting and source indicators
            var contextBuilder = new StringBuilder();
            for (int i = 0; i < relevantChunks.Count; i++)
            {
                contextBuilder.AppendLine($"[Source {i + 1}]:");
                contextBuilder.AppendLine(relevantChunks[i].Content);
                contextBuilder.AppendLine();
            }
            var context = contextBuilder.ToString();
            
            var systemPrompt = @"You are an expert assistant that answers questions based on provided document excerpts. 

Guidelines:
- Answer directly and concisely based only on the provided context
- If the context contains the answer, provide a comprehensive response
- If the context is insufficient, clearly state what information is missing
- Cite sources when appropriate using [Source X] references
- If multiple sources contain relevant information, synthesize them coherently
- Maintain accuracy and avoid speculation beyond the provided context";
            
            var userPrompt = $@"Context from documents:
{context}

Question: {question}

Based on the context above, please provide a detailed and accurate answer:";

            var requestBody = new
            {
                model = "gpt-4o-mini",
                messages = new[]
                {
                    new { role = "system", content = systemPrompt },
                    new { role = "user", content = userPrompt }
                },
                max_tokens = 800,
                temperature = 0.1,
                top_p = 0.95
            };

            var json = JsonSerializer.Serialize(requestBody);
            var content = new StringContent(json, Encoding.UTF8, "application/json");

            // Add retry logic for API calls
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    var response = await httpClient.PostAsync("https://api.openai.com/v1/chat/completions", content);
                    
                    if (response.IsSuccessStatusCode)
                    {
                        var responseJson = await response.Content.ReadAsStringAsync();
                        var responseObj = JsonSerializer.Deserialize<JsonElement>(responseJson);
                        
                        var answer = responseObj
                            .GetProperty("choices")[0]
                            .GetProperty("message")
                            .GetProperty("content")
                            .GetString() ?? "I couldn't generate an answer.";

                        return answer.Trim();
                    }
                    else if (response.StatusCode == System.Net.HttpStatusCode.TooManyRequests && attempt < 2)
                    {
                        // Rate limited, wait and retry
                        await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt + 1)));
                        continue;
                    }
                    else
                    {
                        Console.WriteLine($"OpenAI API error: {response.StatusCode} - {await response.Content.ReadAsStringAsync()}");
                        break;
                    }
                }
                catch (HttpRequestException ex)
                {
                    Console.WriteLine($"Network error on attempt {attempt + 1}: {ex.Message}");
                    if (attempt < 2)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                        continue;
                    }
                }
                catch (TaskCanceledException ex)
                {
                    Console.WriteLine($"Request timeout on attempt {attempt + 1}: {ex.Message}");
                    if (attempt < 2)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                        continue;
                    }
                }
            }
            
            Console.WriteLine("All OpenAI API attempts failed. Falling back to simple answer generation.");
            return GenerateSimpleAnswer(question, relevantChunks);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"Error generating OpenAI answer: {ex.Message}. Falling back to simple answer generation.");
            return GenerateSimpleAnswer(question, relevantChunks);
        }
    }

    private string GenerateSimpleAnswer(string question, List<DocumentChunk> relevantChunks)
    {
        if (!relevantChunks.Any())
        {
            return "I couldn't find any relevant information to answer your question.";
        }

        // Enhanced simple answer generation
        var questionWords = question.ToLowerInvariant()
            .Split(new[] { ' ', '?', '!', '.', ',', ';', ':', '-', '(', ')' }, StringSplitOptions.RemoveEmptyEntries)
            .Where(w => w.Length > 2 && !IsStopWord(w))
            .ToHashSet();

        var answerBuilder = new StringBuilder();
        var processedSentences = new HashSet<string>();

        // Process chunks in order of relevance
        foreach (var chunk in relevantChunks.Take(3))
        {
            var sentences = chunk.Content
                .Split(new[] { '.', '!', '?' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim())
                .Where(s => s.Length > 10)
                .ToList();

            // Find sentences that contain question keywords
            var relevantSentences = sentences
                .Where(sentence => 
                {
                    var sentenceLower = sentence.ToLowerInvariant();
                    var matchCount = questionWords.Count(word => sentenceLower.Contains(word));
                    return matchCount >= Math.Max(1, questionWords.Count / 3);
                })
                .Where(s => !processedSentences.Contains(s))
                .Take(2)
                .ToList();

            foreach (var sentence in relevantSentences)
            {
                if (!processedSentences.Contains(sentence))
                {
                    answerBuilder.AppendLine(sentence + ".");
                    processedSentences.Add(sentence);
                }
            }
        }

        var result = answerBuilder.ToString().Trim();
        
        if (string.IsNullOrEmpty(result))
        {
            // Fallback: return first few sentences from most relevant chunk
            var firstChunk = relevantChunks.First();
            var sentences = firstChunk.Content
                .Split(new[] { '.', '!', '?' }, StringSplitOptions.RemoveEmptyEntries)
                .Take(2)
                .Select(s => s.Trim())
                .Where(s => s.Length > 10);
            
            result = string.Join(". ", sentences) + ".";
        }

        return result;
    }

    private bool IsStopWord(string word)
    {
        var stopWords = new HashSet<string> 
        { 
            "the", "and", "or", "but", "in", "on", "at", "to", "for", "of", "with", "by",
            "is", "are", "was", "were", "be", "been", "have", "has", "had", "do", "does", "did",
            "will", "would", "could", "should", "may", "might", "can", "this", "that", "these", "those"
        };
        return stopWords.Contains(word);
    }
}