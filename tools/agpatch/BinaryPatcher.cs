using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace AgPatch
{
    public static class BinaryPatcher
    {
        public const int MaxPatternLength = 20;
        private const long ChunkBytes = 256L * 1024L * 1024L;

        private static readonly string[] RegNames = new string[]
        {
            "rax", "rcx", "rdx", "rbx", "rsp", "rbp", "rsi", "rdi",
            "r8",  "r9",  "r10", "r11", "r12", "r13", "r14", "r15"
        };

        // Fallback AOB patch constants (used when symbols are stripped or --mode aob)
        private static readonly byte[] ValidatorPatchAob = new byte[] { 0xC6, 0x40, 0x08, 0x01, 0x90, 0x90 };
        private static readonly byte[] OnboardRetPatchAob = new byte[] { 0xEB, 0xF0, 0x90, 0x90, 0x90, 0x90 };
        private static readonly byte[] CliGuardPatchAob = new byte[] { 0xC6, 0x41, 0x08, 0x01, 0x90, 0xE9 };

        public static ScanResult ScanFile(string filePath)
        {
            return ScanFile(filePath, ScanMode.Auto);
        }

        public static ScanResult ScanFile(string filePath, ScanMode mode)
        {
            Stopwatch sw = Stopwatch.StartNew();
            FileInfo fi = new FileInfo(filePath);
            ScanResult result = new ScanResult();
            result.FileSize = fi.Length;

            if (fi.Length < 15)
            {
                sw.Stop();
                result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
                return result;
            }

            bool usedSymbols = false;
            if (mode == ScanMode.Auto || mode == ScanMode.Symbols)
            {
                GoSymbolTable symTable = null;
                try
                {
                    symTable = GoSymbolResolver.TryResolve(filePath);
                }
                catch
                {
                    symTable = null;
                }

                if (symTable != null && symTable.Functions.Count > 0)
                {
                    result.GoFuncCount = symTable.FuncCount;
                    foreach (KeyValuePair<string, GoFunctionInfo> kv in symTable.Functions)
                    {
                        result.ResolvedFunctions.Add(kv.Value);
                    }
                    result.ResolvedFunctions.Sort(delegate (GoFunctionInfo a, GoFunctionInfo b)
                    {
                        return a.FileOffset.CompareTo(b.FileOffset);
                    });

                    ScanViaSymbols(filePath, symTable, result);
                    if (result.Sites.Count > 0 || mode == ScanMode.Symbols)
                    {
                        result.EngineUsed = "gopclntab";
                        usedSymbols = true;
                    }
                }
                else if (mode == ScanMode.Symbols)
                {
                    result.EngineUsed = "gopclntab";
                    usedSymbols = true;
                }
            }

            if (!usedSymbols)
            {
                result.EngineUsed = "aob";
                ScanViaAob(filePath, fi.Length, result);
            }

            result.Sites.Sort(delegate (PatchSite a, PatchSite b)
            {
                return a.WriteOffset.CompareTo(b.WriteOffset);
            });

            sw.Stop();
            result.ElapsedMs = sw.Elapsed.TotalMilliseconds;
            return result;
        }

        // =====================================================================
        // ENGINE 1: Go gopclntab symbol-guided, register-agnostic analyzer
        // =====================================================================

        private static void ScanViaSymbols(string filePath, GoSymbolTable table, ScanResult result)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                GoFunctionInfo fValidator;
                GoFunctionInfo fOnboard;
                GoFunctionInfo fConsumer;
                GoFunctionInfo fCheckFree;
                GoFunctionInfo fHandleAuth;
                GoFunctionInfo fCommitPlan;

                table.Functions.TryGetValue("(*PersonalAuthValidator).Validate", out fValidator);
                table.Functions.TryGetValue("authclient.ValidateAndOnboardAccount", out fOnboard);
                table.Functions.TryGetValue("authclient.ValidateConsumerPlan", out fConsumer);
                table.Functions.TryGetValue("authclient.checkFreeTierEligibility", out fCheckFree);
                table.Functions.TryGetValue("(*ServerBackend).handleAuthResult.func1", out fHandleAuth);
                table.Functions.TryGetValue("(*ServerBackend).CommitUnifiedPlan", out fCommitPlan);

                if (fValidator != null)
                {
                    byte[] code = ReadBytes(fs, fValidator.FileOffset, fValidator.Size);
                    AnalyzePersonalAuthValidator(fValidator, fOnboard, code, result);
                }

                if (fOnboard != null && fCheckFree != null)
                {
                    byte[] code = ReadBytes(fs, fOnboard.FileOffset, fOnboard.Size);
                    if (AnalyzeEarlyReturnRedirect("onboard-ret", fOnboard, fCheckFree, code, result))
                    {
                        result.OnboardRetCount++;
                    }
                }

                if (fConsumer != null && fCheckFree != null)
                {
                    byte[] code = ReadBytes(fs, fConsumer.FileOffset, fConsumer.Size);
                    if (AnalyzeEarlyReturnRedirect("consumer-ret", fConsumer, fCheckFree, code, result))
                    {
                        result.ConsumerRetCount++;
                    }
                }

                if (fHandleAuth != null)
                {
                    byte[] code = ReadBytes(fs, fHandleAuth.FileOffset, fHandleAuth.Size);
                    AnalyzeCliGuard(fHandleAuth, code, result);
                }

                if (fCommitPlan != null)
                {
                    byte[] code = ReadBytes(fs, fCommitPlan.FileOffset, fCommitPlan.Size);
                    AnalyzeCliGuard(fCommitPlan, code, result);
                }
            }
        }

        private static byte[] ReadBytes(FileStream fs, long offset, int size)
        {
            byte[] buf = new byte[size];
            fs.Seek(offset, SeekOrigin.Begin);
            int total = 0;
            while (total < size)
            {
                int n = fs.Read(buf, total, size - total);
                if (n <= 0) break;
                total += n;
            }
            return buf;
        }

        private static int FindDirectCall(byte[] code, ulong funcVaStart, ulong targetVa)
        {
            for (int i = 0; i <= code.Length - 5; i++)
            {
                if (code[i] == 0xE8)
                {
                    int disp = BitConverter.ToInt32(code, i + 1);
                    ulong dest = (ulong)((long)funcVaStart + i + 5 + disp);
                    if (dest == targetVa)
                    {
                        return i;
                    }
                }
            }
            return -1;
        }

        private static void AnalyzePersonalAuthValidator(GoFunctionInfo func, GoFunctionInfo vaoFunc, byte[] code, ScanResult result)
        {
            int start = 0;
            int end = code.Length;

            if (vaoFunc != null)
            {
                int callPos = FindDirectCall(code, func.VaStart, vaoFunc.VaStart);
                if (callPos >= 0)
                {
                    start = callPos + 5;
                    end = Math.Min(code.Length, start + 64);
                }
            }

            for (int i = start; i < end - 5; i++)
            {
                int rexLen = 0;
                int regHi = 0;
                if (code[i] == 0x41)
                {
                    rexLen = 1;
                    regHi = 8;
                    if (i + 7 > end) break;
                }

                byte op = code[i + rexLen];
                byte modrm = code[i + rexLen + 1];
                int rm = modrm & 7;
                bool isSib = (rm == 4);
                int sibLen = isSib ? 1 : 0;
                if (isSib && (i + rexLen + 2 >= end || code[i + rexLen + 2] != 0x24))
                {
                    continue;
                }

                int dispIdx = i + rexLen + 2 + sibLen;
                if (dispIdx + 4 > end) continue;

                // Stock: [41] 80 (0x78|rm) [24] 08 00 (74 rel8 | 0F 84 rel32)
                if (op == 0x80 && (modrm & 0xF8) == 0x78 && code[dispIdx] == 0x08 && code[dispIdx + 1] == 0x00)
                {
                    int jccIdx = dispIdx + 2;
                    int jccLen = 0;
                    if (jccIdx + 2 <= end && code[jccIdx] == 0x74) jccLen = 2;
                    else if (jccIdx + 6 <= end && code[jccIdx] == 0x0F && code[jccIdx + 1] == 0x84) jccLen = 6;
                    if (jccLen == 0) continue;

                    int totalLen = (jccIdx + jccLen) - i;
                    byte[] patch = BuildValidatorPatch(rexLen == 1, rm, isSib, jccLen);
                    byte[] win = Slice(code, i, Math.Min(16, code.Length - i));
                    AddSite(result, "validator", func.Key, "gopclntab",
                        "reg=" + RegNames[regHi + rm] + ", jcc=" + (jccLen == 2 ? "je-short" : "je-near"),
                        func.FileOffset + i, func.FileOffset + i, patch, win, false);
                    result.ValidatorCount++;
                    return;
                }

                // Patched: [41] C6 (0x40|rm) [24] 08 01 90 90 ...
                if (op == 0xC6 && (modrm & 0xF8) == 0x40 && code[dispIdx] == 0x08 && code[dispIdx + 1] == 0x01)
                {
                    int nopIdx = dispIdx + 2;
                    if (nopIdx + 2 <= end && code[nopIdx] == 0x90 && code[nopIdx + 1] == 0x90)
                    {
                        int jccLen = 2;
                        if (nopIdx + 6 <= end && code[nopIdx + 2] == 0x90 && code[nopIdx + 3] == 0x90 &&
                            code[nopIdx + 4] == 0x90 && code[nopIdx + 5] == 0x90)
                        {
                            jccLen = 6;
                        }
                        byte[] patch = BuildValidatorPatch(rexLen == 1, rm, isSib, jccLen);
                        byte[] win = Slice(code, i, Math.Min(16, code.Length - i));
                        AddSite(result, "validator", func.Key, "gopclntab",
                            "reg=" + RegNames[regHi + rm] + ", jcc=" + (jccLen == 2 ? "je-short" : "je-near"),
                            func.FileOffset + i, func.FileOffset + i, patch, win, true);
                        result.ValidatorCount++;
                        return;
                    }
                }
            }
        }

        private static byte[] BuildValidatorPatch(bool rexB, int rm, bool isSib, int jccLen)
        {
            List<byte> b = new List<byte>(12);
            if (rexB) b.Add(0x41);
            b.Add(0xC6);
            b.Add((byte)(0x40 | rm));
            if (isSib) b.Add(0x24);
            b.Add(0x08);
            b.Add(0x01);
            for (int k = 0; k < jccLen; k++) b.Add(0x90);
            return b.ToArray();
        }

        private static bool AnalyzeEarlyReturnRedirect(string ruleId, GoFunctionInfo func, GoFunctionInfo checkFreeFunc, byte[] code, ScanResult result)
        {
            int callPos = FindDirectCall(code, func.VaStart, checkFreeFunc.VaStart);
            if (callPos < 0)
            {
                return false;
            }

            // Locate `test reg, reg` + `jne earlyRet` immediately after call checkFreeTierEligibility
            int earlyRetOff = -1;
            int searchEnd = Math.Min(code.Length - 2, callPos + 24);
            for (int i = callPos + 5; i < searchEnd; i++)
            {
                if (code[i] == 0x75 && i + 2 <= code.Length)
                {
                    sbyte rel8 = unchecked((sbyte)code[i + 1]);
                    earlyRetOff = i + 2 + rel8;
                    break;
                }
                if (code[i] == 0x0F && i + 6 <= code.Length && code[i + 1] == 0x85)
                {
                    int rel32 = BitConverter.ToInt32(code, i + 2);
                    earlyRetOff = i + 6 + rel32;
                    break;
                }
            }

            if (earlyRetOff < 0 || earlyRetOff + 6 > code.Length)
            {
                return false;
            }

            // Locate the success block in the same function:
            //   C6 40 08 01 [C6 40 20 00] 31 DB 31 C9 C9 C3
            // (mov byte [rax+8], 1 ; ... ; xor ebx, ebx ; xor ecx, ecx ; leave ; ret)
            int successOff = -1;
            for (int i = 0; i <= code.Length - 10; i++)
            {
                if (code[i] == 0xC6 && code[i + 1] == 0x40 && code[i + 2] == 0x08 && code[i + 3] == 0x01)
                {
                    // Verify xor ebx,ebx + xor ecx,ecx + leave + ret within next 16 bytes
                    int tailLimit = Math.Min(code.Length - 6, i + 16);
                    for (int j = i + 4; j <= tailLimit; j++)
                    {
                        bool isXorNil = (code[j] == 0x31 && code[j + 1] == 0xDB && code[j + 2] == 0x31 && code[j + 3] == 0xC9) ||
                                        (code[j] == 0x31 && code[j + 1] == 0xC9 && code[j + 2] == 0x31 && code[j + 3] == 0xDB);
                        if (isXorNil && code[j + 4] == 0xC9 && code[j + 5] == 0xC3)
                        {
                            successOff = i;
                            break;
                        }
                    }
                    if (successOff >= 0) break;
                }
            }

            if (successOff < 0 || successOff == earlyRetOff)
            {
                return false;
            }

            int delta = successOff - earlyRetOff;
            byte[] patch = new byte[6];
            string jmpKind;
            if (delta - 2 >= -128 && delta - 2 <= 127)
            {
                patch[0] = 0xEB;
                patch[1] = unchecked((byte)(sbyte)(delta - 2));
                patch[2] = 0x90;
                patch[3] = 0x90;
                patch[4] = 0x90;
                patch[5] = 0x90;
                jmpKind = "jmp-short(" + (delta >= 0 ? "+" : "") + delta.ToString(CultureInfo.InvariantCulture) + ")";
            }
            else
            {
                int rel32 = delta - 5;
                byte[] relBytes = BitConverter.GetBytes(rel32);
                patch[0] = 0xE9;
                patch[1] = relBytes[0];
                patch[2] = relBytes[1];
                patch[3] = relBytes[2];
                patch[4] = relBytes[3];
                patch[5] = 0x90;
                jmpKind = "jmp-near(" + (delta >= 0 ? "+" : "") + delta.ToString(CultureInfo.InvariantCulture) + ")";
            }

            bool isPatched = BytesEqualAt(code, earlyRetOff, patch);
            bool isStock =
                (code[earlyRetOff] == 0x31 && code[earlyRetOff + 1] == 0xDB &&
                 code[earlyRetOff + 2] == 0x31 && code[earlyRetOff + 3] == 0xC9 &&
                 code[earlyRetOff + 4] == 0xC9 && code[earlyRetOff + 5] == 0xC3) ||
                (code[earlyRetOff] == 0x31 && code[earlyRetOff + 1] == 0xC9 &&
                 code[earlyRetOff + 2] == 0x31 && code[earlyRetOff + 3] == 0xDB &&
                 code[earlyRetOff + 4] == 0xC9 && code[earlyRetOff + 5] == 0xC3);

            if (!isPatched && !isStock)
            {
                return false;
            }

            int winStart = Math.Max(0, earlyRetOff - 8);
            int winLen = Math.Min(code.Length - winStart, 16);
            byte[] win = Slice(code, winStart, winLen);

            AddSite(result, ruleId, func.Key, "gopclntab",
                jmpKind + " -> +0x" + successOff.ToString("X", CultureInfo.InvariantCulture),
                func.FileOffset + earlyRetOff,
                func.FileOffset + earlyRetOff,
                patch,
                win,
                isPatched);
            return true;
        }

        private static void AnalyzeCliGuard(GoFunctionInfo func, byte[] code, ScanResult result)
        {
            // Match ANY GP register r (0..15, excluding rsp/r12):
            //   test r, r          (3B: 48/4D 85 (C0|r<<3|r))
            //   je   TARGET        (6B: 0F 84 rel32  OR  2B: 74 rel8)
            //   [stock]   cmp byte [r+8], 0 ; jne TARGET  (0F 85 rel32 OR 75 rel8)
            //   [patched] mov byte [r+8], 1 ; nop ; jmp TARGET (E9 rel32)  OR  mov byte [r+8], 1 ; jmp TARGET (EB rel8)
            // Invariant: target of JE == target of JNE/JMP AND reg of TEST == reg of CMP/MOV!
            for (int i = 0; i <= code.Length - 11; i++)
            {
                byte rex = code[i];
                if ((rex != 0x48 && rex != 0x4D) || code[i + 1] != 0x85)
                {
                    continue;
                }

                byte tMod = code[i + 2];
                if ((tMod & 0xC0) != 0xC0) continue;
                int regA = (tMod >> 3) & 7;
                int regB = tMod & 7;
                if (regA != regB || regA == 4) continue; // require `test r, r` with non-SIB reg

                bool isHighReg = (rex == 0x4D);
                int fullReg = regA + (isHighReg ? 8 : 0);

                // Parse JE after `test r, r`
                int jePos = i + 3;
                int jeLen;
                int jeTarget;
                if (jePos + 6 <= code.Length && code[jePos] == 0x0F && code[jePos + 1] == 0x84)
                {
                    jeLen = 6;
                    jeTarget = jePos + 6 + BitConverter.ToInt32(code, jePos + 2);
                }
                else if (jePos + 2 <= code.Length && code[jePos] == 0x74)
                {
                    jeLen = 2;
                    jeTarget = jePos + 2 + unchecked((sbyte)code[jePos + 1]);
                }
                else
                {
                    continue;
                }

                int cmpPos = jePos + jeLen;
                int reqRex = isHighReg ? 1 : 0;
                if (cmpPos + reqRex + 6 > code.Length) continue;
                if (isHighReg && code[cmpPos] != 0x41) continue;

                byte op = code[cmpPos + reqRex];
                byte mod = code[cmpPos + reqRex + 1];
                byte disp = code[cmpPos + reqRex + 2];
                byte imm = code[cmpPos + reqRex + 3];
                int jmpPos = cmpPos + reqRex + 4;

                // Stock check: [41] 80 (0x78|regA) 08 00 + (0F 85 rel32 | 75 rel8)
                if (op == 0x80 && mod == (byte)(0x78 | regA) && disp == 0x08 && imm == 0x00)
                {
                    if (jmpPos + 6 <= code.Length && code[jmpPos] == 0x0F && code[jmpPos + 1] == 0x85)
                    {
                        int rel32 = BitConverter.ToInt32(code, jmpPos + 2);
                        int jneTarget = jmpPos + 6 + rel32;
                        if (jneTarget != jeTarget) continue;

                        // Emit [41] C6 (0x40|regA) 08 01 90 E9 (keeps original rel32 bytes untouched!)
                        byte[] patch = BuildCliGuardPatch(isHighReg, regA, true);
                        byte[] win = Slice(code, i, (jmpPos + 6) - i);
                        AddSite(result, "cli-guard", func.Key, "gopclntab",
                            "reg=" + RegNames[fullReg] + ", target=+0x" + jeTarget.ToString("X", CultureInfo.InvariantCulture),
                            func.FileOffset + i, func.FileOffset + cmpPos, patch, win, false);
                        result.CliGuardCount++;
                        i = jmpPos + 5;
                        continue;
                    }
                    if (jmpPos + 2 <= code.Length && code[jmpPos] == 0x75)
                    {
                        sbyte rel8 = unchecked((sbyte)code[jmpPos + 1]);
                        int jneTarget = jmpPos + 2 + rel8;
                        if (jneTarget != jeTarget) continue;

                        // Emit [41] C6 (0x40|regA) 08 01 EB (keeps original rel8 byte untouched!)
                        byte[] patch = BuildCliGuardPatch(isHighReg, regA, false);
                        byte[] win = Slice(code, i, (jmpPos + 2) - i);
                        AddSite(result, "cli-guard", func.Key, "gopclntab",
                            "reg=" + RegNames[fullReg] + ", target=+0x" + jeTarget.ToString("X", CultureInfo.InvariantCulture),
                            func.FileOffset + i, func.FileOffset + cmpPos, patch, win, false);
                        result.CliGuardCount++;
                        i = jmpPos + 1;
                        continue;
                    }
                }

                // Patched check: [41] C6 (0x40|regA) 08 01 + (90 E9 rel32 | EB rel8)
                if (op == 0xC6 && mod == (byte)(0x40 | regA) && disp == 0x08 && imm == 0x01)
                {
                    if (jmpPos + 6 <= code.Length && code[jmpPos] == 0x90 && code[jmpPos + 1] == 0xE9)
                    {
                        int rel32 = BitConverter.ToInt32(code, jmpPos + 2);
                        int jmpTarget = jmpPos + 6 + rel32;
                        if (jmpTarget != jeTarget) continue;

                        byte[] patch = BuildCliGuardPatch(isHighReg, regA, true);
                        byte[] win = Slice(code, i, (jmpPos + 6) - i);
                        AddSite(result, "cli-guard", func.Key, "gopclntab",
                            "reg=" + RegNames[fullReg] + ", target=+0x" + jeTarget.ToString("X", CultureInfo.InvariantCulture),
                            func.FileOffset + i, func.FileOffset + cmpPos, patch, win, true);
                        result.CliGuardCount++;
                        i = jmpPos + 5;
                        continue;
                    }
                    if (jmpPos + 2 <= code.Length && code[jmpPos] == 0xEB)
                    {
                        sbyte rel8 = unchecked((sbyte)code[jmpPos + 1]);
                        int jmpTarget = jmpPos + 2 + rel8;
                        if (jmpTarget != jeTarget) continue;

                        byte[] patch = BuildCliGuardPatch(isHighReg, regA, false);
                        byte[] win = Slice(code, i, (jmpPos + 2) - i);
                        AddSite(result, "cli-guard", func.Key, "gopclntab",
                            "reg=" + RegNames[fullReg] + ", target=+0x" + jeTarget.ToString("X", CultureInfo.InvariantCulture),
                            func.FileOffset + i, func.FileOffset + cmpPos, patch, win, true);
                        result.CliGuardCount++;
                        i = jmpPos + 1;
                        continue;
                    }
                }
            }
        }

        private static byte[] BuildCliGuardPatch(bool isHighReg, int regLow, bool isNear32)
        {
            List<byte> b = new List<byte>(8);
            if (isHighReg) b.Add(0x41);
            b.Add(0xC6);
            b.Add((byte)(0x40 | regLow));
            b.Add(0x08);
            b.Add(0x01);
            if (isNear32)
            {
                b.Add(0x90);
                b.Add(0xE9);
            }
            else
            {
                b.Add(0xEB);
            }
            return b.ToArray();
        }

        // =====================================================================
        // ENGINE 2: Streaming MemoryMappedFile AOB fallback (stripped binaries)
        // =====================================================================

        private static void ScanViaAob(string filePath, long fileLength, ScanResult result)
        {
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
#if NET
            using (MemoryMappedFile mmf = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false))
