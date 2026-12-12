using System;
using System.Collections.Generic;
using System.IO;

namespace AgPatch
{
    public static class TargetResolver
    {
        public static List<TargetDescriptor> ResolveTargets(CliOptions options)
        {
            List<TargetDescriptor> result = new List<TargetDescriptor>();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (options.ExplicitPaths.Count > 0)
            {
                for (int i = 0; i < options.ExplicitPaths.Count; i++)
                {
                    AddUnique(result, seen, DescribeExplicitPath(options.ExplicitPaths[i]));
                }
            }

            if (options.SelectAll)
            {
                AddUnique(result, seen, ResolveIdeTarget());
                TargetDescriptor cli = ResolveCliTarget();
                if (cli != null)
                {
                    AddUnique(result, seen, cli);
                }
            }
            else
            {
                if (options.SelectIde)
                {
                    AddUnique(result, seen, ResolveIdeTarget());
                }
                if (options.SelectCli)
                {
                    TargetDescriptor cli = ResolveCliTarget();
                    if (cli != null)
                    {
                        AddUnique(result, seen, cli);
                    }
                    else
                    {
                        AddUnique(result, seen, new TargetDescriptor(
                            TargetKind.Cli,
                            "cli",
                            DefaultCliFallbackPath(),
                            DefaultCliFallbackPath(),
                            new string[] { "agy" }));
                    }
                }
            }

            if (result.Count == 0)
            {
                AddUnique(result, seen, ResolveIdeTarget());
            }

            return result;
        }

        private static void AddUnique(List<TargetDescriptor> list, HashSet<string> seen, TargetDescriptor item)
        {
            if (item == null || string.IsNullOrEmpty(item.BinaryPath))
            {
                return;
            }
            string key = SafeFullPath(item.BinaryPath);
            if (seen.Add(key))
            {
                list.Add(item);
            }
        }

        public static string DefaultIdeRoot()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "Programs", "antigravity");
        }

        public static string DefaultIdeBinaryPath()
        {
            string envOverride = Environment.GetEnvironmentVariable("ANTIGRAVITY_LS_PATH");
            if (!string.IsNullOrEmpty(envOverride))
            {
                return envOverride.Trim().Trim('"');
            }
            return Path.Combine(DefaultIdeRoot(), "resources", "bin", "language_server.exe");
        }

        public static TargetDescriptor ResolveIdeTarget()
        {
            string binPath = DefaultIdeBinaryPath();
            string launchPath = InferIdeLaunchPath(binPath);
            return new TargetDescriptor(
                TargetKind.Ide,
                "ide",
                binPath,
                launchPath,
                new string[] { "Antigravity", "language_server" });
        }

        public static TargetDescriptor ResolveCliTarget()
        {
            string found = FindAgyExecutable();
            if (string.IsNullOrEmpty(found))
            {
                return null;
            }
            return new TargetDescriptor(
                TargetKind.Cli,
                "cli",
                found,
                found,
                new string[] { "agy" });
        }

        public static string FindAgyExecutable()
        {
            // 1. Explicit environment variable AGY_PATH
            string envPath = Environment.GetEnvironmentVariable("AGY_PATH");
            if (!string.IsNullOrEmpty(envPath))
            {
                string trimmed = envPath.Trim().Trim('"');
                if (File.Exists(trimmed))
                {
                    return Path.GetFullPath(trimmed);
                }
                string nested = Path.Combine(trimmed, "agy.exe");
                if (File.Exists(nested))
                {
                    return Path.GetFullPath(nested);
                }
            }

            // 2. Search system/user PATH
            string pathEnv = Environment.GetEnvironmentVariable("PATH");
            if (!string.IsNullOrEmpty(pathEnv))
            {
                string[] dirs = pathEnv.Split(Path.PathSeparator);
                for (int i = 0; i < dirs.Length; i++)
                {
                    string dir = dirs[i];
                    if (string.IsNullOrEmpty(dir)) continue;
                    dir = dir.Trim().Trim('"');
                    if (string.IsNullOrEmpty(dir)) continue;
                    try
                    {
                        string candidate = Path.Combine(dir, "agy.exe");
                        if (File.Exists(candidate))
                        {
                            return Path.GetFullPath(candidate);
                        }
                    }
                    catch
                    {
                        // Ignore malformed PATH entries
                    }
                }
            }

            // 3. Common installation directories
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string programFiles = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);

            string[] probePaths = new string[]
            {
                Path.Combine(localAppData, "Programs", "AgyCLI", "agy.exe"),
                Path.Combine(localAppData, "Programs", "agy", "agy.exe"),
                Path.Combine(localAppData, "AgyCLI", "agy.exe"),
                Path.Combine(userProfile, ".antigravity", "bin", "agy.exe"),
                Path.Combine(userProfile, ".agy", "agy.exe"),
                Path.Combine(programFiles, "AgyCLI", "agy.exe"),
                @"D:\Programmki\AgyCLI\agy.exe"
            };

            for (int i = 0; i < probePaths.Length; i++)
            {
                if (!string.IsNullOrEmpty(probePaths[i]) && File.Exists(probePaths[i]))
                {
                    return Path.GetFullPath(probePaths[i]);
                }
            }

            return null;
        }

        private static string DefaultCliFallbackPath()
        {
            string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            return Path.Combine(localAppData, "Programs", "AgyCLI", "agy.exe");
        }

        private static TargetDescriptor DescribeExplicitPath(string rawPath)
        {
            string fullPath = SafeFullPath(rawPath);
            string fileName = Path.GetFileName(fullPath);

            if (string.Equals(fileName, "agy.exe", StringComparison.OrdinalIgnoreCase))
            {
                return new TargetDescriptor(TargetKind.Cli, "cli", fullPath, fullPath, new string[] { "agy" });
            }

            if (string.Equals(fileName, "language_server.exe", StringComparison.OrdinalIgnoreCase))
            {
                return new TargetDescriptor(TargetKind.Ide, "ide", fullPath, InferIdeLaunchPath(fullPath), new string[] { "Antigravity", "language_server" });
            }

            string procName = Path.GetFileNameWithoutExtension(fullPath);
            string[] procs = string.IsNullOrEmpty(procName) ? new string[0] : new string[] { procName };
            return new TargetDescriptor(TargetKind.Custom, "custom", fullPath, fullPath, procs);
        }

        private static string InferIdeLaunchPath(string binaryPath)
        {
            try
            {
                string binDir = Path.GetDirectoryName(binaryPath);
                if (!string.IsNullOrEmpty(binDir))
                {
                    string resDir = Path.GetDirectoryName(binDir);
                    if (!string.IsNullOrEmpty(resDir))
                    {
                        string appRoot = Path.GetDirectoryName(resDir);
                        if (!string.IsNullOrEmpty(appRoot))
                        {
                            string candidate = Path.Combine(appRoot, "Antigravity.exe");
                            if (File.Exists(candidate))
                            {
                                return candidate;
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            return Path.Combine(DefaultIdeRoot(), "Antigravity.exe");
        }

        private static string SafeFullPath(string path)
        {
            try
            {
                return Path.GetFullPath(path);
            }
            catch
            {
                return path;
            }
        }
    }
}
