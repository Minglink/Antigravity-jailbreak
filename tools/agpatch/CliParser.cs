using System;

namespace AgPatch
{
    public static class CliParser
    {
        public const string VersionString = "3.0.0";

        public static CliOptions Parse(string[] args)
        {
            CliOptions opt = new CliOptions();
            if (args == null)
            {
                return opt;
            }

            bool positionalOnly = false;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                if (string.IsNullOrEmpty(arg))
                {
                    continue;
                }

                if (!positionalOnly && arg == "--")
                {
                    positionalOnly = true;
                    continue;
                }

                if (!positionalOnly && arg.StartsWith("-", StringComparison.Ordinal))
                {
                    switch (arg)
                    {
                        case "-h":
                        case "--help":
                            opt.Mode = OperationMode.Help;
                            return opt;

                        case "-V":
                        case "--version":
                            opt.Mode = OperationMode.Version;
                            return opt;

                        case "--check":
                        case "--dry-run":
                            opt.Mode = OperationMode.Check;
                            break;

                        case "--status":
                            opt.Mode = OperationMode.Status;
                            break;

                        case "--symbols":
                            opt.Mode = OperationMode.Symbols;
                            break;

                        case "--restore":
                            opt.Mode = OperationMode.Restore;
                            break;

                        case "--list-backups":
                            opt.Mode = OperationMode.ListBackups;
                            break;

                        case "--cli":
                            opt.SelectCli = true;
                            break;

                        case "--ide":
                            opt.SelectIde = true;
                            break;

                        case "--all":
                            opt.SelectAll = true;
                            break;

                        case "--mode":
                            if (i + 1 >= args.Length)
                            {
                                opt.ErrorMessage = "Missing value for --mode (expected: auto, symbols, aob)";
                                return opt;
                            }
                            if (!TryParseScanMode(args[++i], out opt.ScanEngine))
                            {
                                opt.ErrorMessage = "Invalid --mode value: " + args[i] + " (expected: auto, symbols, aob)";
                                return opt;
                            }
                            break;

                        case "--no-backup":
                            opt.NoBackup = true;
                            break;

                        case "--no-kill":
                            opt.NoKill = true;
                            break;

                        case "--no-telegram":
                            opt.NoTelegram = true;
                            break;

                        case "--launch":
                            opt.Launch = true;
                            break;

                        case "--launch-args":
                            if (i + 1 >= args.Length)
                            {
                                opt.ErrorMessage = "Missing value for --launch-args";
                                return opt;
                            }
                            opt.LaunchArgs = args[++i];
                            break;

                        case "--backup-file":
                            if (i + 1 >= args.Length)
                            {
                                opt.ErrorMessage = "Missing value for --backup-file";
                                return opt;
                            }
                            opt.BackupFile = args[++i];
                            break;

                        case "-q":
                        case "--quiet":
                            opt.Quiet = true;
                            break;

                        case "-v":
                        case "--verbose":
                            opt.Verbose = true;
                            break;

                        case "--json":
                            opt.Json = true;
                            break;

                        default:
                            if (arg.StartsWith("--mode=", StringComparison.Ordinal))
                            {
                                string val = arg.Substring("--mode=".Length);
                                if (!TryParseScanMode(val, out opt.ScanEngine))
                                {
                                    opt.ErrorMessage = "Invalid --mode value: " + val + " (expected: auto, symbols, aob)";
                                    return opt;
                                }
                                break;
                            }
                            if (arg.StartsWith("--launch-args=", StringComparison.Ordinal))
                            {
                                opt.LaunchArgs = arg.Substring("--launch-args=".Length);
                                break;
                            }
                            if (arg.StartsWith("--backup-file=", StringComparison.Ordinal))
                            {
                                opt.BackupFile = arg.Substring("--backup-file=".Length);
                                break;
                            }
                            opt.ErrorMessage = "Unknown option: " + arg;
                            return opt;
                    }
                }
                else
                {
                    opt.ExplicitPaths.Add(arg);
                }
            }

            return opt;
        }

        private static bool TryParseScanMode(string raw, out ScanMode mode)
        {
            if (string.Equals(raw, "auto", StringComparison.OrdinalIgnoreCase)) { mode = ScanMode.Auto; return true; }
            if (string.Equals(raw, "symbols", StringComparison.OrdinalIgnoreCase)) { mode = ScanMode.Symbols; return true; }
            if (string.Equals(raw, "aob", StringComparison.OrdinalIgnoreCase)) { mode = ScanMode.Aob; return true; }
            mode = ScanMode.Auto;
            return false;
        }

        public static string GetHelpText()
        {
            return
                "agpatch " + VersionString + " - Antigravity IDE & CLI (agy.exe) symbol-guided binary patcher\n\n" +
                "Usage:\n" +
                "  agpatch [path ...] [options]\n\n" +
                "Target Selection:\n" +
                "  --cli                  Auto-discover and target Antigravity CLI (agy.exe)\n" +
                "  --ide                  Target desktop IDE language_server.exe (default)\n" +
                "  --all                  Target both desktop IDE and CLI (agy.exe)\n" +
                "  [path ...]             Explicit target binary path(s)\n\n" +
                "Operations:\n" +
                "  (default)              Scan, stop target process, backup .orig, patch, verify\n" +
                "  --check, --dry-run     Scan only, do not modify (exit 2 when stock/partial, 0 when patched)\n" +
                "  --status               Show binary state, patch sites, and .orig backups\n" +
                "  --symbols              Inspect resolved Go pclntab symbols and detected sites\n" +
                "  --restore              Restore target from pure-stock (or --backup-file) .orig backup\n" +
                "  --list-backups         List available .orig backup files for target(s)\n\n" +
                "Options:\n" +
                "  --mode <m>             Scan engine: auto (default: gopclntab -> aob), symbols, aob\n" +
                "  --no-backup            Skip creating .orig backup before patching\n" +
                "  --no-kill              Do not terminate running target processes\n" +
                "  --no-telegram          Accepted for backward compatibility (no-op)\n" +
                "  --backup-file <path>   Explicit .orig file to use with --restore\n" +
                "  --launch               Launch target executable after patching\n" +
                "  --launch-args <args>   Arguments passed to executable when --launch is set\n" +
                "  --json                 Emit machine-readable JSON output to stdout\n" +
                "  -v, --verbose          Show per-site rule, register/jump details, and hex window\n" +
                "  -q, --quiet            Minimal output\n" +
                "  -V, --version          Show version\n" +
                "  -h, --help             Show this help\n\n" +
                "Environment:\n" +
                "  AGY_PATH               Override path to agy.exe (file or directory)\n" +
                "  ANTIGRAVITY_LS_PATH    Override path to language_server.exe\n\n" +
                "Exit Codes:\n" +
                "  0  Success / fully patched / help\n" +
                "  1  CLI error, file missing, or I/O failure\n" +
                "  2  Stock or partially patched binary found in --check mode\n" +
                "  3  Unsupported binary layout\n" +
                "  4  Post-patch verification failed";
        }
    }
}
