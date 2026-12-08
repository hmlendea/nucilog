using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

using NUnit.Framework;

using NuciLog.Configuration;
using NuciLog.Core;

namespace NuciLog.IntegrationTests
{
    [TestFixture]
    public sealed class LoggerDependencyInjectionTests
    {
        [Test]
        public void GivenAConfigurationSection_WhenRegistered_ThenTheSettingsAreBound()
        {
            IConfiguration configuration = BuildConfiguration(new Dictionary<string, string>
            {
                ["NuciLoggerSettings:MinimumLevel"] = "Debug",
                ["NuciLoggerSettings:LogFilePath"] = "custom.log",
                ["NuciLoggerSettings:IsFileOutputEnabled"] = "false",
                ["NuciLoggerSettings:MaximumRetainedLogFiles"] = "4",
                ["NuciLoggerSettings:IsWriteFailureTolerated"] = "true"
            });

            ServiceProvider provider = BuildProvider(configuration);
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(settings.MinimumLevel, Is.EqualTo(LogLevel.Debug));
            Assert.That(settings.LogFilePath, Is.EqualTo("custom.log"));
            Assert.That(settings.IsFileOutputEnabled, Is.False);
            Assert.That(settings.MaximumRetainedLogFiles, Is.EqualTo(4));
            Assert.That(settings.IsWriteFailureTolerated, Is.True);
        }

        [Test]
        public void GivenAConfigurationSection_WhenRegistered_ThenTheOptionsSnapshotMatchesTheSettings()
        {
            IConfiguration configuration = BuildConfiguration(new Dictionary<string, string>
            {
                ["NuciLoggerSettings:TimestampFormat"] = "HH':'mm':'ss",
                ["NuciLoggerSettings:LogLineFormat"] = "[{0}] {3}"
            });

            ServiceProvider provider = BuildProvider(configuration);
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();
            NuciLoggerSettings options = provider.GetRequiredService<IOptions<NuciLoggerSettings>>().Value;

            Assert.That(ReferenceEquals(settings, options), Is.True);
        }

        [Test]
        public void GivenAnEmptySection_WhenRegistered_ThenTheDocumentedDefaultsAreApplied()
        {
            ServiceProvider provider = BuildProvider(BuildConfiguration(new Dictionary<string, string>()));
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(settings.TimestampFormat, Is.EqualTo("yyyy'-'MM'-'dd'T'HH':'mm':'ss.fffffffK"));
            Assert.That(settings.LogLineFormat, Is.EqualTo("{0}｜{1}｜{2}｜{3}"));
            Assert.That(settings.LogFilePath, Is.EqualTo("logfile.log"));
            Assert.That(settings.MinimumLevel, Is.EqualTo(LogLevel.Info));
            Assert.That(settings.IsFileOutputEnabled, Is.True);
            Assert.That(settings.MaximumRetainedLogFiles, Is.Zero);
            Assert.That(settings.IsWriteFailureTolerated, Is.False);
        }

        [Test]
        public void GivenDifferentlyCasedKeys_WhenRegistered_ThenTheValuesAreStillBound()
        {
            IConfiguration configuration = BuildConfiguration(new Dictionary<string, string>
            {
                ["NUCILOGGERSETTINGS:MINIMUMLEVEL"] = "Error",
                ["NUCILOGGERSETTINGS:LOGFILEPATH"] = "casing.log"
            });

            ServiceProvider provider = BuildProvider(configuration);
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(settings.MinimumLevel, Is.EqualTo(LogLevel.Error));
            Assert.That(settings.LogFilePath, Is.EqualTo("casing.log"));
        }

        [Test]
        public void GivenAJsonSource_WhenRegistered_ThenTheValuesAreBound()
        {
            string json = """
                {
                    "NuciLoggerSettings": {
                        "minimumLevel": "Warn",
                        "logFilePath": "json.log",
                        "isFileOutputEnabled": false
                    }
                }
                """;

            IConfiguration configuration = new ConfigurationBuilder()
                .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                .Build();

            ServiceProvider provider = BuildProvider(configuration);
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(settings.MinimumLevel, Is.EqualTo(LogLevel.Warn));
            Assert.That(settings.LogFilePath, Is.EqualTo("json.log"));
            Assert.That(settings.IsFileOutputEnabled, Is.False);
        }

        [Test]
        public void GivenACommandLineSource_WhenRegistered_ThenTheValuesOverrideTheLowerPrioritySources()
        {
            string json = """
                {
                    "NuciLoggerSettings": {
                        "logFilePath": "json.log"
                    }
                }
                """;

            IConfiguration configuration = new ConfigurationBuilder()
                .AddJsonStream(new MemoryStream(Encoding.UTF8.GetBytes(json)))
                .AddCommandLine(new[] { "--NuciLoggerSettings:LogFilePath=command-line.log" })
                .Build();

            ServiceProvider provider = BuildProvider(configuration);
            NuciLoggerSettings settings = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(settings.LogFilePath, Is.EqualTo("command-line.log"));
        }

        [Test]
        public void GivenTheSettingsRegistration_WhenChained_ThenTheSameCollectionIsReturned()
        {
            ServiceCollection services = new();

            IServiceCollection returned = services.AddNuciLoggerSettings(
                BuildConfiguration(new Dictionary<string, string>()));

            Assert.That(ReferenceEquals(services, returned), Is.True);
        }

        [Test]
        public void GivenTheSettingsRegistration_WhenResolvedRepeatedly_ThenTheSameInstanceIsReturned()
        {
            ServiceProvider provider = BuildProvider(BuildConfiguration(new Dictionary<string, string>()));

            NuciLoggerSettings first = provider.GetRequiredService<NuciLoggerSettings>();
            NuciLoggerSettings second = provider.GetRequiredService<NuciLoggerSettings>();

            Assert.That(ReferenceEquals(first, second), Is.True);
        }

        [Test]
        public void GivenAConfiguredContainer_WhenTheLoggerIsResolved_ThenItUsesTheBoundSettings()
        {
            string path = Path.Combine(Path.GetTempPath(), "nucilog-di-" + Guid.NewGuid().ToString("N"), "di.log");

            try
            {
                IConfiguration configuration = BuildConfiguration(new Dictionary<string, string>
                {
                    ["NuciLoggerSettings:LogFilePath"] = path,
                    ["NuciLoggerSettings:IsFileOutputEnabled"] = "true",
                    ["NuciLoggerSettings:MinimumLevel"] = "Verbose"
                });

                ServiceProvider provider = BuildProvider(configuration);
                NuciLogger logger = provider.GetRequiredService<NuciLogger>();

                logger.Info("Container entry");

                Assert.That(File.ReadAllText(path), Does.Contain("Container entry"));
            }
            finally
            {
                string? directory = Path.GetDirectoryName(path);

                if (directory is not null && Directory.Exists(directory))
                {
                    Directory.Delete(directory, true);
                }
            }
        }

        private static IConfiguration BuildConfiguration(IDictionary<string, string> values)
        {
            Dictionary<string, string?> nullableValues = new(values.Count, StringComparer.Ordinal);

            foreach (KeyValuePair<string, string> value in values)
            {
                nullableValues[value.Key] = value.Value;
            }

            return new ConfigurationBuilder()
                .AddInMemoryCollection(nullableValues)
                .Build();
        }

        private static ServiceProvider BuildProvider(IConfiguration configuration)
            => new ServiceCollection()
                .AddNuciLoggerSettings(configuration)
                .AddSingleton<NuciLogger>()
                .BuildServiceProvider();
    }
}