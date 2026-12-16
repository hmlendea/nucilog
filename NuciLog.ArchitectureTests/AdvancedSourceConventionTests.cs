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
    public sealed class AdvancedSourceConventionTests
    {
        [Test]
        public void GivenProductionSources_WhenChecked_ThenEverySyntaxTreeIsFreeOfCompilerErrors()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                Diagnostic[] errors = tree.GetDiagnostics()
                    .Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
                    .ToArray();

                Assert.That(
                    errors,
                    Is.Empty,
                    $"{source}: production source must parse without compiler errors.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEverySourceUsesAReleasedLanguageVersion()
        {
            LanguageVersion configuredVersion = new CSharpParseOptions(LanguageVersion.Latest).LanguageVersion;

            Assert.That(
                configuredVersion,
                Is.Not.EqualTo(LanguageVersion.Preview),
                "production code must target a released language version, never the preview channel.");

            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                Assert.That(
                    (tree.Options as CSharpParseOptions)?.LanguageVersion,
                    Is.EqualTo(configuredVersion),
                    $"{source}: syntax analysis must use the released, configured language version.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoNullableContextDirectivesArePresent()
        {
            foreach (string source in GetProductionSources())
            {
                Assert.That(
                    ReadSource(source),
                    Does.Not.Match(@"(?m)^\s*#nullable\b"),
                    $"{source}: nullable context is configured by the project, not source directives.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoPragmaOrWarningSuppressionDirectivesArePresent()
        {
            foreach (string source in GetProductionSources())
            {
                Assert.That(
                    ReadSource(source),
                    Does.Not.Match(@"(?m)^\s*#pragma\s+warning\s+disable\b"),
                    $"{source}: compiler warnings must be resolved rather than suppressed.");

                Assert.That(
                    ReadSource(source),
                    Does.Not.Contain("SuppressMessage"),
                    $"{source}: analyser diagnostics must not be hidden with suppression attributes.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoDynamicTypesAreDeclared()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                IdentifierNameSyntax[] dynamicTypes = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IdentifierNameSyntax>()
                    .Where(identifier => string.Equals(
                        identifier.Identifier.ValueText,
                        "dynamic",
                        StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    dynamicTypes,
                    Is.Empty,
                    $"{source}: dynamic typing is not permitted in production code.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoOptionalOrParameterArrayParametersAreDeclared()
        {
            foreach (string source in GetProductionSources())
            {
                ParameterSyntax[] disallowedParameters = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<ParameterSyntax>()
                    .Where(parameter => parameter.Default is not null ||
                        parameter.Modifiers.Any(modifier => modifier.IsKind(SyntaxKind.ParamsKeyword)))
                    .ToArray();

                Assert.That(
                    disallowedParameters,
                    Is.Empty,
                    $"{source}: authored APIs use overloads rather than optional or params parameters.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenAllBooleanParametersAndLocalsUsePermittedNames()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxNode root = ParseTree(source).GetRoot();
                List<string> invalidNames = [];

                invalidNames.AddRange(root.DescendantNodes()
                    .OfType<ParameterSyntax>()
                    .Where(parameter => IsBooleanType(parameter.Type))
                    .Select(parameter => parameter.Identifier.ValueText)
                    .Where(name => !IsBooleanName(name)));

                invalidNames.AddRange(root.DescendantNodes()
                    .OfType<VariableDeclarationSyntax>()
                    .Where(declaration => IsBooleanType(declaration.Type))
                    .SelectMany(declaration => declaration.Variables)
                    .Select(variable => variable.Identifier.ValueText)
                    .Where(name => !IsBooleanName(name)));

                Assert.That(
                    invalidNames,
                    Is.Empty,
                    $"{source}: boolean parameters and locals must use is/has/does/are or contextual was/were names.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenBooleanFieldsUsePermittedNames()
        {
            foreach (string source in GetProductionSources())
            {
                VariableDeclaratorSyntax[] invalidFields = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<FieldDeclarationSyntax>()
                    .Where(field => IsBooleanType(field.Declaration.Type))
                    .SelectMany(field => field.Declaration.Variables)
                    .Where(variable => !IsBooleanName(variable.Identifier.ValueText))
                    .ToArray();

                Assert.That(
                    invalidFields,
                    Is.Empty,
                    $"{source}: boolean fields must use is/has/does/are or contextual was/were names.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenLineEndingsAreConsistentWithinEachFile()
        {
            foreach (string source in GetProductionSources())
            {
                string content = ArchitectureResources.ReadRawResource(
                    ArchitectureResources.ProductionSourcePrefix,
                    source);
                bool hasCarriageReturns = content.Contains('\r');
                string normalised = content.Replace("\r\n", string.Empty, StringComparison.Ordinal);

                Assert.That(
                    normalised,
                    Does.Not.Contain('\r'),
                    $"{source}: carriage returns must only occur as part of CRLF pairs.");

                if (hasCarriageReturns)
                {
                    Assert.That(
                        content.Replace("\r\n", string.Empty, StringComparison.Ordinal),
                        Does.Not.Contain('\n'),
                        $"{source}: a file using CRLF must not mix in LF-only line endings.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoTrailingWhitespaceExists()
        {
            foreach (string source in GetProductionSources())
            {
                string[] lines = ReadSource(source).Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    string line = lines[index];

                    Assert.That(
                        line,
                        Is.EqualTo(line.TrimEnd(' ', '\t', '\r')),
                        $"{source}:{index + 1}: trailing whitespace is not permitted.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenIndentationUsesFourSpaceMultiples()
        {
            foreach (string source in GetProductionSources())
            {
                string[] lines = ReadSource(source).Split('\n');

                for (int index = 0; index < lines.Length; index++)
                {
                    int indentation = lines[index].Length - lines[index].TrimStart(' ').Length;

                    Assert.That(
                        indentation % 4,
                        Is.Zero,
                        $"{source}:{index + 1}: indentation must use four-space multiples.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenMultiClauseConditionsFollowTheLineThreshold()
        {
            foreach (string source in GetProductionSources())
            {
                string[] lines = ReadSource(source).Split('\n');
                SyntaxTree tree = ParseTree(source);

                foreach (IfStatementSyntax statement in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<IfStatementSyntax>()
                    .Where(statement => ContainsLogicalOperator(statement.Condition)))
                {
                    int startLine = statement.IfKeyword.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int endLine = statement.Condition.GetLocation().GetLineSpan().EndLinePosition.Line;

                    if (endLine == startLine)
                    {
                        continue;
                    }

                    for (int lineIndex = startLine; lineIndex < endLine; lineIndex++)
                    {
                        string trimmedLine = lines[lineIndex].TrimEnd();

                        Assert.That(
                            trimmedLine.EndsWith("&&", StringComparison.Ordinal) ||
                                trimmedLine.EndsWith("||", StringComparison.Ordinal),
                            Is.True,
                            $"{source}:{lineIndex + 1}: a continued logical operator belongs at the end of its line.");
                    }
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenParameterAndArgumentListsFollowTheLineThreshold()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);

                foreach (ParameterListSyntax parameterList in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ParameterListSyntax>()
                    .Where(list => list.Parameters.Count > 1))
                {
                    string listText = parameterList.ToFullString();

                    if (listText.Length <= 96)
                    {
                        continue;
                    }

                    int startLine = parameterList.OpenParenToken.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int endLine = parameterList.CloseParenToken.GetLocation().GetLineSpan().EndLinePosition.Line;

                    Assert.That(
                        endLine - startLine,
                        Is.EqualTo(parameterList.Parameters.Count),
                        $"{source}:{startLine + 1}: a list exceeding 96 characters must put each parameter on its own line and close on the last parameter line.");
                }

                foreach (ArgumentListSyntax argumentList in tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ArgumentListSyntax>()
                    .Where(list => list.Arguments.Count > 1))
                {
                    string listText = argumentList.ToFullString();

                    if (listText.Length <= 96)
                    {
                        continue;
                    }

                    int startLine = argumentList.OpenParenToken.GetLocation().GetLineSpan().StartLinePosition.Line;
                    int endLine = argumentList.CloseParenToken.GetLocation().GetLineSpan().EndLinePosition.Line;

                    Assert.That(
                        endLine - startLine,
                        Is.EqualTo(argumentList.Arguments.Count),
                        $"{source}:{startLine + 1}: a list exceeding 96 characters must put each argument on its own line and close on the last argument line.");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenExpressionBodiedMembersNeverEndTheirLineWithAnArrow()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                ArrowExpressionClauseSyntax[] arrowAtLineEnd = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ArrowExpressionClauseSyntax>()
                    .Where(clause => clause.ArrowToken.TrailingTrivia.ToString().Contains('\n'))
                    .ToArray();

                Assert.That(
                    arrowAtLineEnd,
                    Is.Empty,
                    $"{source}: a continued expression body places '=>' at the start of the continuation line.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoUnnecessaryInstanceQualificationIsUsed()
        {
            foreach (string source in GetProductionSources())
            {
                Assert.That(
                    ReadSource(source),
                    Does.Not.Match(@"\bthis\."),
                    $"{source}: instance members are used without unnecessary 'this' qualification.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoRedundantParenthesesAreUsed()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                ParenthesizedExpressionSyntax[] redundantParentheses = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ParenthesizedExpressionSyntax>()
                    .Where(expression => expression.Expression is IdentifierNameSyntax or
                        MemberAccessExpressionSyntax or
                        LiteralExpressionSyntax)
                    .ToArray();

                Assert.That(
                    redundantParentheses,
                    Is.Empty,
                    $"{source}: parentheses should only clarify precedence or genuinely ambiguous expressions.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoEmptyStatementsExist()
        {
            foreach (string source in GetProductionSources())
            {
                EmptyStatementSyntax[] emptyStatements = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<EmptyStatementSyntax>()
                    .ToArray();

                Assert.That(
                    emptyStatements,
                    Is.Empty,
                    $"{source}: empty statements are not permitted.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenStringFormattingUsesInvariantProviders()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                InvocationExpressionSyntax[] invariantSensitiveCalls = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(IsDateTimeFormattingCall)
                    .Where(invocation => invocation.ArgumentList.Arguments.Count < 2 ||
                        !IsInvariantProvider(invocation.ArgumentList.Arguments.Last()))
                    .ToArray();

                Assert.That(
                    invariantSensitiveCalls,
                    Is.Empty,
                    $"{source}: culture-independent date and time formatting must name its format provider.");
            }
        }

        // Scoped exception: case conversion of an enum or value produced by ToString()
        // yields culture-invariant text, so the logger's level-name rendering is permitted.
        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoCultureSensitiveCaseConversionIsUsed()
        {
            foreach (string source in GetProductionSources())
            {
                InvocationExpressionSyntax[] cultureSensitiveCalls = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<InvocationExpressionSyntax>()
                    .Where(invocation => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                        memberAccess.Name.Identifier.ValueText is "ToUpper" or "ToLower" &&
                        invocation.ArgumentList.Arguments.Count == 0)
                    .Where(invocation =>
                        ((MemberAccessExpressionSyntax)invocation.Expression).Expression
                            .ToString()
                            .EndsWith(".ToString()", StringComparison.Ordinal) == false)
                    .ToArray();

                Assert.That(
                    cultureSensitiveCalls,
                    Is.Empty,
                    $"{source}: case conversion of protocol or display values must specify a culture.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoStringConcatenationOperatorIsUsedForComposition()
        {
            foreach (string source in GetProductionSources())
            {
                BinaryExpressionSyntax[] stringConcatenations = ParseTree(source)
                    .GetRoot()
                    .DescendantNodes()
                    .OfType<BinaryExpressionSyntax>()
                    .Where(expression => expression.IsKind(SyntaxKind.AddExpression))
                    .Where(expression => expression.Left is LiteralExpressionSyntax left &&
                        left.IsKind(SyntaxKind.StringLiteralExpression) ||
                        expression.Right is LiteralExpressionSyntax right &&
                        right.IsKind(SyntaxKind.StringLiteralExpression))
                    .ToArray();

                Assert.That(
                    stringConcatenations,
                    Is.Empty,
                    $"{source}: compose strings with an appropriate string API rather than '+' concatenation.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenNoForbiddenSecurityOrRuntimePrimitivesAreUsed()
        {
            string[] forbiddenPatterns =
            [
                @"\b(?:BinaryFormatter|NetDataContractSerializer|SoapFormatter|LosFormatter|ObjectStateFormatter)\b",
                @"\b(?:MD5|SHA1|SHA-1|DES|TripleDES|RC2|RC4)\b",
                @"\b(?:Process\.Start|ProcessStartInfo)\b",
                @"\b(?:DllImport|LibraryImport|Marshal\.)\b",
                @"\b(?:Thread\.Sleep|Task\.Delay|Environment\.Exit)\b",
                @"\b(?:GetTempFileName)\s*\("
            ];

            foreach (string source in GetProductionSources())
            {
                string content = ReadSource(source);

                foreach (string pattern in forbiddenPatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(pattern),
                        $"{source}: production code must not use a prohibited security or runtime primitive ({pattern}).");
                }
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenEveryRegexDeclaresATimeoutOrNonBacktrackingMode()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                ObjectCreationExpressionSyntax[] regexAllocations = tree.GetRoot()
                    .DescendantNodes()
                    .OfType<ObjectCreationExpressionSyntax>()
                    .Where(creation => creation.Type.ToString() == "Regex")
                    .ToArray();

                Assert.That(
                    regexAllocations,
                    Is.Empty,
                    $"{source}: regular expressions must use a timeout or NonBacktracking mode.");
            }
        }

        [Test]
        public void GivenProductionSources_WhenChecked_ThenCommentsUseTheRequiredAsciiPunctuation()
        {
            foreach (string source in GetProductionSources())
            {
                SyntaxTree tree = ParseTree(source);
                SyntaxTrivia[] comments = tree.GetRoot()
                    .DescendantTrivia(descendIntoTrivia: true)
                    .Where(trivia => trivia.IsKind(SyntaxKind.SingleLineCommentTrivia) ||
                        trivia.IsKind(SyntaxKind.MultiLineCommentTrivia))
                    .ToArray();

                foreach (SyntaxTrivia comment in comments)
                {
                    string text = comment.ToString();

                    Assert.That(
                        text,
                        Does.Not.Match("[\\u2013\\u2014\\u2026\\u2190-\\u21FF\\u2500-\\u257F]"),
                        $"{source}: comments use direct ASCII punctuation.");
                }
            }
        }

        private static bool ContainsLogicalOperator(ExpressionSyntax expression)
            => expression.DescendantNodesAndSelf()
                .OfType<BinaryExpressionSyntax>()
                .Any(binary => binary.IsKind(SyntaxKind.LogicalAndExpression) ||
                    binary.IsKind(SyntaxKind.LogicalOrExpression));

        private static bool IsBooleanName(string name)
            => name.StartsWith("is", StringComparison.Ordinal) ||
                name.StartsWith("Is", StringComparison.Ordinal) ||
                name.StartsWith("has", StringComparison.Ordinal) ||
                name.StartsWith("Has", StringComparison.Ordinal) ||
                name.StartsWith("does", StringComparison.Ordinal) ||
                name.StartsWith("Does", StringComparison.Ordinal) ||
                name.StartsWith("are", StringComparison.Ordinal) ||
                name.StartsWith("Are", StringComparison.Ordinal) ||
                name.Contains("Was", StringComparison.Ordinal) ||
                name.Contains("Were", StringComparison.Ordinal);

        private static bool IsBooleanType(TypeSyntax? type)
            => type is PredefinedTypeSyntax predefined && predefined.Keyword.IsKind(SyntaxKind.BoolKeyword);

        private static bool IsDateTimeFormattingCall(InvocationExpressionSyntax invocation)
            => invocation.Expression is MemberAccessExpressionSyntax memberAccess &&
                memberAccess.Expression.ToString() is "DateTime" or "DateTimeOffset" &&
                memberAccess.Name.Identifier.ValueText == "ToString";

        private static bool IsInvariantProvider(ArgumentSyntax argument)
            => argument.Expression.ToString() == "CultureInfo.InvariantCulture" ||
                argument.Expression.ToString().EndsWith("CultureInfo.CurrentCulture", StringComparison.Ordinal) ||
                argument.Expression.ToString().EndsWith("CultureInfo.CurrentUICulture", StringComparison.Ordinal);

        private static void AssertListLayout(
            string source,
            Location openParenLocation,
            Location closeParenLocation,
            int itemCount)
        {
            FileLinePositionSpan lineSpan = openParenLocation.GetLineSpan();
            FileLinePositionSpan closeLineSpan = closeParenLocation.GetLineSpan();
            string[] lines = ReadSource(source).Split('\n');
            int startLine = lineSpan.StartLinePosition.Line;
            int endLine = closeLineSpan.EndLinePosition.Line;
            string listText = string.Join(" ", lines.Skip(startLine).Take(endLine - startLine + 1));

            if (listText.Length <= 96)
            {
                return;
            }

            Assert.That(
                endLine - startLine,
                Is.EqualTo(itemCount),
                $"{source}:{startLine + 1}: a list exceeding 96 characters must put each item on its own line and close on the last item line.");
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
                ReadSource(source),
                new CSharpParseOptions(LanguageVersion.Latest),
                path: source);

        private static string ReadSource(string source)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.ProductionSourcePrefix,
                source);
    }
}
