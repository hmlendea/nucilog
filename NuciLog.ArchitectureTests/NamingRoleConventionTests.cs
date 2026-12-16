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
    public sealed class NamingRoleConventionTests
    {
        [Test]
        public void GivenProductionSources_WhenChecked_ThenRequestDtoNamesEndWithRequest()
        {
            foreach (string source in GetProductionSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .Select(declaration => declaration.Identifier.ValueText)
                    .Where(name => name.EndsWith("Dto", StringComparison.Ordinal) ||
                        name.EndsWith("DTO", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: request and response contracts use the Request/Response suffixes, never a generic Dto suffix.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDataObjectTypesUseTheDocumentedSuffix()
        {
            foreach (string source in GetProductionSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .Select(declaration => declaration.Identifier.ValueText)
                    .Where(name => name.EndsWith("Entity", StringComparison.Ordinal) ||
                        name.EndsWith("Record", StringComparison.Ordinal) ||
                        name.EndsWith("ModelData", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: persistence contracts use the DataObject suffix.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenTypeNamesAreNotHungarianPrefixed()
        {
            string[] hungarianPrefixes = ["cls", "obj", "str", "int", "b", "arr"];

            foreach (string source in GetProductionSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .Select(declaration => declaration.Identifier.ValueText)
                    .Where(name => hungarianPrefixes.Any(prefix =>
                        name.Length > prefix.Length &&
                        name.StartsWith(prefix, StringComparison.Ordinal) &&
                        char.IsUpper(name[prefix.Length])))
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: type names must describe their role rather than encode a type prefix.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMethodNamesUseAVerbOrVerbPhrase()
        {
            foreach (string source in GetProductionSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(method => !method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.OverrideKeyword)))
                    .Where(method => method.Identifier.ValueText != "Main")
                    .Select(method => method.Identifier.ValueText)
                    .Where(name => name.EndsWith("Data", StringComparison.Ordinal) ||
                        name.EndsWith("Info", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: method names must express an action rather than a data noun.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoIdentifierUsesAForbiddenAbbreviation()
        {
            string[] forbiddenAbbreviations =
            [
                "Cfg",
                "Mgr",
                "Svc",
                "Temp",
                "Util",
                "Impl"
            ];

            foreach (string source in GetProductionSources())
            {
                string[] invalidIdentifiers = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .Select(declaration => declaration.Identifier.ValueText)
                    .Where(name => forbiddenAbbreviations.Any(abbreviation =>
                        name.Contains(abbreviation, StringComparison.Ordinal)))
                    .ToArray();

                Assert.That(
                    invalidIdentifiers,
                    Is.Empty,
                    $"{source}: identifiers must be spelled out rather than truncated.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNamespaceComponentsUsePascalCase()
        {
            foreach (string source in GetProductionSources())
            {
                string[] invalidSegments = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BaseNamespaceDeclarationSyntax>()
                    .SelectMany(declaration => declaration.Name.ToString().Split('.'))
                    .Where(segment => segment.Length > 0 && !char.IsUpper(segment[0]))
                    .ToArray();

                Assert.That(
                    invalidSegments,
                    Is.Empty,
                    $"{source}: namespace segments must use PascalCase.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAsyncMethodsUseTheAsyncSuffixOnlyWhenReturningTasks()
        {
            foreach (string source in GetProductionSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(method => method.Identifier.ValueText.EndsWith("Async", StringComparison.Ordinal))
                    .Where(method => !method.ReturnType.ToString().StartsWith("Task", StringComparison.Ordinal) &&
                        !method.ReturnType.ToString().StartsWith("ValueTask", StringComparison.Ordinal))
                    .Select(method => method.Identifier.ValueText)
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: the Async suffix is reserved for task-returning methods.");
            }
        }

        private static IReadOnlyList<string> GetProductionSources()
        {
            IReadOnlyList<string> sources = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.ProductionSourcePrefix);

            Assert.That(sources, Is.Not.Empty, "No production source files were found.");

            return sources;
        }

        private static SyntaxTree ParseTree(string source)
            => CSharpSyntaxTree.ParseText(
                ArchitectureResources.ReadResource(ArchitectureResources.ProductionSourcePrefix, source),
                path: source);
    }
}
