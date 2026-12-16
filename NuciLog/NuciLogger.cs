using System;
using System.Globalization;
using System.IO;

using NuciCLI;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog
{
    /// <summary>
    /// Provides structured logging output to the console and, optionally, to a file.
    /// </summary>
    /// <param name="settings">The logger configuration.</param>
    public sealed class NuciLogger(NuciLoggerSettings settings) : Logger
    {
        private readonly object writeLock = new();

        /// <inheritdoc />
        protected override void WriteLog(LogLevel level, Func<string> logMessage)
        {
            lock (writeLock)
            {
                if (level > settings.MinimumLevel)
                {
                    return;
                }

                string timestamp = DateTime.Now.ToString(settings.TimestampFormat);
                string logLevel = level.ToString().ToUpper();
                string formattedLog = string.Format(
                    settings.LogLineFormat,
                    timestamp,
                    SourceContext,
                    logLevel,
                    logMessage());

                NuciConsole.WriteLine(formattedLog);

                if (!settings.IsFileOutputEnabled ||
                    string.IsNullOrWhiteSpace(settings.LogFilePath))
                {
                    return;
                }

                try
                {
                    string path = settings.LogFilePath;
                    string? directory = Path.GetDirectoryName(Path.GetFullPath(path));

                    if (directory is not null)
                    {
                        Directory.CreateDirectory(directory);
                    }

                    // Rotate the current file once its last write belongs to an earlier day.
                    // The last-write date, unlike in-memory state, survives a missed midnight.
                    // A device that slept through midnight therefore rotates on its next write.
                    if (File.Exists(path))
                    {
                        DateTime lastWriteDate = File.GetLastWriteTime(path).Date;

                        if (lastWriteDate != DateTime.Now.Date)
                        {
                            string datedPath = string.Concat(
                                path,
                                ".",
                                lastWriteDate.ToString("yyyyMMdd", CultureInfo.InvariantCulture));

                            File.Move(path, datedPath, true);
                        }
                    }

                    // Keep only the configured number of dated files, deleting the oldest first.
                    if (settings.MaximumRetainedLogFiles > 0 &&
                        directory is not null &&
                        Directory.Exists(directory))
                    {
                        string[] datedFiles = Directory.GetFiles(
                            directory,
                            string.Concat(Path.GetFileName(path), ".*"));

                        Array.Sort(datedFiles, StringComparer.Ordinal);

                        for (int index = 0; index < datedFiles.Length - settings.MaximumRetainedLogFiles; index++)
                        {
                            File.Delete(datedFiles[index]);
                        }
                    }

                    File.AppendAllText(path, string.Concat(formattedLog, Environment.NewLine));
                }
                catch (Exception exception) when (
                    exception is IOException ||
                    exception is UnauthorizedAccessException ||
                    exception is ArgumentException ||
                    exception is NotSupportedException)
                {
                    if (!settings.IsWriteFailureTolerated)
                    {
                        throw;
                    }
                }
            }
        }
    }
}
