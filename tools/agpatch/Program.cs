using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace AgPatch
{
    public static class Program
    {
        public static int Main(string[] args)
        {
            Stopwatch totalSw = Stopwatch.StartNew();
            CliOptions options = CliParser.Parse(args);

            if (options.ErrorMessage != null)
            {
                if (options.Json)
                {
                    List<TargetReport> errReports = new List<TargetReport>();
                    TargetReport er = new TargetReport();
                    er.Status = "error";
                    er.Action = "parse";
                    er.Message = options.ErrorMessage;
                    er.ExitCode = 1;
                    errReports.Add(er);
                    Console.WriteLine(JsonWriter.SerializeRun("error", 1, totalSw.Elapsed.TotalMilliseconds, errReports));
                }
                else
                {
                    Console.Error.WriteLine(options.ErrorMessage);
                }
                return 1;
            }

            if (options.Mode == OperationMode.Help)
            {
                Console.WriteLine(CliParser.GetHelpText());
                return 0;
            }

            if (options.Mode == OperationMode.Version)
            {
                Console.WriteLine("agpatch " + CliParser.VersionString);
                return 0;
            }

            List<TargetDescriptor> targets = TargetResolver.ResolveTargets(options);
            List<TargetReport> reports = new List<TargetReport>(targets.Count);
            bool multiTarget = targets.Count > 1;

            int overallExit = 0;
            for (int i = 0; i < targets.Count; i++)
            {
                TargetReport report = ProcessTarget(targets[i], options, multiTarget);
                reports.Add(report);
                overallExit = MergeExitCode(overallExit, report.ExitCode);
            }

            totalSw.Stop();

            if (options.Json)
            {
                Console.WriteLine(JsonWriter.SerializeRun(
                    options.Mode.ToString().ToLowerInvariant(),
                    overallExit,
                    totalSw.Elapsed.TotalMilliseconds,
                    reports));
            }
            else if (!options.Quiet && multiTarget)
            {
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "Total targets: {0}, done in {1} ms.",
                    reports.Count,
                    (long)Math.Round(totalSw.Elapsed.TotalMilliseconds)));
            }

            return overallExit;
        }

        private static int MergeExitCode(int current, int next)
        {
            if (next == 0) return current;
            if (current == 0) return next;
            if (current == 2 && next != 2) return next;
            return current;
        }

        private static void PopulateFromScan(TargetReport r, ScanResult scan)
        {
            r.FileSize = scan.FileSize;
            r.Engine = scan.EngineUsed;
            r.GoFuncCount = scan.GoFuncCount;
            r.StockCount = scan.StockCount;
            r.PatchedCount = scan.PatchedCount;
            r.ScanMs = scan.ElapsedMs;
            r.Sites = scan.Sites;
            r.Symbols = scan.ResolvedFunctions;
            r.PatchOffset = -1;
            r.MatchedHex = null;

            if (scan.Sites.Count > 0)
            {
                PatchSite primary = scan.Sites[0];
                for (int i = 0; i < scan.Sites.Count; i++)
                {
                    if (!scan.Sites[i].IsPatched)
                    {
                        primary = scan.Sites[i];
                        break;
                    }
                }
                r.PatchOffset = primary.WriteOffset;
                r.MatchedHex = BinaryPatcher.FormatHex(primary.ContextWindow);
            }

            if (!BinaryPatcher.IsSupportedLayout(scan))
            {
                r.Status = "unsupported";
            }
            else if (scan.StockCount == 0 && scan.PatchedCount > 0)
            {
                r.Status = "patched";
            }
            else if (scan.StockCount > 0 && scan.PatchedCount > 0)
            {
                r.Status = "partial";
            }
            else
            {
                r.Status = "stock";
            }
        }

        private static void PrintSitesVerbose(TargetReport r, string prefix)
        {
            for (int i = 0; i < r.Sites.Count; i++)
            {
                PatchSite s = r.Sites[i];
                string detail = string.IsNullOrEmpty(s.Detail) ? string.Empty : " (" + s.Detail + ")";
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}  [{1}] {2} @ 0x{3:X}{4} -> {5}",
                    prefix,
                    s.RuleId,
                    s.IsPatched ? "patched" : "stock  ",
                    s.WriteOffset,
                    detail,
                    s.FunctionName ?? ""));
            }
        }

        private static TargetReport ProcessTarget(TargetDescriptor target, CliOptions options, bool multiTarget)
        {
            Stopwatch sw = Stopwatch.StartNew();
            TargetReport r = new TargetReport();
            r.TargetKind = target.Kind.ToString().ToLowerInvariant();
            r.Label = target.Label;
            r.Path = target.BinaryPath;
            r.Exists = File.Exists(target.BinaryPath);

            string prefix = multiTarget ? "[" + target.Label + "] " : string.Empty;

            if (!r.Exists)
            {
                r.Status = "missing";
                r.Action = options.Mode.ToString().ToLowerInvariant();
                r.Message = "File not found: " + target.BinaryPath;
                r.ExitCode = 1;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json)
                {
                    Console.Error.WriteLine(prefix + r.Message);
                }
                return r;
            }

            if (options.Mode == OperationMode.ListBackups)
            {
                return HandleListBackups(target, r, options, prefix, sw);
            }

            if (options.Mode == OperationMode.Restore)
            {
                return HandleRestore(target, r, options, prefix, sw);
            }

            // Scan phase (gopclntab primary -> AOB fallback)
            ScanResult scan;
            try
            {
                ScanMode effMode = (options.Mode == OperationMode.Symbols) ? ScanMode.Symbols : options.ScanEngine;
                scan = BinaryPatcher.ScanFile(target.BinaryPath, effMode);
            }
            catch (Exception ex)
            {
                r.Status = "error";
                r.Action = "scan";
                r.Message = "Scan failed: " + ex.Message;
                r.ExitCode = 1;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json)
                {
                    Console.Error.WriteLine(prefix + r.Message);
                }
                return r;
            }

            PopulateFromScan(r, scan);

            if (options.Mode == OperationMode.Symbols)
            {
                r.Action = "symbols";
                r.ExitCode = (r.Symbols.Count > 0) ? 0 : 3;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                r.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "Resolved {0} target Go symbol(s) out of {1} total ({2} ms).",
                    r.Symbols.Count,
                    r.GoFuncCount,
                    (long)Math.Round(r.ScanMs));

                if (!options.Json)
                {
                    Console.WriteLine(prefix + "Target: " + target.BinaryPath);
                    Console.WriteLine(prefix + r.Message);
                    for (int i = 0; i < r.Symbols.Count; i++)
                    {
                        GoFunctionInfo fn = r.Symbols[i];
                        Console.WriteLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}  SYM file=0x{1:X8} va=0x{2:X} sz=0x{3:X} {4}",
                            prefix,
                            fn.FileOffset,
                            fn.VaStart,
                            fn.Size,
                            fn.Key));
                    }
                    if (r.Sites.Count > 0)
                    {
                        PrintSitesVerbose(r, prefix);
                    }
                }
                return r;
            }

            if (!options.Json && !options.Quiet)
            {
                if (multiTarget || options.Verbose)
                {
                    Console.WriteLine(prefix + "Target: " + target.BinaryPath);
                }
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}Scan [{1}]: stock={2} patched={3} total={4} ({5} ms)",
                    prefix,
                    scan.EngineUsed,
                    scan.StockCount,
                    scan.PatchedCount,
                    scan.Sites.Count,
                    (long)Math.Round(scan.ElapsedMs)));
                if (options.Verbose && r.Sites.Count > 0)
                {
                    PrintSitesVerbose(r, prefix);
                }
            }

            if (options.Mode == OperationMode.Status)
            {
                r.Action = "status";
                r.Backups = BinaryPatcher.FindBackups(target.BinaryPath);
                r.ExitCode = (r.Status == "unsupported") ? 3 : 0;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;

                if (r.Status == "patched")
                {
                    r.Message = string.Format(CultureInfo.InvariantCulture, "Fully patched ({0}/{0} sites).", r.PatchedCount);
                }
                else if (r.Status == "partial")
                {
                    r.Message = string.Format(CultureInfo.InvariantCulture, "Partially patched ({0} patched, {1} stock remaining).", r.PatchedCount, r.StockCount);
                }
                else if (r.Status == "stock")
                {
                    r.Message = string.Format(CultureInfo.InvariantCulture, "Stock binary ({0} site(s), first at 0x{1:X}).", r.StockCount, r.PatchOffset);
                }
                else
                {
                    r.Message = string.Format(CultureInfo.InvariantCulture, "Unsupported binary: {0} stock / {1} patched.", r.StockCount, r.PatchedCount);
                }

                if (!options.Json)
                {
                    Console.WriteLine(prefix + r.Message);
                    if (!options.Quiet)
                    {
                        if (!options.Verbose && r.Sites.Count > 0)
                        {
                            PrintSitesVerbose(r, prefix);
                        }
                        Console.WriteLine(string.Format(CultureInfo.InvariantCulture, "{0}Backups found: {1}", prefix, r.Backups.Count));
                        for (int i = 0; i < r.Backups.Count; i++)
                        {
                            Console.WriteLine(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0}  - {1} ({2} bytes, {3:yyyy-MM-dd HH:mm:ss} UTC)",
                                prefix,
                                Path.GetFileName(r.Backups[i].FullPath),
                                r.Backups[i].SizeBytes,
                                r.Backups[i].LastWriteTimeUtc));
                        }
                    }
                }
                return r;
            }

            if (options.Mode == OperationMode.Check)
            {
                r.Action = "check";
                if (r.Status == "patched")
                {
                    r.Message = string.Format(CultureInfo.InvariantCulture, "Already patched ({0}/{0} sites).", r.PatchedCount);
                    r.ExitCode = 0;
                }
                else if (r.Status == "stock" || r.Status == "partial")
                {
                    r.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "{0} binary; {1} pending site(s) (first at 0x{2:X}).",
                        r.Status == "partial" ? "Partially patched" : "Stock",
                        r.StockCount,
                        r.PatchOffset);
                    r.ExitCode = 2;
                }
                else
                {
                    r.Message = string.Format(
                        CultureInfo.InvariantCulture,
                        "Unsupported binary: found {0} stock / {1} patched.",
                        r.StockCount,
                        r.PatchedCount);
                    r.ExitCode = 3;
                }
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json)
                {
                    if (r.ExitCode == 3) Console.Error.WriteLine(prefix + r.Message);
                    else if (!options.Quiet) Console.WriteLine(prefix + r.Message);
                }
                return r;
            }

            // Patch mode
            r.Action = "patch";
            if (r.Status == "patched")
            {
                r.Message = string.Format(CultureInfo.InvariantCulture, "Already patched ({0}/{0} sites).", r.PatchedCount);
                r.ExitCode = 0;
                if (options.Launch)
                {
                    TryLaunch(target, options, r, prefix);
                }
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json && !options.Quiet)
                {
                    Console.WriteLine(prefix + r.Message);
                }
                return r;
            }

            if (r.Status != "stock" && r.Status != "partial")
            {
                r.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "Unsupported binary: found {0} stock / {1} patched.",
                    r.StockCount,
                    r.PatchedCount);
                r.ExitCode = 3;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json)
                {
                    Console.Error.WriteLine(prefix + r.Message);
                }
                return r;
            }

            // Stop target processes unless --no-kill
            if (!options.NoKill)
            {
                Stopwatch killSw = Stopwatch.StartNew();
                int stopped = ProcessManager.StopTargetProcesses(target.ProcessNames, 5000);
                killSw.Stop();
                r.ProcessesStopped = stopped;

                if (stopped > 0)
                {
                    if (!options.Json && !options.Quiet)
                    {
                        Console.WriteLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}Processes stopped: {1} ({2} ms)",
                            prefix,
                            stopped,
                            (long)Math.Round(killSw.Elapsed.TotalMilliseconds)));
                    }

                    scan = BinaryPatcher.ScanFile(target.BinaryPath, options.ScanEngine);
                    PopulateFromScan(r, scan);
                    if (r.Status == "patched")
                    {
                        r.Message = string.Format(CultureInfo.InvariantCulture, "Already patched ({0}/{0} sites).", r.PatchedCount);
                        r.ExitCode = 0;
                        if (options.Launch) TryLaunch(target, options, r, prefix);
                        r.TotalMs = sw.Elapsed.TotalMilliseconds;
                        if (!options.Json && !options.Quiet) Console.WriteLine(prefix + r.Message);
                        return r;
                    }
                    if (r.Status != "stock" && r.Status != "partial")
                    {
                        r.Message = string.Format(
                            CultureInfo.InvariantCulture,
                            "Unsupported binary after stopping: {0} stock / {1} patched.",
                            r.StockCount,
                            r.PatchedCount);
                        r.ExitCode = 3;
                        r.TotalMs = sw.Elapsed.TotalMilliseconds;
                        if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                        return r;
                    }
                }
            }

            // Backup
            if (!options.NoBackup)
            {
                List<BackupEntry> existingBackups = BinaryPatcher.FindBackups(target.BinaryPath);
                if (r.Status == "partial" && existingBackups.Count > 0)
                {
                    r.BackupPath = existingBackups[existingBackups.Count - 1].FullPath;
                    r.BackupCreated = false;
                    if (!options.Json && !options.Quiet)
                    {
                        Console.WriteLine(prefix + "Keeping existing stock backup: " + r.BackupPath);
                    }
                }
                else
                {
                    try
                    {
                        Stopwatch bkSw = Stopwatch.StartNew();
                        string backupPath;
                        bool created = BinaryPatcher.EnsureBackup(target.BinaryPath, out backupPath);
                        bkSw.Stop();
                        r.BackupPath = backupPath;
                        r.BackupCreated = created;
                        if (!options.Json && !options.Quiet)
                        {
                            if (created)
                            {
                                Console.WriteLine(string.Format(
                                    CultureInfo.InvariantCulture,
                                    "{0}Backup: {1} ({2} ms)",
                                    prefix,
                                    backupPath,
                                    (long)Math.Round(bkSw.Elapsed.TotalMilliseconds)));
                            }
                            else
                            {
                                Console.WriteLine(prefix + "Backup exists: " + backupPath);
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        r.Status = "error";
                        r.Message = "Backup failed: " + ex.Message;
                        r.ExitCode = 1;
                        r.TotalMs = sw.Elapsed.TotalMilliseconds;
                        if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                        return r;
                    }
                }
            }

            // Apply all pending patches
            int expectedTotal = scan.Sites.Count;
            int appliedCount;
            try
            {
                Stopwatch writeSw = Stopwatch.StartNew();
                appliedCount = BinaryPatcher.ApplyPendingPatches(target.BinaryPath, scan.Sites);
                writeSw.Stop();

                if (!options.Json && !options.Quiet)
                {
                    for (int i = 0; i < scan.Sites.Count; i++)
                    {
                        PatchSite s = scan.Sites[i];
                        if (!s.IsPatched)
                        {
                            Console.WriteLine(string.Format(
                                CultureInfo.InvariantCulture,
                                "{0}Patched [{1}] at 0x{2:X} ({3})",
                                prefix,
                                s.RuleId,
                                s.WriteOffset,
                                s.Detail ?? ""));
                        }
                    }
                    Console.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}Applied {1} patch site(s) ({2} ms)",
                        prefix,
                        appliedCount,
                        (long)Math.Round(writeSw.Elapsed.TotalMilliseconds)));
                }
            }
            catch (Exception ex)
            {
                r.Status = "error";
                r.Message = "Write failed: " + ex.Message;
                r.ExitCode = 1;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                return r;
            }

            // Verify post-patch
            ScanResult verify = BinaryPatcher.ScanFile(target.BinaryPath, options.ScanEngine);
            PopulateFromScan(r, verify);
            if (verify.StockCount != 0 || verify.PatchedCount != expectedTotal)
            {
                r.Status = "error";
                r.Message = string.Format(
                    CultureInfo.InvariantCulture,
                    "Verification failed after patch (stock={0}, patched={1}, expected={2}).",
                    verify.StockCount,
                    verify.PatchedCount,
                    expectedTotal);
                r.ExitCode = 4;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                return r;
            }

            r.Status = "patched";
            r.ExitCode = 0;

            if (options.Launch)
            {
                TryLaunch(target, options, r, prefix);
            }

            sw.Stop();
            r.TotalMs = sw.Elapsed.TotalMilliseconds;
            r.Message = string.Format(
                CultureInfo.InvariantCulture,
                "Patched {0}/{1} site(s). Done in {2} ms.",
                appliedCount,
                expectedTotal,
                (long)Math.Round(r.TotalMs));

            if (!options.Json && !options.Quiet)
            {
                Console.WriteLine(string.Format(
                    CultureInfo.InvariantCulture,
                    "{0}Done in {1} ms.",
                    prefix,
                    (long)Math.Round(r.TotalMs)));
            }

            return r;
        }

        private static TargetReport HandleListBackups(TargetDescriptor target, TargetReport r, CliOptions options, string prefix, Stopwatch sw)
        {
            r.Action = "list-backups";
            r.Status = "ok";
            r.FileSize = new FileInfo(target.BinaryPath).Length;
            r.Backups = BinaryPatcher.FindBackups(target.BinaryPath);
            r.ExitCode = 0;
            r.TotalMs = sw.Elapsed.TotalMilliseconds;
            r.Message = string.Format(CultureInfo.InvariantCulture, "Found {0} backup(s).", r.Backups.Count);

            if (!options.Json)
            {
                if (!options.Quiet)
                {
                    Console.WriteLine(prefix + "Target: " + target.BinaryPath);
                }
                if (r.Backups.Count == 0)
                {
                    if (!options.Quiet) Console.WriteLine(prefix + "No .orig backups found.");
                }
                else
                {
                    for (int i = 0; i < r.Backups.Count; i++)
                    {
                        BackupEntry b = r.Backups[i];
                        Console.WriteLine(string.Format(
                            CultureInfo.InvariantCulture,
                            "{0}{1} ({2} bytes, {3:yyyy-MM-dd HH:mm:ss} UTC)",
                            prefix,
                            b.FullPath,
                            b.SizeBytes,
                            b.LastWriteTimeUtc));
                    }
                }
            }

            return r;
        }

        private static TargetReport HandleRestore(TargetDescriptor target, TargetReport r, CliOptions options, string prefix, Stopwatch sw)
        {
            r.Action = "restore";
            r.Backups = BinaryPatcher.FindBackups(target.BinaryPath);
            string sourceBackup = options.BackupFile;

            if (string.IsNullOrEmpty(sourceBackup))
            {
                if (r.Backups.Count == 0)
                {
                    r.Status = "error";
                    r.Message = "No .orig backup found for: " + target.BinaryPath;
                    r.ExitCode = 1;
                    r.TotalMs = sw.Elapsed.TotalMilliseconds;
                    if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                    return r;
                }

                sourceBackup = r.Backups[0].FullPath;
                for (int i = 0; i < r.Backups.Count; i++)
                {
                    try
                    {
                        ScanResult bScan = BinaryPatcher.ScanFile(r.Backups[i].FullPath, options.ScanEngine);
                        if (bScan.PatchedCount == 0 && bScan.StockCount > 0)
                        {
                            sourceBackup = r.Backups[i].FullPath;
                            break;
                        }
                    }
                    catch
                    {
                    }
                }
            }
            else if (!File.Exists(sourceBackup))
            {
                r.Status = "error";
                r.Message = "Backup file not found: " + sourceBackup;
                r.ExitCode = 1;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                return r;
            }

            r.BackupPath = sourceBackup;

            if (!options.NoKill)
            {
                r.ProcessesStopped = ProcessManager.StopTargetProcesses(target.ProcessNames, 5000);
            }

            try
            {
                BinaryPatcher.RestoreBackup(sourceBackup, target.BinaryPath);
                ScanResult after = BinaryPatcher.ScanFile(target.BinaryPath, options.ScanEngine);
                PopulateFromScan(r, after);
                r.ExitCode = 0;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                r.Message = "Restored from: " + sourceBackup;

                if (!options.Json && !options.Quiet)
                {
                    Console.WriteLine(prefix + r.Message);
                    Console.WriteLine(string.Format(
                        CultureInfo.InvariantCulture,
                        "{0}Verified: status={1} stock={2} patched={3} ({4} ms)",
                        prefix,
                        r.Status,
                        r.StockCount,
                        r.PatchedCount,
                        (long)Math.Round(r.TotalMs)));
                }
                return r;
            }
            catch (Exception ex)
            {
                r.Status = "error";
                r.Message = "Restore failed: " + ex.Message;
                r.ExitCode = 1;
                r.TotalMs = sw.Elapsed.TotalMilliseconds;
                if (!options.Json) Console.Error.WriteLine(prefix + r.Message);
                return r;
            }
        }

        private static void TryLaunch(TargetDescriptor target, CliOptions options, TargetReport r, string prefix)
        {
            string launchErr;
            if (ProcessManager.LaunchTarget(target, options.LaunchArgs, out launchErr))
            {
                r.Launched = true;
                if (!options.Json && !options.Quiet)
                {
                    Console.WriteLine(prefix + "Launched: " + target.LaunchPath);
                }
            }
            else
            {
                if (!options.Json)
                {
                    Console.Error.WriteLine(prefix + launchErr);
                }
            }
        }
    }
}
