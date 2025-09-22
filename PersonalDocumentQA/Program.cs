using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PersonalDocumentQA.Services;
using System.Diagnostics;

namespace PersonalDocumentQA;

class Program
{
    static async Task Main(string[] args)
    {
        // Build configuration
        var configuration = new ConfigurationBuilder()
            .SetBasePath(Directory.GetCurrentDirectory())
            .AddJsonFile("appsettings.json", optional: false, reloadOnChange: true)
            .AddEnvironmentVariables()
            .Build();

        // Setup dependency injection
        var services = new ServiceCollection();
        ConfigureServices(services, configuration);
        var serviceProvider = services.BuildServiceProvider();

        // Create application instance
        var app = serviceProvider.GetRequiredService<DocumentQAApplication>();
        
        // Run the application
        await app.RunAsync();
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IConfiguration>(configuration);
        services.AddHttpClient();
        services.AddTransient<IEmbeddingService, EmbeddingService>();
        services.AddTransient<IQuestionAnsweringService, QuestionAnsweringService>();
        services.AddSingleton<IDocumentProcessor, DocumentProcessor>();
        services.AddSingleton<IVectorStore, InMemoryVectorStore>();
        services.AddTransient<DocumentQAApplication>();
    }
}

public class DocumentQAApplication
{
    private readonly IDocumentProcessor _documentProcessor;
    private readonly IEmbeddingService _embeddingService;
    private readonly IVectorStore _vectorStore;
    private readonly IQuestionAnsweringService _qaService;
    private readonly IConfiguration _configuration;

    public DocumentQAApplication(
        IDocumentProcessor documentProcessor,
        IEmbeddingService embeddingService,
        IVectorStore vectorStore,
        IQuestionAnsweringService qaService,
        IConfiguration configuration)
    {
        _documentProcessor = documentProcessor;
        _embeddingService = embeddingService;
        _vectorStore = vectorStore;
        _qaService = qaService;
        _configuration = configuration;
    }

    public async Task RunAsync()
    {
        Console.WriteLine("=================================================");
        Console.WriteLine("Personal Document Q&A Assistant");
        Console.WriteLine("=================================================");
        Console.WriteLine();

        var openAiKey = _configuration["OpenAI:ApiKey"];
        if (string.IsNullOrWhiteSpace(openAiKey))
        {
            Console.WriteLine("⚠️  No OpenAI API key configured. Using simple local embeddings and answer generation.");
            Console.WriteLine("   To use OpenAI, set your API key in appsettings.json or environment variable.");
        }
        else
        {
            Console.WriteLine("✅ OpenAI API key configured. Using OpenAI for embeddings and answer generation.");
        }
        Console.WriteLine();

        await MainMenuAsync();
    }

    private async Task MainMenuAsync()
    {
        while (true)
        {
            Console.WriteLine("Available commands:");
            Console.WriteLine("1. Load document(s)");
            Console.WriteLine("2. Ask question");
            Console.WriteLine("3. View loaded documents");
            Console.WriteLine("4. Clear all documents");
            Console.WriteLine("5. Exit");
            Console.WriteLine();
            Console.Write("Enter your choice (1-5): ");
            
            var choice = Console.ReadLine()?.Trim();
            Console.WriteLine();

            switch (choice)
            {
                case "1":
                    await LoadDocumentsAsync();
                    break;
                case "2":
                    await AskQuestionAsync();
                    break;
                case "3":
                    await ViewLoadedDocumentsAsync();
                    break;
                case "4":
                    await ClearDocumentsAsync();
                    break;
                case "5":
                    Console.WriteLine("Goodbye!");
                    return;
                default:
                    Console.WriteLine("Invalid choice. Please enter 1-5.");
                    break;
            }
            
            Console.WriteLine();
            Console.WriteLine("Press any key to continue...");
            Console.ReadKey();
            Console.Clear();
        }
    }

    private async Task LoadDocumentsAsync()
    {
        Console.WriteLine("Load Documents");
        Console.WriteLine("--------------");
        Console.WriteLine("Enter the path to a document file (.txt, .md, or .pdf):");
        Console.WriteLine("Or enter the path to a directory to load all supported files:");
        Console.WriteLine("(Tip: Drag and drop files/folders, or copy-paste paths with or without quotes)");
        Console.Write("Path: ");
        
        var path = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(path))
        {
            Console.WriteLine("❌ No path provided.");
            return;
        }

        // Remove surrounding quotes if present
        if ((path.StartsWith('"') && path.EndsWith('"')) || 
            (path.StartsWith('\'') && path.EndsWith('\'')))
        {
            path = path.Substring(1, path.Length - 2);
        }