#else
            using (MemoryMappedFile mmf = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, null, HandleInheritability.None, false))
#endif
            {
                for (long chunkStart = 0; chunkStart < fileLength; chunkStart += ChunkBytes)
                {
                    long remaining = fileLength - chunkStart;
                    if (remaining < 15) break;

                    long viewLength = remaining < (ChunkBytes + MaxPatternLength) ? remaining : (ChunkBytes + MaxPatternLength);
                    long maxStart = (chunkStart + ChunkBytes < fileLength) ? ChunkBytes : (viewLength - 15 + 1);
                    if (maxStart > viewLength - 15 + 1)
                    {
                        maxStart = viewLength - 15 + 1;
                    }

                    using (MemoryMappedViewAccessor accessor = mmf.CreateViewAccessor(chunkStart, viewLength, MemoryMappedFileAccess.Read))
                    {
                        ScanAobView(accessor, chunkStart, maxStart, viewLength, result);
                    }
                }
            }
        }

        private static unsafe void ScanAobView(MemoryMappedViewAccessor accessor, long baseOffset, long maxStart, long viewLength, ScanResult result)
        {
            byte* rawPtr = null;
            accessor.SafeMemoryMappedViewHandle.AcquirePointer(ref rawPtr);
            try
            {
                byte* ptr = rawPtr + accessor.PointerOffset;
                long limit = maxStart;

                for (long i = 0; i < limit; i++)
                {
                    byte b0 = ptr[i];

                    if (b0 == 0x80)
                    {
                        if (ptr[i + 1] == 0x78 && ptr[i + 2] == 0x08 && ptr[i + 3] == 0x00 && ptr[i + 4] == 0x74 &&
                            MatchesValidatorTail(ptr, i))
                        {
                            AddSite(result, "validator", "(*PersonalAuthValidator).Validate", "aob", "reg=rax",
                                baseOffset + i, baseOffset + i, ValidatorPatchAob, CopyWindow(ptr, i, 15), false);
                            result.ValidatorCount++;
                        }
                    }
                    else if (b0 == 0xC6)
                    {
                        if (ptr[i + 1] == 0x40 && ptr[i + 2] == 0x08 && ptr[i + 3] == 0x01)
                        {
                            if (ptr[i + 4] == 0x90 && ptr[i + 5] == 0x90 && MatchesValidatorTail(ptr, i))
                            {
                                AddSite(result, "validator", "(*PersonalAuthValidator).Validate", "aob", "reg=rax",
                                    baseOffset + i, baseOffset + i, ValidatorPatchAob, CopyWindow(ptr, i, 15), true);
                                result.ValidatorCount++;
                            }
                            else if (i + 20 <= viewLength &&
                                     ptr[i + 4] == 0xC6 && ptr[i + 5] == 0x40 && ptr[i + 6] == 0x20 && ptr[i + 7] == 0x00 &&
                                     ptr[i + 8] == 0x31 && ptr[i + 9] == 0xDB && ptr[i + 10] == 0x31 && ptr[i + 11] == 0xC9 &&
                                     ptr[i + 12] == 0xC9 && ptr[i + 13] == 0xC3)
                            {
                                if (ptr[i + 14] == 0x31 && ptr[i + 15] == 0xDB && ptr[i + 16] == 0x31 &&
                                    ptr[i + 17] == 0xC9 && ptr[i + 18] == 0xC9 && ptr[i + 19] == 0xC3)
                                {
                                    AddSite(result, "onboard-ret", "authclient.ValidateAndOnboardAccount", "aob", "jmp-short(-14)",
                                        baseOffset + i, baseOffset + i + 14, OnboardRetPatchAob, CopyWindow(ptr, i, 20), false);
                                    result.OnboardRetCount++;
                                }
                                else if (ptr[i + 14] == 0xEB && ptr[i + 15] == 0xF0 && ptr[i + 16] == 0x90 &&
                                         ptr[i + 17] == 0x90 && ptr[i + 18] == 0x90 && ptr[i + 19] == 0x90)
                                {
                                    AddSite(result, "onboard-ret", "authclient.ValidateAndOnboardAccount", "aob", "jmp-short(-14)",
                                        baseOffset + i, baseOffset + i + 14, OnboardRetPatchAob, CopyWindow(ptr, i, 20), true);
                                    result.OnboardRetCount++;
                                }
                            }
                        }
                    }
                    else if (b0 == 0x48)
                    {
                        if (i + 19 <= viewLength &&
                            ptr[i + 1] == 0x85 && ptr[i + 2] == 0xC9 &&
                            ptr[i + 3] == 0x0F && ptr[i + 4] == 0x84 &&
                            ptr[i + 7] == 0x00 && ptr[i + 8] == 0x00 &&
                            ptr[i + 17] == 0x00 && ptr[i + 18] == 0x00)
                        {
                            if (ptr[i + 9] == 0x80 && ptr[i + 10] == 0x79 && ptr[i + 11] == 0x08 &&
                                ptr[i + 12] == 0x00 && ptr[i + 13] == 0x0F && ptr[i + 14] == 0x85)
                            {
                                AddSite(result, "cli-guard", "ServerBackend.cli-guard", "aob", "reg=rcx",
                                    baseOffset + i, baseOffset + i + 9, CliGuardPatchAob, CopyWindow(ptr, i, 19), false);
                                result.CliGuardCount++;
                            }
                            else if (ptr[i + 9] == 0xC6 && ptr[i + 10] == 0x41 && ptr[i + 11] == 0x08 &&
                                     ptr[i + 12] == 0x01 && ptr[i + 13] == 0x90 && ptr[i + 14] == 0xE9)
                            {
                                AddSite(result, "cli-guard", "ServerBackend.cli-guard", "aob", "reg=rcx",
                                    baseOffset + i, baseOffset + i + 9, CliGuardPatchAob, CopyWindow(ptr, i, 19), true);
                                result.CliGuardCount++;
                            }
                        }
                    }
                }
            }
            finally
            {
                if (rawPtr != null)
                {
                    accessor.SafeMemoryMappedViewHandle.ReleasePointer();
                }
            }
        }

        // =====================================================================
        // Shared helpers
        // =====================================================================

        private static void AddSite(
            ScanResult result,
            string ruleId,
            string funcName,
            string engine,
            string detail,
            long matchOffset,
            long writeOffset,
            byte[] patchBytes,
            byte[] window,
            bool isPatched)
        {
            PatchSite site = new PatchSite();
            site.RuleId = ruleId;
            site.FunctionName = funcName;
            site.Engine = engine;
            site.Detail = detail;
            site.MatchOffset = matchOffset;
            site.WriteOffset = writeOffset;
            site.PatchBytes = patchBytes;
            site.ContextWindow = window;
            site.IsPatched = isPatched;
            result.Sites.Add(site);

            if (isPatched) result.PatchedCount++;
            else result.StockCount++;
        }

        private static unsafe bool MatchesValidatorTail(byte* ptr, long i)
        {
            return ptr[i + 6] == 0x48 &&
                   ptr[i + 7] == 0x8B &&
                   ptr[i + 9] == 0x24 &&
                   ptr[i + 11] == 0x48 &&
                   ptr[i + 12] == 0x89 &&
                   ptr[i + 14] == 0x60;
        }

        private static unsafe byte[] CopyWindow(byte* ptr, long offset, int length)
        {
            byte[] buf = new byte[length];
            for (int j = 0; j < length; j++) buf[j] = ptr[offset + j];
            return buf;
        }

        private static byte[] Slice(byte[] src, int offset, int length)
        {
            byte[] buf = new byte[length];
            Buffer.BlockCopy(src, offset, buf, 0, length);
            return buf;
        }

        private static bool BytesEqualAt(byte[] buf, int offset, byte[] needle)
        {
            if (offset < 0 || offset + needle.Length > buf.Length) return false;
            for (int i = 0; i < needle.Length; i++)
            {
                if (buf[offset + i] != needle[i]) return false;
            }
            return true;
        }

        public static bool IsSupportedLayout(ScanResult scan)
        {
            if (scan == null || scan.Sites.Count == 0)
            {
                return false;
            }
            if (scan.ValidatorCount > 1 || scan.OnboardRetCount > 1 || scan.ConsumerRetCount > 1)
            {
                return false;
            }
            return (scan.ValidatorCount == 1 || scan.OnboardRetCount == 1 || scan.ConsumerRetCount == 1 || scan.CliGuardCount > 0);
        }

        public static string BuildBackupPath(string filePath)
        {
            FileInfo fi = new FileInfo(filePath);
            string stamp = fi.LastWriteTimeUtc.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            return string.Concat(filePath, ".", fi.Length.ToString(CultureInfo.InvariantCulture), "-", stamp, ".orig");
        }

        public static bool EnsureBackup(string filePath, out string backupPath)
        {
            backupPath = BuildBackupPath(filePath);
            if (File.Exists(backupPath))
            {
                return false;
            }
            File.Copy(filePath, backupPath, false);
            return true;
        }

        public static int ApplyPendingPatches(string filePath, List<PatchSite> sites)
        {
            int applied = 0;
            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                for (int i = 0; i < sites.Count; i++)
                {
                    PatchSite s = sites[i];
                    if (s.IsPatched) continue;
                    fs.Seek(s.WriteOffset, SeekOrigin.Begin);
                    fs.Write(s.PatchBytes, 0, s.PatchBytes.Length);
                    applied++;
                }
                fs.Flush(true);
            }
            return applied;
        }

        public static List<BackupEntry> FindBackups(string filePath)
        {
            List<BackupEntry> entries = new List<BackupEntry>();
            string dir = Path.GetDirectoryName(filePath);
            string fileName = Path.GetFileName(filePath);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir))
            {
                return entries;
            }

            string pattern = fileName + ".*.orig";
            string[] files = Directory.GetFiles(dir, pattern, SearchOption.TopDirectoryOnly);
            for (int i = 0; i < files.Length; i++)
            {
                FileInfo fi = new FileInfo(files[i]);
                BackupEntry entry = new BackupEntry();
                entry.FullPath = fi.FullName;
                entry.SizeBytes = fi.Length;
                entry.LastWriteTimeUtc = fi.LastWriteTimeUtc;
                entries.Add(entry);
            }

            entries.Sort(delegate (BackupEntry a, BackupEntry b)
            {
                return b.LastWriteTimeUtc.CompareTo(a.LastWriteTimeUtc);
            });

            return entries;
        }

        public static void RestoreBackup(string backupPath, string targetPath)
        {
            File.Copy(backupPath, targetPath, true);
        }

        public static string FormatHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder(bytes.Length * 3);
            for (int i = 0; i < bytes.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                sb.Append(bytes[i].ToString("X2", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }
    }
}
