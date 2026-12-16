using Microsoft.CodeAnalysis;

namespace NuciLog.ArchitectureTests
{
    internal sealed class SourceDocument
    {
        internal string Path { get; }

        internal string Content { get; }

        internal SyntaxTree Tree { get; }

        internal SourceDocument(string path, string content, SyntaxTree tree)
        {
            Path = path;
            Content = content;
            Tree = tree;
        }
    }
}
