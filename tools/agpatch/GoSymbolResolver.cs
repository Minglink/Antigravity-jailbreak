using System;
using System.Collections.Generic;
using System.IO;
using System.IO.MemoryMappedFiles;
using System.Text;

namespace AgPatch
{
    public sealed class PeSection
    {
        public string Name;
        public long RawOffset;
        public long RawSize;
        public ulong VirtualAddress;
        public long VirtualSize;
    }

    public sealed class GoFunctionInfo
    {
        public string Key;
        public string FullName;
        public ulong VaStart;
        public ulong VaEnd;
        public long FileOffset;
        public int Size;
    }

    public sealed class GoSymbolTable
    {
        public ulong ImageBase;
        public ulong TextStartVa;
        public long TextRawOffset;
        public ulong TextSectionVa;
        public long PclntabFileOffset;
        public uint Magic;
        public long FuncCount;
        public Dictionary<string, GoFunctionInfo> Functions = new Dictionary<string, GoFunctionInfo>(StringComparer.Ordinal);
    }

    public static class GoSymbolResolver
    {
        // Target Go function suffixes to resolve in a single pclntab pass
        private static readonly string[] TargetKeys = new string[]
        {
            "(*PersonalAuthValidator).Validate",
            "authclient.ValidateAndOnboardAccount",
            "authclient.ValidateConsumerPlan",
            "authclient.checkFreeTierEligibility",
            "(*ServerBackend).handleAuthResult.func1",
            "(*ServerBackend).CommitUnifiedPlan"
        };

        public static GoSymbolTable TryResolve(string filePath)
        {
            FileInfo fi = new FileInfo(filePath);
            if (fi.Length < 0x1000)
            {
                return null;
            }

            using (FileStream fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                ulong imageBase;
                List<PeSection> sections = ReadPeSections(fs, out imageBase);
                if (sections == null || sections.Count == 0)
                {
                    return null;
                }

                PeSection textSec = FindSection(sections, ".text");
                PeSection rdataSec = FindSection(sections, ".rdata");
                if (textSec == null || rdataSec == null || rdataSec.RawSize < 0x100)
                {
                    return null;
                }
                if (rdataSec.RawOffset + rdataSec.RawSize > fi.Length)
                {
                    return null;
                }

                PeSection dataSec = FindSection(sections, ".data");

#if NET
                using (MemoryMappedFile mmf = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, HandleInheritability.None, false))
#else
                using (MemoryMappedFile mmf = MemoryMappedFile.CreateFromFile(fs, null, 0, MemoryMappedFileAccess.Read, null, HandleInheritability.None, false))
#endif
                using (MemoryMappedViewAccessor rdataAcc = mmf.CreateViewAccessor(rdataSec.RawOffset, rdataSec.RawSize, MemoryMappedFileAccess.Read))
                {
                    long pclnRel;
                    uint magic;
                    if (!FindPclntab(rdataAcc, rdataSec.RawSize, out pclnRel, out magic))
                    {
                        return null;
                    }

                    GoSymbolTable table = ParsePclntab(
                        mmf,
                        rdataAcc,
                        rdataSec,
                        textSec,
                        dataSec,
                        imageBase,
                        pclnRel,
                        magic,
                        fi.Length);

                    return table;
                }
            }
        }

        private static List<PeSection> ReadPeSections(FileStream fs, out ulong imageBase)
        {
            imageBase = 0;
            byte[] hdr = new byte[0x1000];
            fs.Seek(0, SeekOrigin.Begin);
            int read = fs.Read(hdr, 0, hdr.Length);
            if (read < 0x100 || hdr[0] != (byte)'M' || hdr[1] != (byte)'Z')
            {
                return null;
            }

            int peOff = BitConverter.ToInt32(hdr, 0x3C);
            if (peOff <= 0 || peOff + 0x108 > read)
            {
                return null;
            }
            if (hdr[peOff] != (byte)'P' || hdr[peOff + 1] != (byte)'E' || hdr[peOff + 2] != 0 || hdr[peOff + 3] != 0)
            {
                return null;
            }

            ushort numSections = BitConverter.ToUInt16(hdr, peOff + 6);
            ushort optSize = BitConverter.ToUInt16(hdr, peOff + 20);
            ushort optMagic = BitConverter.ToUInt16(hdr, peOff + 24);
            if (optMagic != 0x20B) // PE32+ (x64)
            {
                return null;
            }

            imageBase = BitConverter.ToUInt64(hdr, peOff + 24 + 24);
            int secTableOff = peOff + 24 + optSize;
            if (secTableOff + numSections * 40 > read)
            {
                // Re-read larger header if needed
                byte[] fullHdr = new byte[secTableOff + numSections * 40];
                fs.Seek(0, SeekOrigin.Begin);
                if (fs.Read(fullHdr, 0, fullHdr.Length) < fullHdr.Length)
                {
                    return null;
                }
                hdr = fullHdr;
            }

            List<PeSection> list = new List<PeSection>(numSections);
            for (int i = 0; i < numSections; i++)
            {
                int o = secTableOff + i * 40;
                int nameLen = 8;
                while (nameLen > 0 && hdr[o + nameLen - 1] == 0) nameLen--;
                PeSection s = new PeSection();
                s.Name = Encoding.ASCII.GetString(hdr, o, nameLen);
                s.VirtualSize = BitConverter.ToUInt32(hdr, o + 8);
                s.VirtualAddress = imageBase + BitConverter.ToUInt32(hdr, o + 12);
                s.RawSize = BitConverter.ToUInt32(hdr, o + 16);
                s.RawOffset = BitConverter.ToUInt32(hdr, o + 20);
                list.Add(s);
            }
            return list;
        }

