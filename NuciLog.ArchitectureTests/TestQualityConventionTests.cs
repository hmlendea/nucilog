using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

using NUnit.Framework;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class TestQualityConventionTests
    {
        [Test]
        public void GivenTestSources_WhenChecked_ThenEveryFixtureIsSealedAndDeclaresTheTestFixtureAttribute()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                foreach (ClassDeclarationSyntax fixture in document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ClassDeclarationSyntax>()
                    .Where(ContainsTests))
                {
                    Assert.That(
                        fixture.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.SealedKeyword)),
                        Is.True,
                        $"{document.Path}: test fixture '{fixture.Identifier.ValueText}' must be sealed.");

                    Assert.That(
                        HasAttribute(fixture, "TestFixture"),
                        Is.True,
                        $"{document.Path}: test fixture '{fixture.Identifier.ValueText}' must declare [TestFixture].");
                }
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenEveryTestMethodIsPublicWithAtMostSevenParameters()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                foreach (MethodDeclarationSyntax test in document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute))
                {
                    Assert.That(
                        test.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.PublicKeyword)),
                        Is.True,
                        $"{document.Path}: test method '{test.Identifier.ValueText}' must be public.");

                    Assert.That(
                        test.ParameterList.Parameters.Count,
                        Is.LessThanOrEqualTo(7),
                        $"{document.Path}: test method '{test.Identifier.ValueText}' must have at most seven parameters.");
                }
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenEveryParameterisedTestDeclaresAtLeastTwoCases()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                foreach (MethodDeclarationSyntax test in document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(method => HasAttribute(method, "TestCase")))
                {
                    int cases = test.AttributeLists
                        .SelectMany(attributeList => attributeList.Attributes)
                        .Count(attribute => attribute.Name.ToString() == "TestCase");

                    Assert.That(
                        cases,
                        Is.GreaterThanOrEqualTo(2),
                        $"{document.Path}: parameterised test '{test.Identifier.ValueText}' must declare at least two cases.");
                }
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoAlternativeTestFrameworkIsImported()
        {
            string[] forbiddenNamespaces =
            [
                "Xunit",
                "Microsoft.VisualStudio.TestTools.UnitTesting"
            ];

            foreach (SourceDocument document in GetConformingTestSources())
            {
                string[] imports = document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<UsingDirectiveSyntax>()
                    .Select(usingDirective => usingDirective.Name?.ToString() ?? string.Empty)
                    .Where(name => forbiddenNamespaces.Any(candidate =>
                        name == candidate || name.StartsWith(candidate + ".", StringComparison.Ordinal)))
                    .ToArray();

                Assert.That(
                    imports,
                    Is.Empty,
                    $"{document.Path}: tests must use the configured NUnit framework.");
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoAbsoluteMachinePathsAreEmbedded()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                Assert.That(
                    document.Content,
                    Does.Not.Match(@"[""]/(home|Users|usr|opt|var|etc)/[A-Za-z0-9._-]+"),
                    $"{document.Path}: tests must not embed machine-specific Unix paths.");

                Assert.That(
                    document.Content,
                    Does.Not.Match(@"[""][A-Za-z]:\\\\Users\\"),
                    $"{document.Path}: tests must not embed machine-specific Windows paths.");
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoInteractiveBlockingOrProcessControlCallsAreUsed()
        {
            string[] forbiddenCalls =
            [
                @"\bConsole\.ReadLine\s*\(",
                @"\bThread\.Sleep\s*\(",
                @"\bTask\.Delay\s*\(",
                @"\bEnvironment\.Exit\s*\(",
                @"\bProcess\.Start\s*\("
            ];

            foreach (SourceDocument document in GetConformingTestSources())
            {
                foreach (string forbiddenCall in forbiddenCalls)
                {
                    Assert.That(
                        document.Content,
                        Does.Not.Match(forbiddenCall),
                        $"{document.Path}: tests must not block, exit the process, or require interaction.");
                }
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenNoPragmaSuppressionOrCommentBannersExist()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                Assert.That(
                    document.Content,
                    Does.Not.Match(@"(?m)^\s*#pragma\s+warning\s+disable\b"),
                    $"{document.Path}: test diagnostics must not be hidden with pragma suppression.");

                Assert.That(
                    document.Content,
                    Does.Not.Match(@"(?m)^\s*//\s*[-=*#]{3,}"),
                    $"{document.Path}: comment banners must not group tests.");
            }
        }

        [Test]
        public void GivenTestSources_WhenChecked_ThenEveryTestHasABodyAndAnAssertionOrExpectedResult()
        {
            foreach (SourceDocument document in GetConformingTestSources())
            {
                List<string> invalidTests = [];

                foreach (MethodDeclarationSyntax test in document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute))
                {
                    bool hasBody = test.Body is not null || test.ExpressionBody is not null;
                    bool hasAssertion = test.DescendantNodes()
                        .OfType<InvocationExpressionSyntax>()
                        .Any(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                            (memberAccess.Expression.ToString() == "Assert" ||
                             memberAccess.Name.Identifier.ValueText is "Verify" or "Check"));
                    bool declaresExpectedResult = test.AttributeLists
                        .SelectMany(attributeList => attributeList.Attributes)
                        .SelectMany(attribute => attribute.ArgumentList?.Arguments ?? [])
                        .Any(argument => argument.NameEquals?.Name.Identifier.ValueText == "ExpectedResult");

                    if (!hasBody || !hasAssertion && !declaresExpectedResult)
                    {
                        invalidTests.Add(test.Identifier.ValueText);
                    }
                }

                Assert.That(
                    invalidTests,
                    Is.Empty,
                    $"{document.Path}: every test must have a body and an assertion, verification, or expected result.");
            }
        }

        [Test]
        public void GivenArchitectureTestSources_WhenChecked_ThenEveryRuleTestAssertsOrExecutesAnArchUnitRule()
        {
            foreach (SourceDocument document in GetArchitectureTestSources())
            {
                string[] testsWithoutChecks = document.Tree.GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(HasTestAttribute)
                    .Where(method => !method.DescendantNodes()
                        .OfType<InvocationExpressionSyntax>()
                        .Any(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                            (memberAccess.Expression.ToString() == "Assert" ||
                             memberAccess.Name.Identifier.ValueText is "Check" or "HasNoViolations")))
                    .Select(method => method.Identifier.ValueText)
                    .ToArray();

                Assert.That(
                    testsWithoutChecks,
                    Is.Empty,
                    $"{document.Path}: every architecture test must assert or execute an ArchUnit rule.");
            }
        }

        [Test]
        public void GivenArchitectureTestSources_WhenChecked_ThenEverySelectedSetFailsWhenEmpty()
        {
            foreach (SourceDocument document in GetArchitectureTestSources())
            {
                if (!document.Content.Contains("[Test]", StringComparison.Ordinal))
                {
                    continue;
                }

                bool usesSelector = document.Content.Contains("GetObjects(", StringComparison.Ordinal) ||
                    document.Content.Contains("GetProductionSources(", StringComparison.Ordinal) ||
                    document.Content.Contains("GetResourcePaths(", StringComparison.Ordinal);

                if (!usesSelector)
                {
                    continue;
                }

                Assert.That(
                    document.Content,
                    Does.Contain("Is.Not.Empty"),
                    $"{document.Path}: every selected set must fail when empty rather than pass vacuously.");
            }
        }

        [Test]
        public void GivenArchitectureTestSources_WhenChecked_ThenNoReflectionResolvesProductionMembersByStringName()
        {
            foreach (SourceDocument document in GetArchitectureTestSources())
            {
                Assert.That(
                    document.Content,
                    Does.Not.Match(@"GetField\s*\(\s*"""),
                    $"{document.Path}: tests must not resolve private fields by string name.");
            }
        }

        [Test]
        public void GivenTestProjects_WhenLoaded_ThenEveryTestProjectReferencesNUnitAndNotXunit()
        {
            string[] projectPaths =
            [
                "NuciLog.UnitTests/NuciLog.UnitTests.csproj",
                "NuciLog.IntegrationTests/NuciLog.IntegrationTests.csproj",
                "NuciLog.ArchitectureTests/NuciLog.ArchitectureTests.csproj"
            ];

            foreach (string projectPath in projectPaths)
            {
                XDocument project = XDocument.Parse(ArchitectureResources.ReadResource(
                    ArchitectureResources.ProjectFilePrefix,
                    projectPath));
                string[] packages = project.Descendants("PackageReference")
                    .Select(reference => reference.Attribute("Include")?.Value ?? string.Empty)
                    .ToArray();

                Assert.That(
                    packages,
                    Does.Contain("NUnit"),
                    $"{projectPath}: the test project must reference NUnit.");

                Assert.That(
                    packages.Where(package => package.StartsWith("xunit", StringComparison.OrdinalIgnoreCase)),
                    Is.Empty,
                    $"{projectPath}: xUnit is not the selected test framework.");
            }
        }

        [Test]
        public void GivenTheSolution_WhenLoaded_ThenUnitAndIntegrationProjectsAreSeparate()
        {
            XDocument solution = XDocument.Parse(ArchitectureResources.ReadResource(
                ArchitectureResources.ProjectFilePrefix,
                "NuciLog.slnx"));
            string[] projects = solution.Descendants()
                .Where(element => element.Name.LocalName == "Project")
                .Select(element => element.Attribute("Path")?.Value ?? string.Empty)
                .ToArray();

            Assert.That(projects, Does.Contain("NuciLog.UnitTests/NuciLog.UnitTests.csproj"));
            Assert.That(projects, Does.Contain("NuciLog.IntegrationTests/NuciLog.IntegrationTests.csproj"));
            Assert.That(
                projects.Count(path => path.Contains("IntegrationTests", StringComparison.Ordinal)),
                Is.EqualTo(1),
                "Integration tests must reside in exactly one dedicated project.");
        }

        private static bool ContainsTests(ClassDeclarationSyntax declaration)
            => declaration.Members.OfType<MethodDeclarationSyntax>().Any(HasTestAttribute);

        private static bool HasTestAttribute(MethodDeclarationSyntax method)
            => HasAttribute(method, "Test") || HasAttribute(method, "TestCase");

        private static bool HasAttribute(MemberDeclarationSyntax member, string attributeName)
            => member.AttributeLists
                .SelectMany(attributeList => attributeList.Attributes)
                .Any(attribute => string.Equals(attribute.Name.ToString(), attributeName, StringComparison.Ordinal));

        private static IReadOnlyList<SourceDocument> GetConformingTestSources()
            => GetSources(ArchitectureResources.IntegrationTestSourcePrefix)
                .Concat(GetSources(ArchitectureResources.ArchitectureTestSourcePrefix))
                .ToArray();

        private static IReadOnlyList<SourceDocument> GetArchitectureTestSources()
            => GetSources(ArchitectureResources.ArchitectureTestSourcePrefix);

        private static IReadOnlyList<SourceDocument> GetSources(string prefix)
        {
            IReadOnlyList<string> paths = ArchitectureResources.GetResourcePaths(prefix);

            Assert.That(paths, Is.Not.Empty, $"No sources were found for the prefix '{prefix}'.");

            return paths
                .Select(path => BuildSourceDocument(prefix, path))
                .ToArray();
        }

        private static SourceDocument BuildSourceDocument(string prefix, string path)
        {
            string content = ArchitectureResources.ReadResource(prefix, path);

            return new SourceDocument(path, content, CSharpSyntaxTree.ParseText(content, path: path));
        }
    }
}
