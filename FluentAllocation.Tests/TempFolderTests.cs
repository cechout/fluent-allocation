using System;
using System.IO;

namespace FluentAllocation.Tests
{
    // the base of the tests that write files:
    // a folder of its own per test in the temp folder, gone again once the test is over
    public abstract class TempFolderTests : IDisposable
    {
        protected string Folder { get; } = Path.Combine(Path.GetTempPath(), "FluentAllocation.Tests", Guid.NewGuid().ToString("N"));

        protected TempFolderTests() => Directory.CreateDirectory(Folder);

        public void Dispose()
        {
            try { Directory.Delete(Folder, true); }
            catch { /* a temp folder left behind costs nothing */ }
        }
    }
}
