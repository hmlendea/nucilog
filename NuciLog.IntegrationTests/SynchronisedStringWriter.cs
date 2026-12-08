using System;
using System.IO;
using System.Text;

namespace NuciLog.IntegrationTests
{
    internal sealed class SynchronisedStringWriter : TextWriter
    {
        private readonly StringBuilder buffer;
        private readonly object syncRoot;

        public override Encoding Encoding => Encoding.UTF8;

        internal SynchronisedStringWriter()
        {
            buffer = new StringBuilder();
            syncRoot = new object();
        }

        internal string GetContent()
        {
            lock (syncRoot)
            {
                return buffer.ToString();
            }
        }

        public override void Write(char value)
        {
            lock (syncRoot)
            {
                buffer.Append(value);
            }
        }

        public override void Write(string? value)
        {
            lock (syncRoot)
            {
                buffer.Append(value);
            }
        }

        public override void Write(char[] buffer, int index, int count)
        {
            lock (syncRoot)
            {
                this.buffer.Append(buffer, index, count);
            }
        }
    }
}