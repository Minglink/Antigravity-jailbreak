using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace AgPatch
{
    public static class ProcessManager
    {
        public static int StopTargetProcesses(string[] processNames, int waitTimeoutMs)
        {
            if (processNames == null || processNames.Length == 0)
            {
                return 0;
            }

            int currentPid = Process.GetCurrentProcess().Id;
            List<Process> targets = new List<Process>();

            for (int i = 0; i < processNames.Length; i++)
            {
                string name = processNames[i];
                if (string.IsNullOrEmpty(name)) continue;

                Process[] found;
                try
                {
                    found = Process.GetProcessesByName(name);
                }
                catch
                {
                    continue;
                }

                for (int j = 0; j < found.Length; j++)
                {
                    Process p = found[j];
                    if (p.Id == currentPid)
                    {
                        p.Dispose();
                        continue;
                    }
                    targets.Add(p);
                }
            }

            if (targets.Count == 0)
            {
                return 0;
            }

            int stopped = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                try
                {
                    targets[i].Kill();
                    stopped++;
                }
                catch
                {
                    // Process may have already exited or require elevated permissions
                }
            }

            for (int i = 0; i < targets.Count; i++)
            {
                try
                {
                    targets[i].WaitForExit(waitTimeoutMs);
                }
                catch
                {
                }
                finally
                {
                    targets[i].Dispose();
                }
            }

            return stopped;
        }

        public static bool LaunchTarget(TargetDescriptor target, string launchArgs, out string errorMessage)
        {
            errorMessage = null;
            if (target == null || string.IsNullOrEmpty(target.LaunchPath))
            {
                errorMessage = "Launch path is not configured.";
                return false;
            }

            if (!File.Exists(target.LaunchPath))
            {
                errorMessage = "Executable not found: " + target.LaunchPath;
                return false;
            }

            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = target.LaunchPath;
                psi.UseShellExecute = true;
                if (!string.IsNullOrEmpty(launchArgs))
                {
                    psi.Arguments = launchArgs;
                }
                string dir = Path.GetDirectoryName(target.LaunchPath);
                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir))
                {
                    psi.WorkingDirectory = dir;
                }
                Process.Start(psi);
                return true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
                return false;
            }
        }
    }
}
