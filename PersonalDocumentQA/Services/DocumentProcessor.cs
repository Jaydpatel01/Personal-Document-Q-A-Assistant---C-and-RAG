using PersonalDocumentQA.Models;
using System.Text;
using iText.Kernel.Pdf;
using iText.Kernel.Pdf.Canvas.Parser;
using iText.Kernel.Pdf.Canvas.Parser.Listener;

namespace PersonalDocumentQA.Services;

public interface IDocumentProcessor
{
    Task<Document> ProcessDocumentAsync(string filePath);
    List<DocumentChunk> ChunkDocument(Document document, int chunkSize = 1000, int overlap = 200);
}

public class DocumentProcessor : IDocumentProcessor
{
    public async Task<Document> ProcessDocumentAsync(string filePath)
    {
        if (!File.Exists(filePath))
        {
            throw new FileNotFoundException($"File not found: {filePath}");
        }

        var document = new Document
        {
            FileName = Path.GetFileName(filePath),
            FilePath = filePath
        };

        var extension = Path.GetExtension(filePath).ToLowerInvariant();
        
        switch (extension)
        {
            case ".txt":
                document.Content = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
                break;
            case ".md":
                document.Content = await File.ReadAllTextAsync(filePath, Encoding.UTF8);
                break;
            case ".pdf":
                document.Content = ExtractTextFromPdf(filePath);
                break;
            default:
                throw new NotSupportedException($"File type {extension} is not supported. Supported types: .txt, .md, .pdf");
        }

        // Clean up the content
        document.Content = CleanContent(document.Content);
        
        // Create chunks
        document.Chunks = ChunkDocument(document);

        return document;
    }

    public List<DocumentChunk> ChunkDocument(Document document, int chunkSize = 1000, int overlap = 200)
    {
        var chunks = new List<DocumentChunk>();
        var content = document.Content;
        
        Console.WriteLine($"   📝 Content length: {content?.Length ?? 0} characters");
        Console.WriteLine($"   📝 Chunk size: {chunkSize}, Overlap: {overlap}");
        
        if (string.IsNullOrWhiteSpace(content))
        {
            Console.WriteLine("   ⚠️  Content is empty or whitespace only");
            return chunks;
        }

        // Split by paragraphs first
        var paragraphs = content.Split(new[] { "\r\n\r\n", "\n\n" }, StringSplitOptions.RemoveEmptyEntries);
        
        var currentChunk = new StringBuilder();
        var currentStartIndex = 0;

        foreach (var paragraph in paragraphs)
        {
            // If adding this paragraph would exceed chunk size, create a chunk
            if (currentChunk.Length + paragraph.Length > chunkSize && currentChunk.Length > 0)
            {
                CreateChunk(chunks, document.Id, currentChunk.ToString(), currentStartIndex, content);
                
                // Start new chunk with overlap
                var overlapText = GetOverlapText(currentChunk.ToString(), overlap);
                currentChunk.Clear();
                currentChunk.Append(overlapText);
                currentStartIndex = content.IndexOf(currentChunk.ToString(), currentStartIndex);
            }

            currentChunk.AppendLine(paragraph);
        }

        // Add the last chunk if it has content
        if (currentChunk.Length > 0)
        {
            CreateChunk(chunks, document.Id, currentChunk.ToString(), currentStartIndex, content);
        }

        Console.WriteLine($"   📦 Created {chunks.Count} chunks");
        return chunks;
    }

    private void CreateChunk(List<DocumentChunk> chunks, string documentId, string chunkContent, int startIndex, string fullContent)
    {
        var trimmedContent = chunkContent.Trim();
        if (string.IsNullOrWhiteSpace(trimmedContent))
        {
            return;
        }

        var actualStartIndex = fullContent.IndexOf(trimmedContent, startIndex);
        if (actualStartIndex == -1)
        {
            actualStartIndex = startIndex;
        }

        var chunk = new DocumentChunk
        {
            DocumentId = documentId,
            Content = trimmedContent,
            StartIndex = actualStartIndex,
            EndIndex = actualStartIndex + trimmedContent.Length,
            Metadata = new Dictionary<string, object>
            {
                ["chunk_index"] = chunks.Count,
                ["word_count"] = trimmedContent.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length
            }
        };

        chunks.Add(chunk);
    }

    private string GetOverlapText(string text, int overlapSize)
    {
        if (text.Length <= overlapSize)
        {
            return text;
        }

        // Try to find a good breaking point (end of sentence or paragraph)
        var overlapText = text.Substring(text.Length - overlapSize);
        var lastSentenceEnd = overlapText.LastIndexOfAny(new[] { '.', '!', '?' });
        
        if (lastSentenceEnd > 0)
        {
            return overlapText.Substring(lastSentenceEnd + 1).Trim();
        }

        return overlapText;
    }

    private string ExtractTextFromPdf(string filePath)
    {
        try
        {
            using var fileStream = new FileStream(filePath, FileMode.Open, FileAccess.Read);
            using var pdfReader = new PdfReader(fileStream);
            using var pdfDocument = new PdfDocument(pdfReader);
            
            var textBuilder = new StringBuilder();
            var numberOfPages = pdfDocument.GetNumberOfPages();
            
            Console.WriteLine($"   📄 PDF has {numberOfPages} page(s)");
            
            for (int pageNumber = 1; pageNumber <= numberOfPages; pageNumber++)
            {
                var page = pdfDocument.GetPage(pageNumber);
                var strategy = new SimpleTextExtractionStrategy();
                var pageText = PdfTextExtractor.GetTextFromPage(page, strategy);
                
                Console.WriteLine($"   📄 Page {pageNumber}: {pageText?.Length ?? 0} characters extracted");
                
                if (!string.IsNullOrWhiteSpace(pageText))
                {
                    textBuilder.AppendLine(pageText);
                    textBuilder.AppendLine(); // Add space between pages
                }
            }
            
            var totalText = textBuilder.ToString();
            Console.WriteLine($"   📄 Total text extracted: {totalText.Length} characters");
            
            return totalText;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"   ❌ PDF extraction error: {ex.Message}");
            throw new InvalidOperationException($"Failed to extract text from PDF file '{filePath}': {ex.Message}", ex);
        }
    }

    private string CleanContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return string.Empty;
        }

        // Normalize line endings
        content = content.Replace("\r\n", "\n").Replace("\r", "\n");
        
        // Remove excessive whitespace while preserving paragraph structure
        content = System.Text.RegularExpressions.Regex.Replace(content, @"\n{3,}", "\n\n");
        content = System.Text.RegularExpressions.Regex.Replace(content, @"[ \t]+", " ");
        
        return content.Trim();
    }
}