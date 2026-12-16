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
    public sealed class CollectionAndSerialisationConventionTests
    {
        [Test]
        public void GivenProductionPublicMembers_WhenChecked_ThenCollectionContractsUseIEnumerable()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MemberDeclarationSyntax member in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MemberDeclarationSyntax>()
                    .Where(IsPublicOrProtected))
                {
                    foreach (TypeSyntax type in GetDeclaredTypes(member))
                    {
                        if (!IsConcreteCollection(type))
                        {
                            continue;
                        }

                        Assert.That(
                            IsXmlSerialisedDataObject(member),
                            Is.True,
                            $"{source}: public and protected collection contracts must use IEnumerable<T> unless they are XML-serialised data objects.");
                    }
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoConcreteCollectionConstructionIsUsedInsteadOfACollectionExpression()
        {
            string[] forbiddenConstructions =
            [
                @"new\s+List<",
                @"new\s+Dictionary<",
                @"new\s+HashSet<",
                @"new\s+Queue<",
                @"new\s+Stack<"
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadSource(source);

                foreach (string forbiddenConstruction in forbiddenConstructions)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(forbiddenConstruction),
                        $"{source}: inline collections must use C# 12 collection expressions.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoToListOrToArrayMaterialisationIsUsedForContractConvenience()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                InvocationExpressionSyntax[] materialisations = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Name.Identifier.ValueText is "ToList" or "ToArray")
                    .Where(invocation => invocation.Ancestors().OfType<ReturnStatementSyntax>().Any() ||
                        invocation.Ancestors().OfType<ArrowExpressionClauseSyntax>().Any())
                    .ToArray();

                Assert.That(
                    materialisations,
                    Is.Empty,
                    $"{source}: collection interfaces must not be satisfied with ToList()/ToArray() copies.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDictionaryLookupsUseTryGetValue()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                string[] containsKeyThenIndex = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IfStatementSyntax>()
                    .Where(statement => statement.Condition.ToString().EndsWith(".ContainsKey", StringComparison.Ordinal) ||
                        statement.Condition.ToString().Contains(".ContainsKey(", StringComparison.Ordinal))
                    .Select(statement => statement.Condition.ToString())
                    .ToArray();

                Assert.That(
                    containsKeyThenIndex,
                    Is.Empty,
                    $"{source}: dictionary lookups must use TryGetValue rather than ContainsKey followed by an indexer.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenJsonSerializerOptionsAreNotAllocatedRepeatedly()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                ObjectCreationExpressionSyntax[] optionsAllocations = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ObjectCreationExpressionSyntax>()
                    .Where(creation => creation.Type.ToString() == "JsonSerializerOptions")
                    .Where(creation => creation.Ancestors()
                        .OfType<MemberDeclarationSyntax>()
                        .All(member => member is not FieldDeclarationSyntax))
                    .ToArray();

                Assert.That(
                    optionsAllocations,
                    Is.Empty,
                    $"{source}: reusable JsonSerializerOptions instances must be shared static readonly fields.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoJsonSerialiserAttributesAreAppliedToTheSettingsModel()
        {
            string[] forbiddenAttributes =
            [
                "JsonPropertyName",
                "JsonIgnore",
                "JsonConverter",
                "ConfigurationKeyName"
            ];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                string[] attributes = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<AttributeSyntax>()
                    .Select(attribute => attribute.Name.ToString())
                    .Where(name => forbiddenAttributes.Contains(name, StringComparer.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.That(
                    attributes,
                    Is.Empty,
                    $"{source}: the settings model binds by camelCase key name without mapping attributes.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoLegacyNonGenericCollectionsAreUsed()
        {
            string[] forbiddenTypes = ["ArrayList", "Hashtable", "Queue", "Stack", "SortedList"];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                string[] offenders = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ObjectCreationExpressionSyntax>()
                    .Select(creation => creation.Type.ToString())
                    .Where(type => forbiddenTypes.Contains(type, StringComparer.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.That(
                    offenders,
                    Is.Empty,
                    $"{source}: legacy non-generic collections must not be used.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoArrayTypesAreDeclaredAsPublicParameters()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                ParameterSyntax[] arrayParameters = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ParameterSyntax>()
                    .Where(parameter => parameter.Type is ArrayTypeSyntax)
                    .Where(parameter => parameter.FirstAncestorOrSelf<MemberDeclarationSyntax>() is
                        MethodDeclarationSyntax method &&
                        method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)))
                    .ToArray();

                Assert.That(
                    arrayParameters,
                    Is.Empty,
                    $"{source}: public parameters expose IEnumerable<T> rather than arrays.");
            }
        }

        private static bool IsPublicOrProtected(MemberDeclarationSyntax member)
            => GetModifiers(member).Any(modifier =>
                modifier.IsKind(SyntaxKind.PublicKeyword) ||
                modifier.IsKind(SyntaxKind.ProtectedKeyword));

        private static SyntaxTokenList GetModifiers(MemberDeclarationSyntax member)
            => member switch
            {
                BaseTypeDeclarationSyntax typeDeclaration => typeDeclaration.Modifiers,
                MethodDeclarationSyntax method => method.Modifiers,
                PropertyDeclarationSyntax property => property.Modifiers,
                FieldDeclarationSyntax field => field.Modifiers,
                _ => default
            };

        private static IEnumerable<TypeSyntax> GetDeclaredTypes(MemberDeclarationSyntax member)
        {
            if (member is PropertyDeclarationSyntax property)
            {
                return [property.Type];
            }

            if (member is MethodDeclarationSyntax method)
            {
                return method.ParameterList.Parameters
                    .Select(parameter => parameter.Type)
                    .Where(type => type is not null)
                    .Cast<TypeSyntax>()
                    .Append(method.ReturnType);
            }

            if (member is FieldDeclarationSyntax field && IsPublicOrProtected(field))
            {
                return [field.Declaration.Type];
            }

            return [];
        }

        private static bool IsConcreteCollection(TypeSyntax type)
        {
            string name = type.ToString();

            return name.StartsWith("List<", StringComparison.Ordinal) ||
                name.StartsWith("IList<", StringComparison.Ordinal) ||
                name.StartsWith("IReadOnlyList<", StringComparison.Ordinal) ||
                name.StartsWith("HashSet<", StringComparison.Ordinal) ||
                name.StartsWith("Dictionary<", StringComparison.Ordinal) ||
                name.StartsWith("IReadOnlyCollection<", StringComparison.Ordinal) ||
                name.EndsWith("[]", StringComparison.Ordinal);
        }

        private static bool IsXmlSerialisedDataObject(MemberDeclarationSyntax member)
            => GetOwningTypeName(member).EndsWith("DataObject", StringComparison.Ordinal);

        private static string GetOwningTypeName(MemberDeclarationSyntax member)
            => member.Ancestors()
                .OfType<BaseTypeDeclarationSyntax>()
                .Select(declaration => declaration.Identifier.ValueText)
                .FirstOrDefault() ?? string.Empty;

        private static IReadOnlyList<string> GetProductionSources()
        {
            IReadOnlyList<string> sources = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.ProductionSourcePrefix);

            Assert.That(sources, Is.Not.Empty, "No production source files were found.");

            return sources;
        }

        private static SyntaxTree ParseTree(string source)
            => CSharpSyntaxTree.ParseText(ReadSource(source), path: source);

        private static string ReadSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.ProductionSourcePrefix,
                source);
    }
}
