using System;
using System.Collections.Generic;

namespace AgPatch
{
    public enum TargetKind
    {
        Auto = 0,
        Ide = 1,
        Cli = 2,
        Custom = 3
    }

    public enum OperationMode
    {
        Patch = 0,
        Check = 1,
        Status = 2,
        Restore = 3,
        ListBackups = 4,
        Symbols = 5,
        Help = 6,
        Version = 7
    }

    public enum ScanMode
    {
        Auto = 0,
        Symbols = 1,
        Aob = 2
    }

    public sealed class CliOptions
    {
        public OperationMode Mode = OperationMode.Patch;
        public ScanMode ScanEngine = ScanMode.Auto;
        public bool SelectIde = false;
        public bool SelectCli = false;
        public bool SelectAll = false;
        public List<string> ExplicitPaths = new List<string>();

        public bool NoBackup = false;
        public bool NoKill = false;
        public bool NoTelegram = true;
        public bool Launch = false;
        public string LaunchArgs = null;
        public bool Quiet = false;
        public bool Verbose = false;
        public bool Json = false;
        public string BackupFile = null;
        public string ErrorMessage = null;
    }

    public sealed class TargetDescriptor
    {
        public TargetKind Kind;
        public string Label;
        public string BinaryPath;
        public string LaunchPath;
        public string[] ProcessNames;

        public TargetDescriptor(TargetKind kind, string label, string binaryPath, string launchPath, string[] processNames)
        {
            Kind = kind;
            Label = label;
            BinaryPath = binaryPath;
            LaunchPath = launchPath;
            ProcessNames = processNames ?? new string[0];
        }
    }

    public sealed class PatchSite
    {
        public string RuleId;
        public string FunctionName;
        public string Engine;
        public string Detail;
        public long MatchOffset;
        public long WriteOffset;
        public byte[] PatchBytes;
        public byte[] ContextWindow;
        public bool IsPatched;
    }

    public sealed class ScanResult
    {
        public long FileSize;
        public string EngineUsed = "aob";
        public long GoFuncCount;
        public List<GoFunctionInfo> ResolvedFunctions = new List<GoFunctionInfo>();
        public List<PatchSite> Sites = new List<PatchSite>();
        public int StockCount;
        public int PatchedCount;
        public int ValidatorCount;
        public int OnboardRetCount;
        public int ConsumerRetCount;
        public int CliGuardCount;
        public double ElapsedMs;
    }

    public sealed class BackupEntry
    {
        public string FullPath;
        public long SizeBytes;
        public DateTime LastWriteTimeUtc;
    }

    public sealed class TargetReport
    {
        public string TargetKind;
        public string Label;
        public string Path;
        public bool Exists;
        public long FileSize;
        public string Engine;
        public long GoFuncCount;
        public string Status;
        public string Action;
        public int StockCount;
        public int PatchedCount;
        public long PatchOffset = -1;
        public string MatchedHex;
        public List<PatchSite> Sites = new List<PatchSite>();
        public List<GoFunctionInfo> Symbols = new List<GoFunctionInfo>();
        public string BackupPath;
        public bool BackupCreated;
        public int ProcessesStopped;
        public bool Launched;
        public double ScanMs;
        public double TotalMs;
        public string Message;
        public List<BackupEntry> Backups = new List<BackupEntry>();
        public int ExitCode;
    }
}
