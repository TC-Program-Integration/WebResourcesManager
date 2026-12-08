using Microsoft.Crm.Sdk.Messages;
using Microsoft.Xrm.Sdk;
using System;
using System.Collections.Generic;
using System.Linq;

namespace MscrmTools.WebresourcesManager.AppCode
{
    /// <summary>
    /// Names of the web resources updated, created and failed on the target environment
    /// </summary>
    public class EnvironmentPushResult
    {
        public List<string> Created { get; } = new List<string>();
        public List<string> Failed { get; } = new List<string>();
        public List<string> Updated { get; } = new List<string>();
    }

    /// <summary>
    /// Pushes web resources to an environment other than the one they were opened from: records
    /// are matched by name there, since their ids usually differ between environments
    /// </summary>
    public static class EnvironmentPusher
    {
        /// <summary>
        /// Pushes the web resources (and their associated resources, such as .map files) to the target
        /// environment, then publishes them and adds them to a solution when asked.
        /// </summary>
        /// <param name="extensionlessNames">Use the name without extension when the web resource is mapped to an extensionless file</param>
        /// <param name="progress">Called with a short message before each step</param>
        public static EnvironmentPushResult Push(IEnumerable<Webresource> resources, IOrganizationService target, bool publish,
            string solutionUniqueName, bool extensionlessNames, Action<string> progress)
        {
            var result = new EnvironmentPushResult();
            var pushedIds = new List<Guid>();

            foreach (var resource in resources.SelectMany(r => new[] { r }.Concat(r.AssociatedResources)).Distinct())
            {
                var name = extensionlessNames && resource.HasExtensionlessMappingFile ? resource.NameWithoutExtension : resource.Name;
                try
                {
                    progress?.Invoke($"Pushing {name}...");

                    var existing = Webresource.RetrieveWebresource(name, target);
                    if (existing != null)
                    {
                        target.Update(new Entity("webresource", existing.Id) { ["content"] = resource.Content });
                        pushedIds.Add(existing.Id);
                        result.Updated.Add(name);
                    }
                    else
                    {
                        var record = new Entity("webresource")
                        {
                            ["name"] = name,
                            ["displayname"] = string.IsNullOrEmpty(resource.DisplayName) ? name : resource.DisplayName,
                            ["webresourcetype"] = new OptionSetValue(resource.Type),
                            ["content"] = resource.Content
                        };
                        if (!string.IsNullOrEmpty(resource.Description)) record["description"] = resource.Description;

                        pushedIds.Add(target.Create(record));
                        result.Created.Add(name);
                    }
                }
                catch (Exception error)
                {
                    result.Failed.Add($"{name}: {error.Message}");
                }
            }

            if (pushedIds.Count == 0) return result;

            if (publish)
            {
                try
                {
                    progress?.Invoke("Publishing...");
                    target.Execute(new PublishXmlRequest
                    {
                        ParameterXml = $"<importexportxml><webresources>{string.Concat(pushedIds.Select(id => $"<webresource>{id:B}</webresource>"))}</webresources></importexportxml>"
                    });
                }
                catch (Exception error)
                {
                    result.Failed.Add($"Publish: {error.Message}");
                }
            }

            if (!string.IsNullOrEmpty(solutionUniqueName))
            {
                progress?.Invoke($"Adding to solution {solutionUniqueName}...");
                foreach (var id in pushedIds)
                {
                    try
                    {
                        target.Execute(new AddSolutionComponentRequest
                        {
                            AddRequiredComponents = false,
                            ComponentId = id,
                            ComponentType = 61, // Web resource
                            SolutionUniqueName = solutionUniqueName
                        });
                    }
                    catch (Exception error)
                    {
                        result.Failed.Add($"Solution '{solutionUniqueName}' ({id:B}): {error.Message}");
                    }
                }
            }

            return result;
        }
    }
}
