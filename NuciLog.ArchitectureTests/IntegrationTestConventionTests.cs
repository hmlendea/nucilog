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
    public sealed class IntegrationTestConventionTests
    {
        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenEveryFileDeclaresOneTypeWithAMatchingName()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);
                BaseTypeDeclarationSyntax[] declarations = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .ToArray();

                Assert.That(
                    declarations,
                    Has.Length.EqualTo(1),
                    $"{source}: integration test files must declare exactly one type.");

                Assert.That(
                    declarations[0].Identifier.ValueText,
                    Is.EqualTo(GetFileStem(source)),
                    $"{source}: the declared type must match the file name.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenTheyUseBlockNamespaces()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);

                Assert.That(
                    tree.GetRoot().DescendantNodes().OfType<FileScopedNamespaceDeclarationSyntax>(),
                    Is.Empty,
                    $"{source}: integration test files must use block namespaces.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenFixturesAreSealedAndEndWithTests()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (ClassDeclarationSyntax fixture in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Where(IsTestFixture))
                {
                    Assert.That(
                        fixture.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.SealedKeyword)),
                        Is.True,
                        $"{source}: the integration fixture '{fixture.Identifier.ValueText}' must be sealed.");

                    Assert.That(
                        fixture.Identifier.ValueText.EndsWith("Tests", StringComparison.Ordinal),
                        Is.True,
                        $"{source}: the integration fixture '{fixture.Identifier.ValueText}' must identify its subject and end with 'Tests'.");
                }
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenEveryTestDeclaresTheFixtureAndTestMethodAttributes()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MethodDeclarationSyntax test in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute))
                {
                    Assert.That(
                        test.Parent is ClassDeclarationSyntax fixture && IsTestFixture(fixture),
                        Is.True,
                        $"{source}: the test '{test.Identifier.ValueText}' must reside in a [TestFixture] class.");

                    Assert.That(
                        test.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)),
                        Is.True,
                        $"{source}: the test '{test.Identifier.ValueText}' must be public.");
                }
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenEveryTestUsesTheGivenWhenThenNamingForm()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                string[] invalidNames = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute)
                    .Select(test => test.Identifier.ValueText)
                    .Where(name => !name.StartsWith("Given", StringComparison.Ordinal) ||
                        !name.Contains("_When", StringComparison.Ordinal) ||
                        !name.Contains("_Then", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: integration tests must use the Given..._When..._Then... naming form.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenEveryTestContainsAnAssertion()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                List<string> assertionFreeTests = [];

                foreach (MethodDeclarationSyntax test in ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute))
                {
                    bool hasAssertion = test.DescendantNodes()
                        .OfType<InvocationExpressionSyntax>()
                        .Any(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                            memberAccess.Expression.ToString() == "Assert");

                    if (!hasAssertion)
                    {
                        assertionFreeTests.Add(test.Identifier.ValueText);
                    }
                }

                Assert.That(
                    assertionFreeTests,
                    Is.Empty,
                    $"{source}: every integration test must assert, verify, or check an expectation -> {string.Join(", ", assertionFreeTests)}.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenNoAlternativeTestFrameworkIsUsed()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxNode root = ParseTree(source).GetRoot();
                string[] alternativeNamespaces =
                [
                    "Xunit",
                    "Microsoft.VisualStudio.TestTools.UnitTesting"
                ];
                string[] alternativeAttributes = ["Fact", "Theory", "TestClass", "TestMethod"];

                Assert.That(
                    root.DescendantNodes()
                        .OfType<UsingDirectiveSyntax>()
                        .Select(usingDirective => usingDirective.Name?.ToString() ?? string.Empty)
                        .Where(nameSpace => alternativeNamespaces.Any(candidate =>
                            nameSpace == candidate || nameSpace.StartsWith(candidate + ".", StringComparison.Ordinal))),
                    Is.Empty,
                    $"{source}: integration tests must use NUnit, not an alternative framework.");

                Assert.That(
                    root.DescendantNodes()
                        .OfType<AttributeSyntax>()
                        .Select(attribute => attribute.Name.ToString())
                        .Where(name => alternativeAttributes.Contains(name, StringComparer.Ordinal)),
                    Is.Empty,
                    $"{source}: integration tests must use NUnit attributes, not alternative framework attributes.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenNoAbsoluteFileSystemPathsAreUsed()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                string content = ReadSource(source);

                Assert.That(
                    content,
                    Does.Not.Match(@"[""]/(home|usr|opt|var|etc)/"),
                    $"{source}: integration tests must not hardcode absolute Linux paths.");

                Assert.That(
                    content,
                    Does.Not.Match(@"[""][A-Za-z]:\\\\"),
                    $"{source}: integration tests must not hardcode absolute Windows paths.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenNoBlockingOrInteractiveCallsAreUsed()
        {
            string[] forbiddenCalls =
            [
                @"\bThread\.Sleep\s*\(",
                @"\bTask\.Delay\s*\(",
                @"\bConsole\.ReadLine\s*\(",
                @"\bEnvironment\.Exit\s*\(",
                @"\bDebugger\.Break\s*\("
            ];

            foreach (string source in GetIntegrationTestSources())
            {
                string content = ReadSource(source);

                foreach (string forbiddenCall in forbiddenCalls)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(forbiddenCall),
                        $"{source}: integration tests must remain deterministic and non-interactive.");
                }
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenParameterisedTestsDeclareAtLeastTwoCases()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MethodDeclarationSyntax test in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestCaseAttribute))
                {
                    int caseCount = test.AttributeLists
                        .SelectMany(attributeList => attributeList.Attributes)
                        .Count(attribute => string.Equals(attribute.Name.ToString(), "TestCase", StringComparison.Ordinal));

                    Assert.That(
                        caseCount,
                        Is.GreaterThanOrEqualTo(2),
                        $"{source}: the parameterised test '{test.Identifier.ValueText}' must declare at least two cases.");
                }
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenSetUpAndTearDownUseTheDocumentedNames()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (MethodDeclarationSyntax method in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasLifecycleAttribute))
                {
                    string attributeName = GetLifecycleAttributeName(method);

                    Assert.That(
                        method.Identifier.ValueText,
                        Is.EqualTo(attributeName),
                        $"{source}: the '[{attributeName}]' method must be named '{attributeName}'.");
                }
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenTopLevelDummyImplementationsAreInternalAndSeparate()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                SyntaxTree tree = ParseTree(source);
                BaseTypeDeclarationSyntax[] declarations = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .ToArray();

                if (declarations.Length != 1 || declarations[0] is not ClassDeclarationSyntax single)
                {
                    continue;
                }

                bool isFixture = IsTestFixture(single);

                if (isFixture)
                {
                    continue;
                }

                Assert.That(
                    single.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.InternalKeyword)),
                    Is.True,
                    $"{source}: a top-level dummy implementation outside a fixture must be internal.");
            }
        }

        [Test]
        public void GivenIntegrationTestSources_WhenChecked_ThenNoCommentBannersGroupTests()
        {
            foreach (string source in GetIntegrationTestSources())
            {
                string[] lines = ReadSource(source).Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    Assert.That(
                        lines[index].TrimStart(),
                        Does.Not.Match(@"^//\s*[-=*#]{3,}"),
                        $"{source}:{index + 1}: comment banners must not group tests.");
                }
            }
        }

        private static bool IsTestFixture(ClassDeclarationSyntax declaration)
            => declaration.AttributeLists
                .SelectMany(attributeList => attributeList.Attributes)
                .Any(attribute => string.Equals(attribute.Name.ToString(), "TestFixture", StringComparison.Ordinal));

        private static bool HasTestAttribute(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(attributeList => attributeList.Attributes)
                .Any(attribute =>
                    string.Equals(attribute.Name.ToString(), "Test", StringComparison.Ordinal) ||
                    string.Equals(attribute.Name.ToString(), "TestCase", StringComparison.Ordinal));

        private static bool HasTestCaseAttribute(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(attributeList => attributeList.Attributes)
                .Any(attribute => string.Equals(attribute.Name.ToString(), "TestCase", StringComparison.Ordinal));

        private static bool HasLifecycleAttribute(MethodDeclarationSyntax method)
            => !string.IsNullOrEmpty(GetLifecycleAttributeName(method));

        private static string GetLifecycleAttributeName(MethodDeclarationSyntax method)
            => method.AttributeLists
                .SelectMany(attributeList => attributeList.Attributes)
                .Select(attribute => attribute.Name.ToString())
                .FirstOrDefault(name => name is "SetUp" or "TearDown" or "OneTimeSetUp" or "OneTimeTearDown") ?? string.Empty;

        private static IReadOnlyList<string> GetIntegrationTestSources()
        {
            IReadOnlyList<string> sources = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.IntegrationTestSourcePrefix);

            Assert.That(sources, Is.Not.Empty, "No integration test source files were found.");

            return sources;
        }

        private static string ReadSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.IntegrationTestSourcePrefix,
                source);

        private static SyntaxTree ParseTree(string source)
            => CSharpSyntaxTree.ParseText(ReadSource(source), path: source);

        private static string GetFileStem(string source)
        {
            string fileName = source.Substring(source.LastIndexOf('/') + 1);

            return fileName.Substring(0, fileName.LastIndexOf('.'));
        }
    }
}