        private static PeSection FindSection(List<PeSection> sections, string name)
        {
            for (int i = 0; i < sections.Count; i++)
            {
                if (string.Equals(sections[i].Name, name, StringComparison.Ordinal))
                {
                    return sections[i];
                }
            }
            return null;
        }

        private static unsafe bool FindPclntab(MemoryMappedViewAccessor acc, long rdataSize, out long pclnRel, out uint foundMagic)
        {
            pclnRel = -1;
            foundMagic = 0;
            byte* rawPtr = null;
            acc.SafeMemoryMappedViewHandle.AcquirePointer(ref rawPtr);
            try
            {
                byte* p = rawPtr + acc.PointerOffset;
                long limit = rdataSize - 0x48;

                // Go 1.20+ magic: F1 FF FF FF 00 00 01 08 (little-endian 0xFFFFFFF1)
                // Go 1.18-1.19:   F0 FF FF FF 00 00 01 08 (little-endian 0xFFFFFFF0)
                for (long i = 0; i < limit; i += 8)
                {
                    byte b0 = p[i];
                    if ((b0 == 0xF1 || b0 == 0xF0) &&
                        p[i + 1] == 0xFF && p[i + 2] == 0xFF && p[i + 3] == 0xFF &&
                        p[i + 4] == 0x00 && p[i + 5] == 0x00 &&
                        p[i + 6] == 0x01 && p[i + 7] == 0x08)
                    {
                        ulong nfunc = *(ulong*)(p + i + 8);
                        ulong funcnameOff = *(ulong*)(p + i + 32);
                        ulong pclnOff = *(ulong*)(p + i + 64);

                        if (nfunc >= 100 && nfunc <= 2000000 &&
                            funcnameOff > 0 && funcnameOff < (ulong)(rdataSize - i) &&
                            pclnOff > 0 && pclnOff + (nfunc + 1) * 8 <= (ulong)(rdataSize - i))
                        {
                            pclnRel = i;
                            foundMagic = *(uint*)(p + i);
                            return true;
                        }
                    }
                }
                return false;
            }
            finally
            {
                if (rawPtr != null)
                {
                    acc.SafeMemoryMappedViewHandle.ReleasePointer();
                }
            }
        }

