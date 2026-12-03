using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System;
using System.IO;

namespace JobSearchBuilder.Services
{
    /// <summary>
    /// Finds OpenCLI's Node entry script so it can be run with node.exe directly instead of
    /// through the opencli.cmd shim (which would route every argument through cmd.exe).
    /// </summary>
    public static class OpenCliLocator
    {
        private const string PackageFolder = "node_modules\\@jackwener\\opencli";

        public static string DefaultNpmGlobalDirectory
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    "npm");
            }
        }

        public static string ResolveScriptPath(string configuredPath, string npmGlobalDirectory)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath))
            {
                string expanded = Environment.ExpandEnvironmentVariables(configuredPath);
                if (File.Exists(expanded))
                    return expanded;

                throw NotInstalled("The OpenCLI script set in OpenCli.ScriptPath was not found.");
            }

            if (string.IsNullOrWhiteSpace(npmGlobalDirectory))
                throw NotInstalled("OpenCLI was not found.");

            string packageDirectory = Path.Combine(npmGlobalDirectory, PackageFolder);
            string packageJson = Path.Combine(packageDirectory, "package.json");
            if (!File.Exists(packageJson))
                throw NotInstalled("OpenCLI is not installed.");

            string relative = ReadBinPath(packageJson);
            if (string.IsNullOrWhiteSpace(relative))
                throw NotInstalled("The OpenCLI package does not declare an entry script.");

            string script = Path.GetFullPath(Path.Combine(packageDirectory, relative.Replace('/', '\\')));
            if (!File.Exists(script))
                throw NotInstalled("The OpenCLI entry script is missing.");

            return script;
        }

        private static string ReadBinPath(string packageJsonPath)
        {
            JObject package;
            try
            {
                package = JObject.Parse(File.ReadAllText(packageJsonPath));
            }
            catch (JsonException)
            {
                return string.Empty;
            }

            JToken bin = package["bin"];
            if (bin != null && bin.Type == JTokenType.String)
                return (string)bin;

            JObject binObject = bin as JObject;
            if (binObject != null && binObject["opencli"] != null)
                return (string)binObject["opencli"];

            return (string)package["main"] ?? string.Empty;
        }

        private static OpenCliException NotInstalled(string reason)
        {
            return new OpenCliException(OpenCliException.CodeNotInstalled, 0,
                reason + " Install it with \"npm install -g @jackwener/opencli\", then try again.");
        }
    }
}