        try
        {
            var filesToProcess = new List<string>();

            if (File.Exists(path))
            {
                filesToProcess.Add(path);
            }
            else if (Directory.Exists(path))
            {
                var supportedExtensions = new[] { ".txt", ".md", ".pdf" };
                filesToProcess.AddRange(
                    Directory.GetFiles(path, "*.*", SearchOption.AllDirectories)
                        .Where(file => supportedExtensions.Contains(Path.GetExtension(file).ToLowerInvariant()))
                );
            }
            else
            {
                Console.WriteLine($"❌ Path does not exist: '{path}'");
                Console.WriteLine("   Please check the path and try again.");
                Console.WriteLine("   Tip: You can drag and drop a file or folder into the console to get its path.");
                return;
            }

            if (!filesToProcess.Any())
            {
                Console.WriteLine("❌ No supported files found. Supported formats: .txt, .md, .pdf");
                return;
            }

            Console.WriteLine($"📁 Found {filesToProcess.Count} file(s) to process...");
            Console.WriteLine();

            var stopwatch = Stopwatch.StartNew();
            var totalChunks = 0;

            foreach (var filePath in filesToProcess)
            {
                try
                {
                    Console.Write($"Processing: {Path.GetFileName(filePath)}... ");
                    
                    var document = await _documentProcessor.ProcessDocumentAsync(filePath);
                    await _embeddingService.ProcessDocumentEmbeddingsAsync(document);
                    await _vectorStore.StoreDocumentAsync(document);
                    
                    totalChunks += document.Chunks.Count;
                    Console.WriteLine($"✅ ({document.Chunks.Count} chunks)");
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"❌ Error: {ex.Message}");
                }
            }

            stopwatch.Stop();
            Console.WriteLine();
            Console.WriteLine($"✅ Processing complete!");
            Console.WriteLine($"   Total chunks created: {totalChunks}");
            Console.WriteLine($"   Processing time: {stopwatch.Elapsed.TotalSeconds:F1} seconds");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error loading documents: {ex.Message}");
        }
    }

    private async Task AskQuestionAsync()
    {
        var chunks = await _vectorStore.GetAllChunksAsync();
        if (!chunks.Any())
        {
            Console.WriteLine("❌ No documents loaded. Please load documents first.");
            return;
        }

        Console.WriteLine("Ask a Question");
        Console.WriteLine("--------------");
        Console.WriteLine("Enter your question (or 'back' to return to main menu):");
        Console.Write("Question: ");
        
        var question = Console.ReadLine()?.Trim();
        if (string.IsNullOrWhiteSpace(question) || question.ToLowerInvariant() == "back")
        {
            return;
        }

        Console.WriteLine();
        Console.WriteLine("🤔 Processing your question...");
        
        try
        {
            var result = await _qaService.AnswerQuestionAsync(question);
            
            Console.WriteLine();
            Console.WriteLine("📝 Answer:");
            Console.WriteLine("--------");
            Console.WriteLine(result.Answer);
            Console.WriteLine();
            
            Console.WriteLine($"📊 Confidence: {result.ConfidenceScore:F1}%");
            Console.WriteLine($"⏱️  Processing time: {result.ProcessingTime.TotalMilliseconds:F0}ms");
            Console.WriteLine($"📚 Sources: {result.RelevantChunks.Count} relevant text chunks");
            
            if (result.RelevantChunks.Any())
            {
                Console.WriteLine();
                Console.WriteLine("📖 Source excerpts:");
                for (int i = 0; i < Math.Min(result.RelevantChunks.Count, 2); i++)
                {
                    var chunk = result.RelevantChunks[i];
                    var preview = chunk.Content.Length > 150 
                        ? chunk.Content.Substring(0, 150) + "..." 
                        : chunk.Content;
                    Console.WriteLine($"   {i + 1}. {preview}");
                }
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine($"❌ Error processing question: {ex.Message}");
        }
    }

    private async Task ViewLoadedDocumentsAsync()
    {
        var chunks = await _vectorStore.GetAllChunksAsync();
        
        if (!chunks.Any())
        {
            Console.WriteLine("📭 No documents currently loaded.");
            return;
        }

        var documentGroups = chunks.GroupBy(c => c.DocumentId).ToList();
        
        Console.WriteLine("Loaded Documents");
        Console.WriteLine("----------------");
        Console.WriteLine($"Total documents: {documentGroups.Count}");
        Console.WriteLine($"Total chunks: {chunks.Count}");
        Console.WriteLine();

        foreach (var group in documentGroups.Take(10)) // Show first 10 documents
        {
            var firstChunk = group.First();
            var chunkCount = group.Count();
            var wordCount = group.Sum(c => 
                c.Content.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            
            Console.WriteLine($"📄 Document: {firstChunk.DocumentId}");
            Console.WriteLine($"   Chunks: {chunkCount}");
            Console.WriteLine($"   Words: {wordCount:N0}");
            Console.WriteLine();
        }

        if (documentGroups.Count > 10)
        {
            Console.WriteLine($"... and {documentGroups.Count - 10} more documents");
        }
    }

    private async Task ClearDocumentsAsync()
    {
        Console.WriteLine("Clear All Documents");
        Console.WriteLine("-------------------");
        Console.Write("Are you sure you want to clear all loaded documents? (y/N): ");
        
        var response = Console.ReadLine()?.Trim().ToLowerInvariant();
        if (response == "y" || response == "yes")
        {
            await _vectorStore.ClearAsync();
            Console.WriteLine("✅ All documents cleared.");
        }
        else
        {
            Console.WriteLine("❌ Operation cancelled.");
        }
    }
}
