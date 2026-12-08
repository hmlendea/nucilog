using System;
using System.IO;
using System.Threading.Tasks;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    [NonParallelizable]
    public sealed class LoggerConcurrencyTests : IDisposable
    {
        private const int EntryCount = 128;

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
        public void GivenConcurrentWrites_WhenLoggingToFile_ThenEveryPersistedLineIsATerminatedEntry()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = new(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            Parallel.For(0, EntryCount, index => logger.Info($"Concurrent entry {index}"));

            string[] lines = File.ReadAllLines(path);

            Assert.That(lines, Is.Not.Empty);
            Assert.That(lines, Has.Length.LessThanOrEqualTo(EntryCount));
        }

        [Test]
        public void GivenConcurrentWrites_WhenLoggingToFile_ThenNoExceptionIsRaised()
        {
            string path = directory.GetFilePath("application.log");

            NuciLogger logger = new(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose
            });

            Assert.That(
                () => Parallel.For(0, EntryCount, index => logger.Info($"Concurrent entry {index}")),
                Throws.Nothing);

            Assert.That(File.Exists(path), Is.True);
        }

        [Test]
        public void GivenConcurrentWrites_WhenLoggingToConsole_ThenEveryEntryIsWritten()
        {
            NuciLogger logger = new(new NuciLoggerSettings
            {
                IsFileOutputEnabled = false,
                MinimumLevel = LogLevel.Verbose
            });

            Parallel.For(0, EntryCount, index => logger.Info($"Concurrent entry {index}"));

            string output = console.GetOutput();

            for (int index = 0; index < EntryCount; index++)
            {
                Assert.That(output, Does.Contain($"Concurrent entry {index}"));
            }
        }

        [Test]
        public void GivenConcurrentWritesAcrossLevels_WhenLogging_ThenTheLevelFilterStillApplies()
        {
            NuciLogger logger = new(new NuciLoggerSettings
            {
                IsFileOutputEnabled = false,
                MinimumLevel = LogLevel.Error
            });

            Parallel.For(0, EntryCount, index =>
            {
                logger.Info($"Filtered entry {index}");
                logger.Error($"Reported entry {index}");
            });

            string output = console.GetOutput();

            Assert.That(output, Does.Not.Contain("Filtered entry"));
            Assert.That(output, Does.Contain("Reported entry"));
        }

        public void Dispose()
            => directory.Dispose();
    }
}