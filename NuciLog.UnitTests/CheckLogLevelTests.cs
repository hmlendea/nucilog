using System;

using NuciLog.Core;

using NUnit.Framework;

namespace NuciLog.UnitTests
{
    [TestFixture]
    public sealed class CheckLogLevelTests
    {
        [Test]
        public void GivenLogLevel_WhenInspectingTheDeclaredValues_ThenTheSupportedLevelsAreReturned()
            => Assert.That(
                Enum.GetNames<LogLevel>(),
                Is.EquivalentTo(new[] { "Verbose", "Debug", "Info", "Warn", "Error", "Fatal" }));

        [TestCase("Verbose", LogLevel.Verbose)]
        [TestCase("Debug", LogLevel.Debug)]
        [TestCase("Info", LogLevel.Info)]
        [TestCase("Warn", LogLevel.Warn)]
        [TestCase("Error", LogLevel.Error)]
        [TestCase("Fatal", LogLevel.Fatal)]
        public void GivenALogLevelName_WhenParsed_ThenItMatchesTheDeclaredValue(string name, LogLevel expected)
            => Assert.That(
                Enum.Parse<LogLevel>(name),
                Is.EqualTo(expected));

        [TestCase(LogLevel.Fatal, LogLevel.Error)]
        [TestCase(LogLevel.Error, LogLevel.Warn)]
        [TestCase(LogLevel.Warn, LogLevel.Info)]
        [TestCase(LogLevel.Info, LogLevel.Debug)]
        [TestCase(LogLevel.Debug, LogLevel.Verbose)]
        public void GivenAdjacentLogLevels_WhenCompared_ThenTheMoreSevereLevelHasTheLowerValue(
            LogLevel moreSevere,
            LogLevel lessSevere)
            => Assert.That(
                (int)moreSevere,
                Is.LessThan((int)lessSevere));
    }
}