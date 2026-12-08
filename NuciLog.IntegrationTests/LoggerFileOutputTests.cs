using System;
using System.IO;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    [NonParallelizable]
    public sealed class LoggerFileOutputTests : IDisposable
    {
        private TemporaryLogDirectory directory = new();
        private ConsoleOutputCapture console = new();

        [SetUp]
        public void SetUp()
        {
            directory = new TemporaryLogDirectory();

            console = new ConsoleOutputCapture();
            console.Activate();
        }

        [TearDown]
        public void TearDown()
            => console.Dispose();

        [Test]
        public void GivenFileOutputEnabled_WhenLogging_ThenTheEntryIsAppendedToTheFile()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Persisted entry");

            Assert.That(File.ReadAllText(path), Does.Contain("Persisted entry"));
        }

        [Test]
        public void GivenFileOutputEnabled_WhenLogging_ThenTheFileEntryMatchesTheConsoleEntry()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Mirrored entry");

            string consoleLine = console.GetOutput().Trim();
            string fileLine = File.ReadAllText(path).Trim();

            Assert.That(fileLine, Is.EqualTo(consoleLine));
        }

        [Test]
        public void GivenFileOutputDisabled_WhenLogging_ThenNoFileIsCreated()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = false,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Unpersisted entry");

            Assert.That(File.Exists(path), Is.False);
        }

        [Test]
        public void GivenAnEmptyLogFilePath_WhenLogging_ThenNoFileIsCreated()
        {
            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = string.Empty,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Unpersisted entry");

            Assert.That(directory.GetDatedFilePaths("application.log"), Is.Empty);
        }

        [Test]
        public void GivenAWhitespaceLogFilePath_WhenLogging_ThenNoFileIsCreated()
        {
            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = "   ",
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Unpersisted entry");

            Assert.That(directory.GetDatedFilePaths("application.log"), Is.Empty);
        }

        [Test]
        public void GivenAMissingDirectory_WhenLogging_ThenTheDirectoryIsCreated()
        {
            string path = Path.Combine(directory.DirectoryPath, "nested", "deeper", "application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Created directory entry");

            Assert.That(File.Exists(path), Is.True);
        }

        [Test]
        public void GivenAnExistingFileWithContent_WhenLogging_ThenTheContentIsPreservedAndExtended()
        {
            string path = directory.GetFilePath("application.log");
            File.WriteAllText(path, "Existing entry" + Environment.NewLine);

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Appended entry");

            string content = File.ReadAllText(path);

            Assert.That(content, Does.StartWith("Existing entry"));
            Assert.That(content, Does.Contain("Appended entry"));
        }

        [Test]
        public void GivenMultipleEntries_WhenLogging_ThenEveryEntryIsPersistedOnItsOwnLine()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("First entry");
            logger.Warn("Second entry");
            logger.Error("Third entry");

            string[] lines = File.ReadAllLines(path);

            Assert.That(lines, Has.Length.EqualTo(3));
            Assert.That(lines[0], Does.Contain("First entry"));
            Assert.That(lines[1], Does.Contain("Second entry"));
            Assert.That(lines[2], Does.Contain("Third entry"));
        }

        [Test]
        public void GivenAFilteredLevel_WhenLogging_ThenNothingIsPersisted()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Error
            });

            logger.Info("Filtered entry");

            Assert.That(File.Exists(path), Is.False);
        }

        [Test]
        public void GivenUnicodeContent_WhenLogging_ThenTheContentIsPersistedVerbatim()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Info("Unicode: 日本語 🎉 café");

            string content = File.ReadAllText(path);

            Assert.That(content, Does.Contain("日本語 🎉 café"));
        }

        [Test]
        public void GivenAnException_WhenLogging_ThenTheExceptionDetailsArePersisted()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = BuildLogger(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            logger.Error("Operation failed", new InvalidOperationException("The subsystem was unavailable"));

            Assert.That(File.ReadAllText(path), Does.Contain("The subsystem was unavailable"));
        }

        public void Dispose()
            => directory.Dispose();

        private static NuciLogger BuildLogger(NuciLoggerSettings settings)
            => new(settings);
    }
}