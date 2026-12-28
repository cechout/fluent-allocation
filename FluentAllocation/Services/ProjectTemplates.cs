using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FluentAllocation.Models;
using FluentAllocation.Persistence.Services;

namespace FluentAllocation.Services
{
    // the templates of the start page: the example projects built into the app, read once
    public static class ProjectTemplates
    {
        private const string Prefix = "Template.";

        private static readonly Lazy<IReadOnlyList<ProjectTemplate>> Loaded = new(Load);

        public static IReadOnlyList<ProjectTemplate> All => Loaded.Value;

        // in the order of the project file; a template that does not read is left out, and none ships a result
        private static IReadOnlyList<ProjectTemplate> Load()
        {
            Assembly assembly = typeof(ProjectTemplates).Assembly;
            List<ProjectTemplate> templates = [];
            foreach (string resource in assembly.GetManifestResourceNames().Where(name => name.StartsWith(Prefix, StringComparison.Ordinal)))
            {
                try
                {
                    using Stream stream = assembly.GetManifestResourceStream(resource)!;
                    using var reader = new StreamReader(stream);
                    Project project = ProjectFile.Deserialize(reader.ReadToEnd());
                    templates.Add(new ProjectTemplate(resource[Prefix.Length..], project with { Result = null }));
                }
                catch
                {
                    // a broken template is no reason to lose the start page
                }
            }
            return templates;
        }
    }
}
