using System;
using System.IO;

namespace NuciLog.IntegrationTests
{
    internal sealed class ConsoleOutputCapture : IDisposable
    {
        private readonly SynchronisedStringWriter writer;
        private TextWriter? originalWriter;

        internal ConsoleOutputCapture()
            => writer = new SynchronisedStringWriter();

        internal void Activate()
        {
            originalWriter = Console.Out;

            Console.SetOut(writer);
        }

        internal string GetOutput()
            => writer.GetContent();

        public void Dispose()
        {
            if (originalWriter is not null)
            {
                Console.SetOut(originalWriter);
                originalWriter = null;
            }
        }
    }
}