using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class RepositorySecurityConventionTests
    {
        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoHardcodedNetworkAddressesOrCredentialsExist()
        {
            string[] sensitivePatterns =
            [
                @"\b(?:password|passwd|pwd|passphrase)\s*[:=]\s*[""'][^""']+[""']",
                @"(?:https?|ftp)://[^/\s:]+:[^/\s@]+@",
                @"\b(?:api[_-]?key|client[_-]?secret|access[_-]?token|jwt[_-]?secret)\s*[:=]\s*[""'][^""']+[""']",
                @"(?<!\d)(?:(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)\.){3}(?:25[0-5]|2[0-4]\d|1\d\d|[1-9]?\d)(?!\d)"
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadProductionSource(source);

                foreach (string pattern in sensitivePatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(pattern),
                        $"{source}: credentials and non-documentation network addresses must come from secure configuration.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoSensitiveValuesAreEmbeddedInExceptionMessages()
        {
            string[] sensitiveTerms =
            [
                "password",
                "passwd",
                "passphrase",
                "secret",
                "token",
                "api key",
                "connection string"
            ];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                ObjectCreationExpressionSyntax[] unsafeExceptions = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ObjectCreationExpressionSyntax>()
                    .Where(creation => creation.Type.ToString().EndsWith("Exception", StringComparison.Ordinal))
                    .Where(creation => creation.ArgumentList?.Arguments
                        .Select(argument => argument.Expression)
                        .OfType<LiteralExpressionSyntax>()
                        .Where(literal => literal.IsKind(SyntaxKind.StringLiteralExpression))
                        .Any(literal => sensitiveTerms.Any(term =>
                            literal.Token.ValueText.Contains(term, StringComparison.OrdinalIgnoreCase))) == true)
                    .ToArray();

                Assert.That(
                    unsafeExceptions,
                    Is.Empty,
                    $"{source}: exception messages must not disclose secrets or credentials.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEnvironmentVariablesAreNotSetFromRuntimeValues()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                InvocationExpressionSyntax[] environmentSetters = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Expression.ToString() == "Environment" &&
                        memberAccess.Name.Identifier.ValueText == "SetEnvironmentVariable")
                    .ToArray();

                Assert.That(
                    environmentSetters,
                    Is.Empty,
                    $"{source}: production code must not mutate process environment variables.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenFilePathsAreNotConstructedFromUnvalidatedUserInput()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                InvocationExpressionSyntax[] filePathCompositions = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Expression.ToString() == "Path" &&
                        memberAccess.Name.Identifier.ValueText is "Combine" or "Join")
                    .ToArray();

                Assert.That(
                    filePathCompositions,
                    Is.Empty,
                    $"{source}: any user-controlled path must be canonicalised and bounded to its intended directory.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenFileOperationsDoNotUseKnownPublicWritableTemporaryDirectories()
        {
            foreach (string source in GetProductionSources())
            {
                string content = ReadProductionSource(source);

                Assert.That(
                    content,
                    Does.Not.Match(@"(?i)(?:/tmp|/var/tmp|%TEMP%|GetTempPath\s*\(\s*\))"),
                    $"{source}: sensitive files must use a dedicated directory with restricted permissions.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenArchivesAreNotExtractedWithoutExplicitResourceLimits()
        {
            foreach (string source in GetProductionSources())
            {
                string content = ReadProductionSource(source);

                Assert.That(
                    content,
                    Does.Not.Match(@"\b(?:ExtractToDirectory|ExtractToFile)\s*\("),
                    $"{source}: archive extraction must enforce total size, entry count, and compression-ratio limits.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoInsecureXmlOrObjectDeserialisationIsUsed()
        {
            string[] forbiddenTypes =
            [
                "BinaryFormatter",
                "NetDataContractSerializer",
                "SoapFormatter",
                "LosFormatter",
                "ObjectStateFormatter",
                "XmlSerializer",
                "XmlDocument",
                "XmlReader"
            ];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                string[] forbiddenUses = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Select(identifier => identifier.Identifier.ValueText)
                    .Where(name => forbiddenTypes.Contains(name, StringComparer.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.That(
                    forbiddenUses,
                    Is.Empty,
                    $"{source}: untrusted data must not be deserialised through unsafe or unconfigured serializers.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoUnsafeCryptographicOrRandomApisAreUsed()
        {
            string[] forbiddenTypes =
            [
                "MD5",
                "SHA1",
                "SHA1Managed",
                "DESCryptoServiceProvider",
                "TripleDESCryptoServiceProvider",
                "RC2CryptoServiceProvider",
                "Random"
            ];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                string[] forbiddenUses = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Select(identifier => identifier.Identifier.ValueText)
                    .Where(name => forbiddenTypes.Contains(name, StringComparer.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.That(
                    forbiddenUses,
                    Is.Empty,
                    $"{source}: security-sensitive cryptography and randomness must use approved platform APIs.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoWeakTransportOrCertificateBypassIsConfigured()
        {
            string[] forbiddenPatterns =
            [
                @"\b(?:SslProtocols\.)?(?:Ssl3|Tls|Tls11)\b",
                @"\bServerCertificateCustomValidationCallback\b",
                @"DangerousAcceptAnyServerCertificateValidator",
                @"\b(?:http|ftp|telnet)://"
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadProductionSource(source);

                foreach (string pattern in forbiddenPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(pattern),
                        $"{source}: production network communication must use secure, validated transport.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenSensitiveDataIsNotWrittenToStandardOutputDirectly()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseProductionTree(source);
                InvocationExpressionSyntax[] directConsoleWrites = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Expression.ToString() == "Console" &&
                        memberAccess.Name.Identifier.ValueText.StartsWith("Write", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    directConsoleWrites,
                    Is.Empty,
                    $"{source}: production output must use the logging abstraction with its security controls.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoDebuggingOrStackTraceDisclosureIsAdded()
        {
            string[] forbiddenPatterns =
            [
                @"\b(?:Debugger\.Break|Debugger\.Launch|Debug\.Assert)\s*\(",
                @"\b(?:StackTrace|StackTraceString)\b",
                @"\bUseDeveloperExceptionPage\s*\("
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadProductionSource(source);

                foreach (string pattern in forbiddenPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(pattern),
                        $"{source}: debugging diagnostics and stack traces must not be exposed in production.");
                }
            }
        }

        [Test]
        public void GivenProjectFiles_WhenChecked_ThenTheProductionProjectDoesNotDefineUnsafeBuildTargets()
        {
            XDocument project = XDocument.Parse(ArchitectureResources.ReadResource(
                ArchitectureResources.ProjectFilePrefix,
                "NuciLog/NuciLog.csproj"));
            string content = project.ToString(SaveOptions.DisableFormatting);

            Assert.That(content, Does.Not.Contain("AllowUnsafeBlocks"));
            Assert.That(content, Does.Not.Contain("NoWarn"));
            Assert.That(content, Does.Not.Contain("TreatWarningsAsErrors"),
                "Warning policy must remain explicit rather than bypassed by hidden project properties.");
        }

        [Test]
        public void GivenRepositoryMarkdown_WhenLoaded_ThenNoHtmlCommentsRemain()
        {
            foreach (string markdownFile in GetRepositoryMarkdownFiles())
            {
                string content = ArchitectureResources.ReadResource(
                    ArchitectureResources.RepositoryFilePrefix,
                    markdownFile);

                Assert.That(
                    RemoveFencedCodeBlocks(content),
                    Does.Not.Contain("<!--"),
                    $"{markdownFile}: GitHub documentation must not contain HTML comments outside code samples.");
            }
        }

        [Test]
        public void GivenRepositoryMarkdown_WhenLoaded_ThenEveryRelativeLinkResolvesToAnExistingFile()
        {
            IReadOnlyList<string> existingFiles = GetRepositoryMarkdownFiles()
                .Concat(GetRepositoryFilePaths())
                .ToArray();

            foreach (string markdownFile in GetRepositoryMarkdownFiles())
            {
                string content = ArchitectureResources.ReadResource(
                    ArchitectureResources.RepositoryFilePrefix,
                    markdownFile);
                string[] targets = System.Text.RegularExpressions.Regex.Matches(
                        content,
                        @"\]\((?<target>[^)#]+)(?:#[^)]*)?\)")
                    .Select(match => match.Groups["target"].Value)
                    .Where(target => target.Length > 0 &&
                        !target.Contains("://", StringComparison.Ordinal) &&
                        !target.StartsWith("mailto:", StringComparison.Ordinal))
                    .ToArray();

                foreach (string target in targets)
                {
                    string resolvedLink = ResolveRelativeLink(markdownFile, target);

                    Assert.That(
                        existingFiles,
                        Does.Contain(resolvedLink),
                        $"{markdownFile}: the relative link target '{target}' must exist.");
                }
            }
        }

        private static string ResolveRelativeLink(string markdownFile, string target)
        {
            string directory = markdownFile.Contains('/')
                ? markdownFile.Substring(0, markdownFile.LastIndexOf('/') + 1)
                : string.Empty;
            string combined = string.Concat(directory, target).Replace('\\', '/');
            List<string> segments = [];

            foreach (string segment in combined.Split('/'))
            {
                if (segment == "." || segment.Length == 0)
                {
                    continue;
                }

                if (segment == "..")
                {
                    if (segments.Count > 0)
                    {
                        segments.RemoveAt(segments.Count - 1);
                    }

                    continue;
                }

                segments.Add(segment);
            }

            return string.Join("/", segments);
        }

        private static string RemoveFencedCodeBlocks(string content)
        {
            StringBuilder builder = new();
            bool insideFence = false;

            foreach (string line in content.Split('\n'))
            {
                if (line.TrimStart().StartsWith("```", StringComparison.Ordinal))
                {
                    insideFence = !insideFence;
                    continue;
                }

                if (!insideFence)
                {
                    builder.AppendLine(line);
                }
            }

            return builder.ToString();
        }

        private static IReadOnlyList<string> GetRepositoryFilePaths()
            => ArchitectureResources.GetResourcePaths(ArchitectureResources.RepositoryFilePrefix)
                .Concat(ArchitectureResources.GetResourcePaths(ArchitectureResources.ProjectFilePrefix))
                .Concat(["LICENSE"])
                .Distinct(StringComparer.Ordinal)
                .ToArray();

        private static IReadOnlyList<string> GetRepositoryMarkdownFiles()
        {
            IReadOnlyList<string> files = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.RepositoryFilePrefix)
                .Where(path => path.EndsWith(".md", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            Assert.That(files, Is.Not.Empty, "No repository Markdown files were embedded.");

            return files;
        }

        private static IReadOnlyList<string> GetProductionSources()
        {
            IReadOnlyList<string> sources = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.ProductionSourcePrefix);

            Assert.That(sources, Is.Not.Empty, "No production source files were found.");

            return sources;
        }

        private static SyntaxTree ParseProductionTree(string source)
            => CSharpSyntaxTree.ParseText(ReadProductionSource(source), path: source);

        private static string ReadProductionSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.ProductionSourcePrefix,
                source);
    }
}
