using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;

using NUnit.Framework;

namespace NuciLog.ArchitectureTests
{
    [TestFixture]
    public sealed class WorkflowConventionTests
    {
        [Test]
        public void GivenWorkflows_WhenLoaded_ThenEveryWorkflowFileExistsAndDeclaresAName()
        {
            IReadOnlyList<string> workflows = GetWorkflowPaths();

            Assert.That(workflows, Is.Not.Empty, "No GitHub Actions workflow files were found.");

            foreach (string workflow in workflows)
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Match(@"(?m)^name:\s*\S"),
                    $"{workflow}: every workflow must declare a name.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenEveryWorkflowDeclaresATrigger()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Match(@"(?m)^on:"),
                    $"{workflow}: every workflow must declare its triggers.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenEveryWorkflowDeclaresJobs()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Match(@"(?m)^jobs:\s*$"),
                    $"{workflow}: every workflow must declare a jobs section.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenEveryCheckoutAndSetupActionIsVersionPinned()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);
                string[] unpinned = Regex.Matches(content, @"uses:\s*(?<action>[^\s@]+)@(?<ref>\S+)")
                    .Select(match => match.Value)
                    .Where(usage => usage.EndsWith("@main", StringComparison.Ordinal) ||
                        usage.EndsWith("@master", StringComparison.Ordinal) ||
                        usage.EndsWith("@latest", StringComparison.Ordinal))
                    .ToArray();

                Assert.That(
                    unpinned,
                    Is.Empty,
                    $"{workflow}: actions must reference a released version, never a floating branch.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenNoWorkflowUsesThePullRequestTargetTrigger()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Not.Contain("pull_request_target"),
                    $"{workflow}: the privileged pull_request_target trigger must not be used.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenNoWorkflowGrantsWriteAllPermissions()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Not.Contain("write-all"),
                    $"{workflow}: workflows must grant narrowly scoped permissions, never write-all.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenNoWorkflowHardcodesASecretValue()
        {
            string[] sensitivePatterns =
            [
                @"(?i)\b(?:password|passwd|pwd|passphrase|api[_-]?key|token|secret)\s*[:=]\s*[""'][^""'$]{8,}[""']"
            ];

            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                foreach (string sensitivePattern in sensitivePatterns)
                {
                    Assert.That(
                        content,
                        Does.Not.Match(sensitivePattern),
                        $"{workflow}: secrets must be read from the secrets context or OIDC, never hardcoded.");
                }
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenSecretUsageIsRestrictedToTheSecretsContext()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);
                MatchCollection secretReferences = Regex.Matches(
                    content,
                    @"\$\{\{\s*(?<expression>secrets\.[A-Za-z0-9_]+)\s*\}\}");

                foreach (Match reference in secretReferences)
                {
                    Assert.That(
                        reference.Groups["expression"].Value,
                        Does.StartWith("secrets."),
                        $"{workflow}: secret references must use the secrets context.");
                }
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenNoObsoleteOutputCommandsAreUsed()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Not.Match(@"::set-output\b"),
                    $"{workflow}: the deprecated set-output workflow command must be replaced by $GITHUB_OUTPUT.");

                Assert.That(
                    content,
                    Does.Not.Match(@"::save-state\b"),
                    $"{workflow}: the deprecated save-state workflow command must be replaced by $GITHUB_STATE.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenNoWorkflowExecutesRemoteScriptsThroughAShell()
        {
            foreach (string workflow in GetWorkflowPaths())
            {
                string content = ReadRepositoryFile(".github/workflows/" + workflow);

                Assert.That(
                    content,
                    Does.Not.Match(@"\bcurl\b[^\n]*\|\s*(?:bash|sh)\b"),
                    $"{workflow}: remote scripts must not be piped directly into a shell.");

                Assert.That(
                    content,
                    Does.Not.Match(@"\bwget\b[^\n]*\|\s*(?:bash|sh)\b"),
                    $"{workflow}: remote scripts must not be piped directly into a shell.");
            }
        }

        [Test]
        public void GivenWorkflows_WhenLoaded_ThenTheDotnetWorkflowRestoresBuildsAndTests()
        {
            string content = ReadRepositoryFile(".github/workflows/dotnet.yml");

            Assert.That(content, Does.Contain("dotnet restore"), "The .NET workflow must restore the dependencies.");
            Assert.That(content, Does.Contain("dotnet build"), "The .NET workflow must build the solution.");
            Assert.That(content, Does.Contain("dotnet test"), "The .NET workflow must run the tests.");
        }

        [Test]
        public void GivenTheSecurityWorkflow_WhenLoaded_ThenItScansDependenciesAndCode()
        {
            string content = ReadRepositoryFile(".github/workflows/security.yml");

            Assert.That(content, Does.Contain("--vulnerable"), "The security workflow must scan for vulnerable packages.");
            Assert.That(content, Does.Contain("codeql-action"), "The security workflow must perform CodeQL analysis.");
            Assert.That(content, Does.Match(@"(?m)^\s*schedule:"), "The security workflow must be scheduled.");
        }

        [Test]
        public void GivenTheReleaseWorkflows_WhenLoaded_ThenTheyTriggerOnPublishedReleases()
        {
            string[] releaseWorkflows =
            [
                ".github/workflows/github-release.yml",
                ".github/workflows/nuget-release.yml"
            ];

            foreach (string workflow in releaseWorkflows)
            {
                string content = ReadRepositoryFile(workflow);

                Assert.That(
                    content,
                    Does.Contain("types: [ published ]"),
                    $"{workflow}: the release workflow must trigger on a published release.");
            }
        }

        [Test]
        public void GivenTheDependabotConfiguration_WhenLoaded_ThenItDeclaresAValidNuGetUpdateEntry()
        {
            string content = ReadRepositoryFile(".github/dependabot.yml");

            Assert.That(content, Does.Match(@"(?m)^version:\s*2\s*$"), "Dependabot must use configuration version 2.");
            Assert.That(content, Does.Match(@"(?m)^\s*-\s*package-ecosystem:\s*""nuget""\s*$"), "Dependabot must track the NuGet ecosystem.");
            Assert.That(content, Does.Match(@"(?m)^\s*interval:\s*""(?:daily|weekly|monthly)""\s*$"), "Dependabot must declare an update interval.");
            Assert.That(content, Does.Match(@"(?m)^\s*prefix:\s*""deps""\s*$"), "Dependabot must use the documented commit-message prefix.");
            Assert.That(content, Does.Not.Contain("[["), "Dependabot must not retain template placeholders.");
        }

        [Test]
        public void GivenTheFundingConfiguration_WhenLoaded_ThenItDeclaresAtLeastOnePlatform()
        {
            string content = ReadRepositoryFile(".github/FUNDING.yml");

            string[] platforms = content.Split('\n')
                .Select(line => line.Trim())
                .Where(line => line.Length > 0 && !line.StartsWith('#'))
                .Where(line => line.Contains(':'))
                .Where(line => !line.EndsWith(':'))
                .ToArray();

            Assert.That(platforms, Is.Not.Empty, "The funding configuration must declare at least one funding platform.");
        }

        [Test]
        public void GivenTheSolution_WhenLoaded_ThenEveryProjectFileIsEmbeddedAndReferenced()
        {
            XDocument solution = XDocument.Parse(ArchitectureResources.ReadResource(
                ArchitectureResources.ProjectFilePrefix,
                "NuciLog.slnx"));

            string[] projectPaths = solution.Descendants()
                .Where(element => string.Equals(element.Name.LocalName, "Project", StringComparison.Ordinal))
                .Select(element => element.Attribute("Path")?.Value ?? string.Empty)
                .ToArray();

            IReadOnlyList<string> embeddedProjects = ArchitectureResources.GetResourcePaths(
                ArchitectureResources.ProjectFilePrefix);

            foreach (string projectPath in projectPaths)
            {
                Assert.That(
                    embeddedProjects,
                    Does.Contain(projectPath),
                    $"The solution project '{projectPath}' must be embedded for inspection.");
            }
        }

        private static IReadOnlyList<string> GetWorkflowPaths()
            => ArchitectureResources.GetResourcePaths(ArchitectureResources.RepositoryFilePrefix)
                .Where(path => path.StartsWith(".github/workflows/", StringComparison.Ordinal))
                .Select(path => path.Substring(".github/workflows/".Length))
                .Where(path => path.EndsWith(".yml", StringComparison.Ordinal) ||
                    path.EndsWith(".yaml", StringComparison.Ordinal))
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

        private static string ReadRepositoryFile(string relativePath)
            => ArchitectureResources.ReadResource(
                ArchitectureResources.RepositoryFilePrefix,
                relativePath);
    }
}
