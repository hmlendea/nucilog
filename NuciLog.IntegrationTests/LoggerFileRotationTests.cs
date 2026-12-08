using System;
using System.Globalization;
using System.IO;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    [NonParallelizable]
    public sealed class LoggerFileRotationTests : IDisposable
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
        public void GivenTheLastWriteWasAPreviousDay_WhenLogging_ThenTheFileIsRotatedWithTheDatedSuffix()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Current day entry");

            Assert.That(File.Exists(GetDatedPath(previousDay)), Is.True);
        }

        [Test]
        public void GivenTheLastWriteWasAPreviousDay_WhenLogging_ThenTheRotatedFileKeepsTheEarlierContent()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Current day entry");

            Assert.That(File.ReadAllText(GetDatedPath(previousDay)), Does.Contain("Previous day entry"));
        }

        [Test]
        public void GivenTheLastWriteWasAPreviousDay_WhenLogging_ThenTheCurrentFileOnlyHoldsTheNewEntry()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Current day entry");

            string content = File.ReadAllText(path);

            Assert.That(content, Does.Not.Contain("Previous day entry"));
            Assert.That(content, Does.Contain("Current day entry"));
        }

        [Test]
        public void GivenTheLastWriteWasTheSameDay_WhenLogging_ThenNoRotationOccurs()
        {
            string path = directory.GetFilePath(LogFileName);
            File.WriteAllText(path, "Earlier same-day entry" + Environment.NewLine);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Later same-day entry");

            Assert.That(directory.GetDatedFilePaths(LogFileName), Is.Empty);
        }

        [Test]
        public void GivenTheLastWriteWasTheSameDay_WhenLogging_ThenTheEntriesShareOneFile()
        {
            string path = directory.GetFilePath(LogFileName);
            File.WriteAllText(path, "Earlier same-day entry" + Environment.NewLine);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Later same-day entry");

            string[] lines = File.ReadAllLines(path);

            Assert.That(lines, Has.Length.EqualTo(2));
        }

        [Test]
        public void GivenNoRetentionLimit_WhenTheFileIsRotated_ThenEveryDatedFileIsKept()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);
            WriteStaleDatedFiles(previousDay, count: 3);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 0);

            logger.Info("Current day entry");

            Assert.That(directory.GetDatedFilePaths(LogFileName), Has.Length.EqualTo(4));
        }

        [Test]
        public void GivenARetentionOfOne_WhenTheFileIsRotated_ThenOnlyTheNewestDatedFileRemains()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);
            WriteStaleDatedFiles(previousDay, count: 3);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 1);

            logger.Info("Current day entry");

            string[] datedFiles = directory.GetDatedFilePaths(LogFileName);

            Assert.That(datedFiles, Has.Length.EqualTo(1));
            Assert.That(datedFiles[0], Is.EqualTo(GetDatedPath(previousDay)));
        }

        [Test]
        public void GivenARetentionOfTwo_WhenTheFileIsRotated_ThenTheTwoNewestDatedFilesRemain()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);
            WriteStaleDatedFiles(previousDay, count: 3);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 2);

            logger.Info("Current day entry");

            string[] datedFiles = directory.GetDatedFilePaths(LogFileName);

            Assert.That(datedFiles, Has.Length.EqualTo(2));
            Assert.That(datedFiles, Does.Contain(GetDatedPath(previousDay)));
            Assert.That(datedFiles, Does.Contain(GetDatedPath(previousDay.AddDays(-1))));
        }

        [Test]
        public void GivenARetentionOfTwo_WhenTheFileIsRotated_ThenTheOldestDatedFilesAreDeleted()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);
            WriteStaleDatedFiles(previousDay, count: 3);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: 2);

            logger.Info("Current day entry");

            Assert.That(File.Exists(GetDatedPath(previousDay.AddDays(-3))), Is.False);
        }

        [Test]
        public void GivenANegativeRetention_WhenTheFileIsRotated_ThenEveryDatedFileIsKept()
        {
            DateTime previousDay = DateTime.Now.Date.AddDays(-1);
            string path = PrepareFileWithLastWrite(previousDay);
            WriteStaleDatedFiles(previousDay, count: 2);

            NuciLogger logger = BuildLogger(path, maximumRetainedLogFiles: -1);

            logger.Info("Current day entry");

            Assert.That(directory.GetDatedFilePaths(LogFileName), Has.Length.EqualTo(3));
        }

        public void Dispose()
            => directory.Dispose();

        private string PrepareFileWithLastWrite(DateTime lastWriteDate)
        {
            string path = directory.GetFilePath(LogFileName);

            File.WriteAllText(path, "Previous day entry" + Environment.NewLine);
            File.SetLastWriteTime(path, lastWriteDate.AddHours(12));

            return path;
        }

        private void WriteStaleDatedFiles(DateTime referenceDate, int count)
        {
            for (int index = 1; index <= count; index++)
            {
                File.WriteAllText(GetDatedPath(referenceDate.AddDays(-index)), "Stale entry");
            }
        }

        private string GetDatedPath(DateTime date)
            => string.Concat(
                directory.GetFilePath(LogFileName),
                ".",
                date.ToString("yyyyMMdd", CultureInfo.InvariantCulture));

        private static NuciLogger BuildLogger(string path, int maximumRetainedLogFiles)
            => new(new NuciLoggerSettings
            {
                LogFilePath = path,
                IsFileOutputEnabled = true,
                MinimumLevel = LogLevel.Verbose,
                MaximumRetainedLogFiles = maximumRetainedLogFiles
            });
    }
}