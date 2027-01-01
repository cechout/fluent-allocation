using System;
using System.IO;
using FluentAllocation.Distribution;
using Windows.Storage;

namespace FluentAllocation.Persistence.Services
{
    // where the json files live:
    // - installer build: %LocalAppData%\FluentAllocation
    // - store build: the package LocalState
    // - portable build: a Persistence folder next to the exe
    //
    // the store build asks the app model rather than building the path:
    // msix redirects a write to %LocalAppData% into the package, so the literal path works for the app but sends
    // "Open" to an empty folder in an Explorer outside it;
    // LocalState is the one both agree on, and goes with an uninstall
    public static class AppDataFolder
    {
        // === fields ===

        private const string LocalFolderName = "FluentAllocation";

        private const string PortableFolderName = "Persistence"; // next to the exe, so the whole state travels with the folder (portable build only)


        // === public api ===

        // the folder of this build; the per user folder wherever the folder of the package or the one next to the exe
        // cannot be had
        public static string Resolve()
        {
            if (AppDistribution.IsPackaged)
            {
                try
                {
                    return ApplicationData.Current.LocalFolder.Path;
                }
                catch { /* no app data for this identity; the per user folder below still keeps the state */ }
            }

            string localAppData = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), LocalFolderName);

            if (!AppDistribution.IsPortableBuild) return localAppData;

            try
            {
                string? appFolder = Path.GetDirectoryName(Environment.ProcessPath);
                if (string.IsNullOrEmpty(appFolder)) return localAppData;

                // created on the spot as the write check; a zip unpacked somewhere read only would drop every save
                string portableFolder = Path.Combine(appFolder, PortableFolderName);
                Directory.CreateDirectory(portableFolder);
                return portableFolder;
            }
            catch
            {
                // an unusable app folder; the per user folder then
                return localAppData;
            }
        }
    }
}
