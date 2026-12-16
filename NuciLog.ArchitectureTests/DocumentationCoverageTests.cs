using System;
using System.Collections.Generic;
using System.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class DocumentationCoverageTests
    {
        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryPublicMethodDocumentsItsParameters()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MethodDeclarationSyntax method in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(IsPublicOrProtected)
                    .Where(method => method.Modifiers.All(modifier => !modifier.IsKind(SyntaxKind.OverrideKeyword)))
                    .Where(method => !InheritsDocumentation(method)))
                {
                    string[] documentedParameters = GetDocumentedElementNames(method, "param");
                    string[] parameters = method.ParameterList.Parameters
                        .Select(parameter => parameter.Identifier.ValueText)
                        .ToArray();

                    Assert.That(
                        documentedParameters.OrderBy(name => name, StringComparer.Ordinal).ToArray(),
                        Is.EqualTo(parameters.OrderBy(name => name, StringComparer.Ordinal).ToArray()),
                        $"{source}: '{method.Identifier.ValueText}' must document exactly its parameters.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryNonVoidPublicMethodDocumentsItsReturn()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MethodDeclarationSyntax method in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(IsPublicOrProtected)
                    .Where(method => method.ReturnType.ToString() != "void")
                    .Where(method => !InheritsDocumentation(method)))
                {
                    Assert.That(
                        GetDocumentationText(method),
                        Does.Contain("<returns"),
                        $"{source}: the public method '{method.Identifier.ValueText}' must document its return value.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryPublicConstructorDocumentsItsParameters()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (ConstructorDeclarationSyntax constructor in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ConstructorDeclarationSyntax>()
                    .Where(IsPublicOrProtected))
                {
                    string[] documentedParameters = GetDocumentedElementNames(constructor, "param");
                    string[] parameters = constructor.ParameterList.Parameters
                        .Select(parameter => parameter.Identifier.ValueText)
                        .ToArray();

                    foreach (string parameter in parameters)
                    {
                        Assert.That(
                            documentedParameters,
                            Does.Contain(parameter),
                            $"{source}: the constructor must document the parameter '{parameter}'.");
                    }
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDocumentedParameterNamesMatchTheSignature()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (BaseMethodDeclarationSyntax method in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<BaseMethodDeclarationSyntax>())
                {
                    string[] parameters = method.ParameterList.Parameters
                        .Select(parameter => parameter.Identifier.ValueText)
                        .ToArray();

                    foreach (string documented in GetDocumentedElementNames(method, "param"))
                    {
                        Assert.That(
                            parameters,
                            Does.Contain(documented),
                            $"{source}: a documented parameter name must match the declared parameter to remain rename-safe.");
                    }
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryPublicEnumMemberIsDocumented()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (EnumMemberDeclarationSyntax member in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<EnumMemberDeclarationSyntax>()
                    .Where(member => member.FirstAncestorOrSelf<EnumDeclarationSyntax>()?
                        .Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)) == true))
                {
                    Assert.That(
                        HasDocumentation(member),
                        Is.True,
                        $"{source}: the public enum member '{member.Identifier.ValueText}' must carry XML documentation.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDocumentationSummariesAreGrammaticallyComplete()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (DocumentationCommentTriviaSyntax documentation in tree.GetRoot()
                    .DescendantTrivia(descendIntoTrivia: true)
                    .Select(trivia => trivia.GetStructure())
                    .OfType<DocumentationCommentTriviaSyntax>())
                {
                    foreach (XmlTextSyntax text in documentation.DescendantNodes().OfType<XmlTextSyntax>())
                    {
                        string content = string.Concat(text.TextTokens.Select(token => token.ValueText)).Trim();

                        if (content.Length == 0 || content.StartsWith("<", StringComparison.Ordinal))
                        {
                            continue;
                        }

                        Assert.That(
                            content.EndsWith(" etc", StringComparison.OrdinalIgnoreCase),
                            Is.False,
                            $"{source}: documentation must not trail off with 'etc'.");
                    }
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDocumentationUsesNoSpacesAroundAttributeEquals()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (XmlElementSyntax element in tree.GetRoot()
                    .DescendantTrivia(descendIntoTrivia: true)
                    .Select(trivia => trivia.GetStructure())
                    .OfType<DocumentationCommentTriviaSyntax>()
                    .SelectMany(documentation => documentation.DescendantNodes().OfType<XmlElementSyntax>()))
                {
                    string startTag = element.StartTag.ToString();

                    Assert.That(
                        startTag,
                        Does.Not.Match(@"\w+\s+=\s+"""),
                        $"{source}: XML documentation attributes must not pad the '=' sign with spaces.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenInterfaceMembersAreDocumented()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MemberDeclarationSyntax member in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InterfaceDeclarationSyntax>()
                    .SelectMany(interfaceDeclaration => interfaceDeclaration.Members))
                {
                    Assert.That(
                        HasDocumentation(member),
                        Is.True,
                        $"{source}: interface members must carry XML documentation that survives refactoring.");
                }
            }
        }

        private static bool IsPublicOrProtected(MemberDeclarationSyntax member)
            => GetModifiers(member).Any(modifier =>
                modifier.IsKind(SyntaxKind.PublicKeyword) ||
                modifier.IsKind(SyntaxKind.ProtectedKeyword));

        private static SyntaxTokenList GetModifiers(MemberDeclarationSyntax member)
            => member switch
            {
                BaseMethodDeclarationSyntax method => method.Modifiers,
                BaseTypeDeclarationSyntax type => type.Modifiers,
                PropertyDeclarationSyntax property => property.Modifiers,
                _ => default
            };

        private static string[] GetDocumentedElementNames(MemberDeclarationSyntax member, string elementName)
        {
            string documentation = GetDocumentationText(member);

            if (documentation.Length == 0)
            {
                return [];
            }

            return System.Text.RegularExpressions.Regex.Matches(
                    documentation,
                    $"<{elementName}\\s+name=\"(?<name>[^\"]+)\"")
                .Select(match => match.Groups["name"].Value)
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        private static string GetDocumentationText(MemberDeclarationSyntax member)
            => string.Concat(member.GetLeadingTrivia()
                .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                    trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia))
                .Select(trivia => trivia.ToFullString()));

        private static bool InheritsDocumentation(MemberDeclarationSyntax member)
            => GetDocumentationText(member).Contains("<inheritdoc", StringComparison.Ordinal);

        private static bool HasDocumentation(MemberDeclarationSyntax member)
            => member.GetLeadingTrivia().Any(trivia =>
                trivia.IsKind(SyntaxKind.SingleLineDocumentationCommentTrivia) ||
                trivia.IsKind(SyntaxKind.MultiLineDocumentationCommentTrivia));

        private static IReadOnlyList<string> GetProductionSources()
        {
            IReadOnlyList<string> sources = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.ProductionSourcePrefix);

            Assert.That(sources, Is.Not.Empty, "No production source files were found.");

            return sources;
        }

        private static SyntaxTree ParseTree(string source)
            => CSharpSyntaxTree.ParseText(
                ReadSource(source),
                new CSharpParseOptions(documentationMode: DocumentationMode.Parse),
                path: source);

        private static string ReadSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.ProductionSourcePrefix,
                source);
    }
}
