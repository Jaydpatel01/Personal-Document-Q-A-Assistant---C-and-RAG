# Personal Document Q&A Assistant

A simple C# console application that implements Retrieval-Augmented Generation (RAG) to answer questions about your personal documents.

## Features

- **Document Processing**: Supports text (.txt), Markdown (.md), and PDF (.pdf) files
- **Text Chunking**: Intelligently splits documents into manageable chunks with overlap
- **Vector Embeddings**: Uses OpenAI embeddings (with fallback to simple local embeddings)
- **Similarity Search**: Finds relevant document chunks using cosine similarity
- **Question Answering**: Generates answers using OpenAI GPT (with fallback to simple text extraction)
- **Interactive Console Interface**: Easy-to-use menu-driven interface

## Getting Started

### Prerequisites

- .NET 9.0 or later
- Optional: OpenAI API key for enhanced embeddings and answer generation

### Installation

1. **Clone the repository**:
   ```bash
   git clone https://github.com/YOUR_USERNAME/personal-document-qa-assistant.git
   cd personal-document-qa-assistant
   ```

2. **Restore dependencies**:
   ```bash
   dotnet restore
   ```

### Configuration

1. **Set up configuration file**:
   - Copy `appsettings.example.json` to `appsettings.json`:
     ```bash
     cp appsettings.example.json appsettings.json
     ```

2. **OpenAI API Key** (Optional):
   - Open `appsettings.json`
   - Add your OpenAI API key:
     ```json
     {
       "OpenAI": {
         "ApiKey": "your-openai-api-key-here"
       }
     }
     ```
   - Alternatively, set the environment variable: `OPENAI__APIKEY`

2. **Application Settings**:
   - Modify `appsettings.json` to adjust chunk size, overlap, and similarity thresholds
   - Default settings work well for most use cases

### Usage

1. **Run the application**:
   ```bash
   dotnet run
   ```

2. **Load Documents**:
   - Choose option 1 from the main menu
   - Enter the path to a single file or directory containing documents
   - The application will process all .txt, .md, and .pdf files found

3. **Ask Questions**:
   - Choose option 2 from the main menu
   - Type your question about the loaded documents
   - The system will find relevant content and generate an answer

4. **Additional Options**:
   - View loaded documents (option 3)
   - Clear all documents (option 4)
   - Exit (option 5)

## How It Works

### 1. Document Processing
- Documents are read and cleaned
- Text is split into chunks of ~1000 characters with 200-character overlap
- Chunks are stored with metadata about their source document

### 2. Embedding Generation
- **With OpenAI**: Uses text-embedding-3-small model for high-quality embeddings
- **Without OpenAI**: Uses a simple hash-based embedding for basic functionality

### 3. Question Answering
- User question is converted to an embedding
- System finds the most similar document chunks using cosine similarity
- **With OpenAI**: GPT-3.5-turbo generates a contextual answer
- **Without OpenAI**: Simple text extraction provides basic answers

### 4. Results
- Displays the answer with confidence score and processing time
- Shows source excerpts for transparency

## Project Structure

```
PersonalDocumentQA/
├── Models/
│   ├── Document.cs          # Document data model
│   ├── DocumentChunk.cs     # Text chunk model
│   └── QueryResult.cs       # Query result models
├── Services/
│   ├── DocumentProcessor.cs      # Document loading and chunking
│   ├── EmbeddingService.cs       # Text embedding generation
│   ├── VectorStore.cs            # In-memory vector storage
│   └── QuestionAnsweringService.cs # Q&A logic
├── Documents/               # Sample documents
├── Program.cs              # Main application
└── appsettings.json       # Configuration
```

## Sample Documents

The project includes sample documents about:
- Artificial Intelligence and Machine Learning
- Climate Change and Global Warming

You can add your own documents to the `Documents/` folder or load them from any location.

## Limitations

- Currently supports .txt, .md, and .pdf files
- Vector storage is in-memory only (data is lost when application closes)
- Simple local embeddings are basic and may not work well for complex queries
- Without OpenAI, answer generation is limited to text extraction

## Contributing

1. Fork the repository
2. Create a feature branch: `git checkout -b feature-name`
3. Make your changes and commit: `git commit -m "Add feature"`
4. Push to the branch: `git push origin feature-name`
5. Submit a pull request

## License

This project is open source and available under the [MIT License](LICENSE).

## Future Enhancements

- Support for additional file formats (DOCX, etc.)
- Persistent vector storage (database)
- Web interface
- Better local embedding models
- Support for other LLM providers

## Dependencies

- Microsoft.Extensions.Hosting
- Microsoft.Extensions.Http
- System.Text.Json
- System.Net.Http
- iText7 (for PDF processing)

## License

This project is for educational and personal use.