        private static unsafe GoSymbolTable ParsePclntab(
            MemoryMappedFile mmf,
            MemoryMappedViewAccessor rdataAcc,
            PeSection rdataSec,
            PeSection textSec,
            PeSection dataSec,
            ulong imageBase,
            long pclnRel,
            uint magic,
            long fileLength)
        {
            byte* rawPtr = null;
            rdataAcc.SafeMemoryMappedViewHandle.AcquirePointer(ref rawPtr);
            try
            {
                byte* p = rawPtr + rdataAcc.PointerOffset;
                byte* hdr = p + pclnRel;

                ulong nfunc = *(ulong*)(hdr + 8);
                ulong textStart = *(ulong*)(hdr + 24);
                ulong funcnameOff = *(ulong*)(hdr + 32);
                ulong pclnOff = *(ulong*)(hdr + 64);

                long fnBase = pclnRel + (long)funcnameOff;
                long ftabBase = pclnRel + (long)pclnOff;
                uint lastEntryOff = *(uint*)(p + ftabBase + (long)nfunc * 8);

                // Resolve textStart when Go 1.20+ header leaves it 0 (relocated in moduledata)
                if (textStart == 0)
                {
                    ulong pclnVa = rdataSec.VirtualAddress + (ulong)pclnRel;
                    ulong fromMod = TryFindTextStartInModuleData(mmf, dataSec, pclnVa, lastEntryOff, textSec.VirtualAddress, fileLength);
                    textStart = (fromMod != 0) ? fromMod : textSec.VirtualAddress;
                }

                GoSymbolTable table = new GoSymbolTable();
                table.ImageBase = imageBase;
                table.TextStartVa = textStart;
                table.TextRawOffset = textSec.RawOffset;
                table.TextSectionVa = textSec.VirtualAddress;
                table.PclntabFileOffset = rdataSec.RawOffset + pclnRel;
                table.Magic = magic;
                table.FuncCount = (long)nfunc;

                // Pre-encode ASCII suffix bytes for fast zero-allocation matching
                byte[][] suffixBytes = new byte[TargetKeys.Length][];
                for (int k = 0; k < TargetKeys.Length; k++)
                {
                    suffixBytes[k] = Encoding.ASCII.GetBytes(TargetKeys[k]);
                }

                long rdataSize = rdataSec.RawSize;
                for (long mid = 0; mid < (long)nfunc; mid++)
                {
                    uint entryOff = *(uint*)(p + ftabBase + mid * 8);
                    uint funcInfoOff = *(uint*)(p + ftabBase + mid * 8 + 4);
                    long infoPos = ftabBase + (long)funcInfoOff;
                    if (infoPos + 8 > rdataSize) continue;

                    int nameOff = *(int*)(p + infoPos + 4);
                    if (nameOff < 0) continue;
                    long namePos = fnBase + nameOff;
                    if (namePos < 0 || namePos >= rdataSize) continue;

                    // Compute null-terminated string length
                    long nameEnd = namePos;
                    long maxEnd = namePos + 512;
                    if (maxEnd > rdataSize) maxEnd = rdataSize;
                    while (nameEnd < maxEnd && p[nameEnd] != 0) nameEnd++;
                    int nameLen = (int)(nameEnd - namePos);
                    if (nameLen < 16) continue;

                    // Fast suffix match against TargetKeys
                    for (int k = 0; k < suffixBytes.Length; k++)
                    {
                        byte[] suf = suffixBytes[k];
                        if (nameLen < suf.Length) continue;
                        long startCmp = nameEnd - suf.Length;
                        if (p[startCmp] != suf[0] || p[nameEnd - 1] != suf[suf.Length - 1]) continue;

                        bool match = true;
                        for (int j = 1; j < suf.Length - 1; j++)
                        {
                            if (p[startCmp + j] != suf[j])
                            {
                                match = false;
                                break;
                            }
                        }

                        if (match)
                        {
                            // Require package boundary before suffix ('.', '/', or exact start)
                            if (startCmp > namePos)
                            {
                                byte prev = p[startCmp - 1];
                                if (prev != (byte)'.' && prev != (byte)'/')
                                {
                                    continue;
                                }
                            }

                            uint nextEntryOff = *(uint*)(p + ftabBase + (mid + 1) * 8);
                            ulong vaStart = textStart + entryOff;
                            ulong vaEnd = textStart + nextEntryOff;
                            if (vaEnd <= vaStart || vaStart < textSec.VirtualAddress) continue;

                            long fileOff = textSec.RawOffset + (long)(vaStart - textSec.VirtualAddress);
                            int funcSize = (int)(vaEnd - vaStart);
                            if (fileOff < 0 || fileOff + funcSize > fileLength) continue;

                            string key = TargetKeys[k];
                            if (!table.Functions.ContainsKey(key))
                            {
                                byte[] nameBuf = new byte[nameLen];
                                for (int j = 0; j < nameLen; j++) nameBuf[j] = p[namePos + j];

                                GoFunctionInfo info = new GoFunctionInfo();
                                info.Key = key;
                                info.FullName = Encoding.UTF8.GetString(nameBuf);
                                info.VaStart = vaStart;
                                info.VaEnd = vaEnd;
                                info.FileOffset = fileOff;
                                info.Size = funcSize;
                                table.Functions[key] = info;
                            }
                            break;
                        }
                    }

                    if (table.Functions.Count == TargetKeys.Length)
                    {
                        break;
                    }
                }

                return table;
            }
            finally
            {
                if (rawPtr != null)
                {
                    rdataAcc.SafeMemoryMappedViewHandle.ReleasePointer();
                }
            }
        }

        private static unsafe ulong TryFindTextStartInModuleData(
            MemoryMappedFile mmf,
            PeSection dataSec,
            ulong pclnVa,
            uint lastEntryOff,
            ulong textSecVa,
            long fileLength)
        {
            if (dataSec == null || dataSec.RawSize < 0x100 || dataSec.RawOffset + dataSec.RawSize > fileLength)
            {
                return 0;
            }

            using (MemoryMappedViewAccessor acc = mmf.CreateViewAccessor(dataSec.RawOffset, dataSec.RawSize, MemoryMappedFileAccess.Read))
            {
                byte* rawPtr = null;
                acc.SafeMemoryMappedViewHandle.AcquirePointer(ref rawPtr);
                try
                {
                    byte* p = rawPtr + acc.PointerOffset;
                    long limit = dataSec.RawSize - 0x200;
                    for (long i = 0; i < limit; i += 8)
                    {
                        if (*(ulong*)(p + i) == pclnVa)
                        {
                            // Scan adjacent qword pairs (text, etext) where etext - text ~ lastEntryOff
                            for (int off = 8; off < 0x1E0; off += 8)
                            {
                                ulong q1 = *(ulong*)(p + i + off);
                                ulong q2 = *(ulong*)(p + i + off + 8);
                                if (q1 >= textSecVa && q1 < textSecVa + 0x200000 && q2 > q1)
                                {
                                    ulong diff = q2 - q1;
                                    long delta = (long)diff - (long)lastEntryOff;
                                    if (delta >= -0x10000 && delta <= 0x10000)
                                    {
                                        return q1;
                                    }
                                }
                            }
                        }
                    }
                }
                finally
                {
                    if (rawPtr != null)
                    {
                        acc.SafeMemoryMappedViewHandle.ReleasePointer();
                    }
                }
            }
            return 0;
        }
    }
}
