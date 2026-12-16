using System;
using System.IO;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    [NonParallelizable]
    public sealed class LoggerFailureHandlingTests : IDisposable
    {
        private const string LogFileName = "application.log";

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
        public void GivenAnUnwritableDestination_WhenWriteFailuresAreNotTolerated_ThenTheExceptionPropagates()
        {
            string path = PrepareDirectoryAtLogPath();

            NuciLogger logger = BuildLogger(path, isWriteFailureTolerated: false);

            Assert.That(() => logger.Info("Failing entry"), Throws.TypeOf<UnauthorizedAccessException>());
        }

        [Test]
        public void GivenAnUnwritableDestination_WhenWriteFailuresAreTolerated_ThenNoExceptionIsThrown()
        {
            string path = PrepareDirectoryAtLogPath();

            NuciLogger logger = BuildLogger(path, isWriteFailureTolerated: true);

            Assert.That(() => logger.Info("Failing entry"), Throws.Nothing);
        }

        [Test]
        public void GivenAnUnwritableDestination_WhenWriteFailuresAreTolerated_ThenTheConsoleEntryIsStillWritten()
        {
            string path = PrepareDirectoryAtLogPath();

            NuciLogger logger = BuildLogger(path, isWriteFailureTolerated: true);

            logger.Info("Console entry");

            Assert.That(console.GetOutput(), Does.Contain("Console entry"));
        }

        [Test]
        public void GivenAnInvalidLogLineFormat_WhenLogging_ThenAFormatExceptionIsThrown()
        {
            NuciLogger logger = new(new NuciLoggerSettings
            {
                LogLineFormat = "{4}",
                IsFileOutputEnabled = false,
                MinimumLevel = LogLevel.Verbose
            });

            Assert.That(() => logger.Info("Formatting entry"), Throws.TypeOf<FormatException>());
        }

        [Test]
        public void GivenAnInvalidTimestampFormat_WhenLogging_ThenAFormatExceptionIsThrown()
        {
            NuciLogger logger = new(new NuciLoggerSettings
            {
                TimestampFormat = "q",
                IsFileOutputEnabled = false,
                MinimumLevel = LogLevel.Verbose
            });

            Assert.That(() => logger.Info("Formatting entry"), Throws.TypeOf<FormatException>());
        }

        [Test]
        public void GivenANonExistentParentThatCannotBeCreated_WhenLogging_ThenTheFailureIsReported()
        {
            string blockingFile = directory.GetFilePath("blocked");
            File.WriteAllText(blockingFile, "blocking");

            string path = Path.Combine(blockingFile, "nested", LogFileName);

            NuciLogger logger = BuildLogger(path, isWriteFailureTolerated: false);

            // A blocked parent surfaces as DirectoryNotFoundException on Unix and as the base
            // IOException on Windows, so the portable contract is the IOException hierarchy.
            Assert.That(() => logger.Info("Failing entry"), Throws.InstanceOf<IOException>());
        }

        public void Dispose()
            => directory.Dispose();

        private string PrepareDirectoryAtLogPath()
        {
            string path = directory.GetFilePath(LogFileName);

            Directory.CreateDirectory(path);

            return path;
        }

        private static NuciLogger BuildLogger(string path, bool isWriteFailureTolerated)
            => new(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose,
                IsWriteFailureTolerated = isWriteFailureTolerated
            });
    }
}