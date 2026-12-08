using System;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    [NonParallelizable]
    public sealed class LoggerConsoleOutputTests
    {
        private ConsoleOutputCapture console = new();
        private NuciLogger logger = new(new NuciLoggerSettings { MinimumLevel = LogLevel.Verbose });

        [SetUp]
        public void SetUp()
        {
            console = new ConsoleOutputCapture();
            console.Activate();

            logger = CreateLogger(new NuciLoggerSettings { MinimumLevel = LogLevel.Verbose });
        }

        [TearDown]
        public void TearDown()
            => console.Dispose();

        [Test]
        public void GivenTheVerboseLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Verbose("Verbose entry");

            Assert.That(console.GetOutput(), Does.Contain("VERBOSE"));
        }

        [Test]
        public void GivenTheDebugLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Debug("Debug entry");

            Assert.That(console.GetOutput(), Does.Contain("DEBUG"));
        }

        [Test]
        public void GivenTheInfoLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Info("Info entry");

            Assert.That(console.GetOutput(), Does.Contain("INFO"));
        }

        [Test]
        public void GivenTheWarnLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Warn("Warning entry");

            Assert.That(console.GetOutput(), Does.Contain("WARN"));
        }

        [Test]
        public void GivenTheErrorLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Error("Error entry");

            Assert.That(console.GetOutput(), Does.Contain("ERROR"));
        }

        [Test]
        public void GivenTheFatalLevel_WhenLogging_ThenTheUppercasedLevelIsWritten()
        {
            logger.Fatal("Fatal entry");

            Assert.That(console.GetOutput(), Does.Contain("FATAL"));
        }

        [Test]
        public void GivenADefaultConfiguration_WhenLogging_ThenTheDefaultLineFormatIsUsed()
        {
            logger.SetSourceContext(typeof(LoggerConsoleOutputTests));

            logger.Info("Default format entry");

            string output = console.GetOutput();

            Assert.That(output, Does.Contain("｜INFO｜"));
            Assert.That(output, Does.Contain(nameof(LoggerConsoleOutputTests)));
            Assert.That(output, Does.Contain("Default format entry"));
        }

        [Test]
        public void GivenASourceContext_WhenLogging_ThenTheSourceContextIsWritten()
        {
            logger.SetSourceContext(typeof(LoggerConsoleOutputTests));

            logger.Info("Contextual entry");

            Assert.That(console.GetOutput(), Does.Contain(nameof(LoggerConsoleOutputTests)));
        }

        [Test]
        public void GivenACustomLogLineFormat_WhenLogging_ThenTheFieldsFollowTheConfiguredOrder()
        {
            logger = CreateLogger(new NuciLoggerSettings
            {
                MinimumLevel = LogLevel.Verbose,
                LogLineFormat = "{3} | {2} | {1} | {0}"
            });

            logger.SetSourceContext(typeof(LoggerConsoleOutputTests));

            logger.Info("Reordered entry");

            string output = console.GetOutput();
            int messageIndex = output.IndexOf("Reordered entry", StringComparison.Ordinal);
            int levelIndex = output.IndexOf("INFO", StringComparison.Ordinal);
            int contextIndex = output.IndexOf(nameof(LoggerConsoleOutputTests), StringComparison.Ordinal);

            Assert.That(messageIndex, Is.LessThan(levelIndex));
            Assert.That(levelIndex, Is.LessThan(contextIndex));
        }

        [Test]
        public void GivenACustomTimestampFormat_WhenLogging_ThenTheTimestampMatchesTheFormat()
        {
            logger = CreateLogger(new NuciLoggerSettings
            {
                MinimumLevel = LogLevel.Verbose,
                TimestampFormat = "HH':'mm':'ss"
            });

            logger.Info("Timestamp entry");

            Assert.That(console.GetOutput(), Does.Match(@"\d\d:\d\d:\d\d"));
        }

        [Test]
        public void GivenAMinimumLevelOfWarn_WhenLoggingAtInfo_ThenNothingIsWritten()
        {
            logger = CreateLogger(new NuciLoggerSettings
            {
                MinimumLevel = LogLevel.Warn
            });

            logger.Info("Filtered entry");

            Assert.That(console.GetOutput(), Does.Not.Contain("Filtered entry"));
        }

        [Test]
        public void GivenAMinimumLevelOfError_WhenLoggingAtWarn_ThenNothingIsWritten()
        {
            logger = CreateLogger(new NuciLoggerSettings
            {
                MinimumLevel = LogLevel.Error
            });

            logger.Warn("Filtered entry");

            Assert.That(console.GetOutput(), Does.Not.Contain("Filtered entry"));
        }

        [Test]
        public void GivenAMinimumLevelOfWarn_WhenLoggingAtWarn_ThenTheEntryIsWritten()
        {
            logger = CreateLogger(new NuciLoggerSettings
            {
                MinimumLevel = LogLevel.Warn
            });

            logger.Warn("Boundary entry");

            Assert.That(console.GetOutput(), Does.Contain("Boundary entry"));
        }

        [Test]
        public void GivenAnException_WhenLogging_ThenTheExceptionMessageIsWritten()
        {
            logger.Error("Operation failed", new InvalidOperationException("The subsystem was unavailable"));

            Assert.That(console.GetOutput(), Does.Contain("The subsystem was unavailable"));
        }

        [Test]
        public void GivenMultipleEntries_WhenLogging_ThenEveryEntryIsWritten()
        {
            logger.Info("First entry");
            logger.Info("Second entry");
            logger.Warn("Third entry");

            string output = console.GetOutput();

            Assert.That(output, Does.Contain("First entry"));
            Assert.That(output, Does.Contain("Second entry"));
            Assert.That(output, Does.Contain("Third entry"));
        }

        [Test]
        public void GivenAMultiLineMessage_WhenLogging_ThenTheLinesArePreserved()
        {
            logger.Info("Line one\nLine two\nLine three");

            string output = console.GetOutput();

            Assert.That(output, Does.Contain("Line one"));
            Assert.That(output, Does.Contain("Line two"));
            Assert.That(output, Does.Contain("Line three"));
        }

        [Test]
        public void GivenUnicodeContent_WhenLogging_ThenTheContentIsPreserved()
        {
            logger.Info("Unicode: 日本語 🎉 café");

            string output = console.GetOutput();

            Assert.That(output, Does.Contain("日本語"));
            Assert.That(output, Does.Contain("🎉"));
            Assert.That(output, Does.Contain("café"));
        }

        [Test]
        public void GivenAnEmptyMessage_WhenLogging_ThenTheEntryIsStillWritten()
        {
            logger.Info(string.Empty);

            Assert.That(console.GetOutput(), Does.Contain("INFO"));
        }

        private static NuciLogger CreateLogger(NuciLoggerSettings settings)
        {
            settings.IsFileOutputEnabled = false;
            settings.LogFilePath = string.Empty;

            return new NuciLogger(settings);
        }
    }
}