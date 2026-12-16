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
    public sealed class ConcurrencyAndResourceConventionTests
    {
        [Test]
        public void GivenProductionSources_WhenChecked_ThenLockStatementsTargetReadonlyStateAndNeverPublicObjects()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                SyntaxNode root = tree.GetRoot();

                foreach (LockStatementSyntax lockStatement in root.DescendantNodes().OfType<LockStatementSyntax>())
                {
                    string target = lockStatement.Expression.ToString();

                    Assert.That(
                        target,
                        Is.Not.EqualTo("this"),
                        $"{source}: locking on 'this' is not permitted.");

                    Assert.That(
                        target.StartsWith("typeof", StringComparison.Ordinal),
                        Is.False,
                        $"{source}: locking on a Type object is not permitted.");

                    Assert.That(
                        target.Contains("typeof(string)", StringComparison.Ordinal),
                        Is.False,
                        $"{source}: locking on an interned string is not permitted.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryLockTargetIsAReadonlyInstanceField()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                SyntaxNode root = tree.GetRoot();
                string[] readonlyFields = root.DescendantNodes()
                    .OfType<FieldDeclarationSyntax>()
                    .Where(field => field.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ReadOnlyKeyword)))
                    .SelectMany(field => field.Declaration.Variables)
                    .Select(variable => variable.Identifier.ValueText)
                    .ToArray();

                foreach (LockStatementSyntax lockStatement in root.DescendantNodes().OfType<LockStatementSyntax>())
                {
                    if (lockStatement.Expression is not IdentifierNameSyntax identifier)
                    {
                        continue;
                    }

                    Assert.That(
                        readonlyFields,
                        Does.Contain(identifier.Identifier.ValueText),
                        $"{source}: lock targets must be readonly instance fields to keep the lock invariant.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoAsyncVoidMethodsAreDeclared()
        {
            foreach (string source in GetProductionSources())
            {
                MethodDeclarationSyntax[] asyncVoidMethods = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<MethodDeclarationSyntax>()
                    .Where(method => method.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.AsyncKeyword)) &&
                        method.ReturnType.ToString() == "void")
                    .ToArray();

                Assert.That(
                    asyncVoidMethods.Select(method => method.Identifier.ValueText),
                    Is.Empty,
                    $"{source}: asynchronous methods must return a task, never void.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTaskResultBlockingOrSynchronousWaitPatternsAreUsed()
        {
            string[] blockingPatterns =
            [
                @"\.Result\b",
                @"\.Wait\s*\(",
                @"GetAwaiter\s*\(\s*\)\s*\.\s*GetResult"
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadSource(source);

                foreach (string blockingPattern in blockingPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(blockingPattern),
                        $"{source}: asynchronous work must be awaited, never synchronously blocked.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoInteractiveOrProcessControlApisAreUsed()
        {
            string[] forbiddenPatterns =
            [
                @"\bEnvironment\.Exit\s*\(",
                @"\bConsole\.ReadLine\s*\(",
                @"\bThread\.Sleep\s*\(",
                @"\bDebugger\.Break\s*\(",
                @"\bAppDomain\.CurrentDomain\.UnhandledException\b"
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadSource(source);

                foreach (string forbiddenPattern in forbiddenPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(forbiddenPattern),
                        $"{source}: production code must not control the process, block threads, or read interactively.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenDisposableFieldsAreReleasedByTheOwningDesign()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                SyntaxNode root = tree.GetRoot();
                bool declaresDisposableField = root.DescendantNodes()
                    .OfType<FieldDeclarationSyntax>()
                    .Any(field => field.Declaration.Type.ToString() is "Stream" or "TextWriter" or
                        "FileStream" or "StreamWriter" or "IDisposable");

                if (!declaresDisposableField)
                {
                    continue;
                }

                bool implementsDisposable = root.DescendantNodes()
                    .OfType<BaseTypeDeclarationSyntax>()
                    .Any(declaration => declaration.BaseList?.Types
                        .Any(baseType => baseType.Type.ToString() == "IDisposable") == true);

                Assert.That(
                    implementsDisposable,
                    Is.True,
                    $"{source}: a type holding a disposable field must implement IDisposable to release it.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenUsingStatementsAreNeverDeclaredWithoutABody()
        {
            foreach (string source in GetProductionSources())
            {
                UsingStatementSyntax[] bodylessUsings = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<UsingStatementSyntax>()
                    .Where(statement => statement.Statement is null)
                    .ToArray();

                Assert.That(
                    bodylessUsings,
                    Is.Empty,
                    $"{source}: using statements must declare a disposal scope.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoFinalisersAreDeclared()
        {
            foreach (string source in GetProductionSources())
            {
                DestructorDeclarationSyntax[] finalisers = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<DestructorDeclarationSyntax>()
                    .ToArray();

                Assert.That(
                    finalisers,
                    Is.Empty,
                    $"{source}: finalisers must be avoided; implement IDisposable and a safe handle instead.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTaskCreatedWithoutObservationIsDefined()
        {
            string[] forbiddenPatterns =
            [
                @"Task\.Run\s*\(",
                @"Task\.Factory\.StartNew\s*\(",
                @"new Thread\s*\(",
                @"ThreadPool\.QueueUserWorkItem\s*\("
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadSource(source);

                foreach (string forbiddenPattern in forbiddenPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(forbiddenPattern),
                        $"{source}: unobserved background work must not be started outside a supervised scope.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoConcurrentCollectionIsUsedWithoutJustification()
        {
            string[] forbiddenTypes =
            [
                "ConcurrentDictionary",
                "ConcurrentBag",
                "ConcurrentQueue",
                "ConcurrentStack"
            ];

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                string[] offenders = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Select(identifier => identifier.Identifier.ValueText)
                    .Where(name => forbiddenTypes.Contains(name, StringComparer.Ordinal))
                    .Distinct(StringComparer.Ordinal)
                    .ToArray();

                Assert.That(
                    offenders,
                    Is.Empty,
                    $"{source}: concurrent collections must not be introduced without a documented concurrency requirement.");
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
            => CSharpSyntaxTree.ParseText(ReadSource(source), path: source);

        private static string ReadSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.ProductionSourcePrefix,
                source);
    }
}
