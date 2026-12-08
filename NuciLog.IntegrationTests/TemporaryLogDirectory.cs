using System;
using System.Collections.Generic;
using System.IO;

namespace NuciLog.IntegrationTests
{
    internal sealed class TemporaryLogDirectory : IDisposable
    {
        internal string DirectoryPath { get; }

        internal TemporaryLogDirectory()
        {
            DirectoryPath = Path.Combine(Path.GetTempPath(), "nucilog-integration-" + Guid.NewGuid().ToString("N"));

            Directory.CreateDirectory(DirectoryPath);
        }

        internal string GetFilePath(string fileName)
            => Path.Combine(DirectoryPath, fileName);

        internal string[] GetDatedFilePaths(string logFileName)
        {
            string basePath = GetFilePath(logFileName);
            string[] candidates = Directory.GetFiles(DirectoryPath, logFileName + ".*");

            List<string> datedPaths = new();

            foreach (string candidate in candidates)
            {
                if (!string.Equals(candidate, basePath, StringComparison.Ordinal))
                {
                    datedPaths.Add(candidate);
                }
            }

            return datedPaths.ToArray();
        }

        public void Dispose()
        {
            if (Directory.Exists(DirectoryPath))
            {
                Directory.Delete(DirectoryPath, true);
            }
        }
    }
}