using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;
using Windows.Storage;

namespace FluentAllocation.Services
{
    // the files an activation of the app names:
    // - a plain start: the paths on its command line
    //   (a file opened from Explorer through the registration of the installer)
    // - a file activation: its files
    //   (a packaged build)
    public static class ActivationFiles
    {
        // the paths args names, only those of files that exist
        // (a path that is no project file, such as the exe itself, is left out by the window, which opens project files only)
        public static IReadOnlyList<string> Of(AppActivationArguments args)
        {
            IEnumerable<string> paths = args.Kind switch
            {
                ExtendedActivationKind.Launch when args.Data is ILaunchActivatedEventArgs launch => SplitCommandLine(launch.Arguments),
                ExtendedActivationKind.File when args.Data is IFileActivatedEventArgs file => file.Files.OfType<IStorageItem>().Select(item => item.Path),
                _ => []
            };
            return [.. paths.Where(path => path.Length > 0 && File.Exists(path))];
        }

        // the arguments of a command line, a quoted one kept whole:
        // "C:\My lists\a.allocation" b.allocation → C:\My lists\a.allocation
        //                                           b.allocation
        public static IEnumerable<string> SplitCommandLine(string? line)
        {
            if (string.IsNullOrWhiteSpace(line)) yield break;
            var current = new System.Text.StringBuilder();
            bool quoted = false;
            foreach (char letter in line)
            {
                if (letter == '"') quoted = !quoted;
                else if (char.IsWhiteSpace(letter) && !quoted)
                {
                    if (current.Length > 0) yield return current.ToString();
                    current.Clear();
                }
                else current.Append(letter);
            }
            if (current.Length > 0) yield return current.ToString();
        }
    }
}
