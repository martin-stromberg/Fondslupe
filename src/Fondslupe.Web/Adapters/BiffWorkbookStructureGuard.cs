using System.Buffers.Binary;
using System.Text;

namespace Fondslupe.Web.Adapters;

/// <summary>
/// Structural guard for BIFF workbooks (.xls) beneath the cell-value layer. ExcelDataReader
/// deliberately resolves formula cells to their cached values — a formula with a cached result
/// is indistinguishable from a directly typed value at the reader API, and an uncached formula
/// degrades to the same null/empty shape as a legitimately empty cell. The verified HSBC export
/// is machine-generated and contains no formula records at all, so any FORMULA record anywhere
/// in the workbook stream is structural corruption evidence and fails closed. The guard extracts
/// the Workbook stream from the OLE compound container with a minimal, allocation-bounded reader
/// and walks the length-prefixed BIFF record chain — the same chain ExcelDataReader parses, so a
/// derailed chain can never yield a successful import (the reader fails on it first).
/// </summary>
internal static class BiffWorkbookStructureGuard
{
    // BIFF record opcodes for formula cells: FORMULA (BIFF8/5/2), FORMULA_V3, FORMULA_V4.
    private const ushort FormulaRecord = 0x0006;
    private const ushort FormulaRecordV3 = 0x0206;
    private const ushort FormulaRecordV4 = 0x0406;

    private static readonly byte[] OleCompoundMagic = { 0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1 };

    /// <summary>
    /// Extracts the one unambiguous Workbook stream and throws a controlled
    /// <see cref="AdapterException"/> when the container is malformed or the stream carries any
    /// formula cell record. The returned raw BIFF bytes are the only bytes passed to the value
    /// reader, so the tolerant downstream OLE implementation is not part of the importing path.
    /// </summary>
    public static byte[] ExtractValidatedWorkbookStream(byte[] oleCompoundDocument)
    {
        var workbookStream = OleCompoundDocumentReader.ReadStream(oleCompoundDocument, "Workbook", "Book");
        if (workbookStream.Length >= OleCompoundMagic.Length
            && workbookStream.AsSpan(0, OleCompoundMagic.Length).SequenceEqual(OleCompoundMagic))
        {
            // CreateBinaryReader auto-detects compound input. A nested OLE container inside the
            // extracted stream must never re-enter that tolerant parser: valid Workbook streams
            // start with a BIFF BOF record, so an OLE signature here is structural corruption.
            throw new AdapterException(
                "invalid-format",
                "The HSBC workbook stream starts with a nested OLE compound document instead of a raw BIFF workbook header.");
        }

        if (ContainsFormulaRecord(workbookStream))
        {
            throw new AdapterException(
                "invalid-format",
                "The HSBC workbook contains formula cells; the verified export delivers plain values only, so formulas are treated as corruption instead of trusting or dropping their cached results.");
        }

        return workbookStream;
    }

    /// <summary>
    /// Walks the length-prefixed BIFF record chain. Returns true on the first formula record.
    /// A corrupted chain simply ends the walk — ExcelDataReader parses the same chain and fails
    /// controlled on it, so no importing path exists for a chain this scan cannot follow.
    /// </summary>
    private static bool ContainsFormulaRecord(byte[] stream)
    {
        var position = 0;
        while (position + 4 <= stream.Length)
        {
            var opcode = BinaryPrimitives.ReadUInt16LittleEndian(stream.AsSpan(position, 2));
            var length = BinaryPrimitives.ReadUInt16LittleEndian(stream.AsSpan(position + 2, 2));
            if (opcode is FormulaRecord or FormulaRecordV3 or FormulaRecordV4)
            {
                return true;
            }

            position += 4 + length;
        }

        return false;
    }
}

/// <summary>
/// Minimal, strictly bounded reader for the unambiguous OLE compound-document subset accepted
/// for this single-purpose extraction: regular FAT chains, the mini stream/mini-FAT for small
/// streams, version-4 sector sizes and exact DIFAT chains. It is deliberately stricter than a
/// general OLE reader. Duplicate or non-stream workbook objects, unexpected root layouts and
/// inexact allocation chains are ambiguous container corruption and fail closed; no
/// directory-tree or orphan semantics are guessed.
/// </summary>
internal static class OleCompoundDocumentReader
{
    private const uint FreeSector = 0xFFFFFFFF;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const int HeaderSize = 512;
    private const int DirectoryEntrySize = 128;
    private const long MaxStreamBytes = 64L * 1024 * 1024;

    // Hard allocation cap for the decoded FAT: one million entries occupy four MiB and suffice
    // for compound documents far beyond the gateway's 32-MiB input ceiling. More importantly,
    // the count is validated against the sectors physically present before any allocation below.
    private const int MaxFatEntries = 1_048_576;

    public static byte[] ReadStream(byte[] document, params string[] acceptedNames)
    {
        if (document.Length < HeaderSize)
        {
            throw Invalid("The OLE document is shorter than its header.");
        }

        var sectorShift = ReadUInt16(document, 30);
        var miniSectorShift = ReadUInt16(document, 32);
        if (sectorShift is < 9 or > 12 || miniSectorShift != 6)
        {
            throw Invalid("The OLE document declares unsupported sector sizes.");
        }

        var sectorSize = 1 << sectorShift;
        var miniSectorSize = 1 << miniSectorShift;
        if ((document.Length - HeaderSize) % sectorSize != 0)
        {
            throw Invalid("The OLE document length does not end on its declared sector boundary.");
        }

        var physicalSectorCount = (document.Length - HeaderSize) / sectorSize;
        if (physicalSectorCount == 0)
        {
            throw Invalid("The OLE document contains no sector payload.");
        }

        var fatSectorCount = ReadUInt32(document, 44);
        var firstDirectorySector = ReadUInt32(document, 48);
        var miniStreamCutoff = ReadUInt32(document, 56);
        var firstMiniFatSector = ReadUInt32(document, 60);
        var miniFatSectorCount = ReadUInt32(document, 64);
        var firstDifatSector = ReadUInt32(document, 68);
        var difatSectorCount = ReadUInt32(document, 72);

        var fat = BuildFat(document, sectorSize, physicalSectorCount, fatSectorCount, firstDifatSector, difatSectorCount);
        var directoryBytes = ReadChain(document, fat, sectorSize, firstDirectorySector, null);

        // ExcelDataReader uses the first directory slot as RootEntry regardless of its object
        // type. A valid compound document also requires the single root there, so do not search
        // for a later type-5 entry: that would create another small-stream selection ambiguity.
        if (directoryBytes.Length < DirectoryEntrySize || directoryBytes[66] != 5)
        {
            throw Invalid("The OLE directory does not start with its single root entry.");
        }

        byte[]? miniStream = null;
        var rootStartSector = ReadUInt32(directoryBytes, 116);
        var rootStreamSize = ReadUInt32(directoryBytes, 120);
        if (rootStartSector != EndOfChain && rootStreamSize > 0)
        {
            miniStream = ReadChain(document, fat, sectorSize, rootStartSector, rootStreamSize);
        }

        // The mini-FAT is container structure even when the selected workbook is a regular
        // stream. Validate that chain eagerly as well; otherwise a cyclic or length-mismatched
        // mini-FAT could remain hidden in an otherwise importable malformed container.
        uint[]? miniFat = null;
        if (firstMiniFatSector != EndOfChain || miniFatSectorCount > 0)
        {
            miniFat = BuildMiniFat(document, fat, sectorSize, firstMiniFatSector, miniFatSectorCount);
        }

        byte[]? result = null;
        var acceptedStreamCount = 0;
        for (var offset = 0; offset + DirectoryEntrySize <= directoryBytes.Length; offset += DirectoryEntrySize)
        {
            var nameLength = ReadUInt16(directoryBytes, offset + 64);
            var entryType = directoryBytes[offset + 66];
            var startSector = ReadUInt32(directoryBytes, offset + 116);
            var streamSize = ReadUInt32(directoryBytes, offset + 120);

            if (offset > 0 && entryType == 5)
            {
                throw Invalid("The OLE directory contains more than one root entry.");
            }

            if (nameLength < 2)
            {
                continue;
            }

            if (nameLength is > 64
                || (nameLength & 1) != 0
                || directoryBytes[offset + nameLength - 2] != 0
                || directoryBytes[offset + nameLength - 1] != 0)
            {
                throw Invalid("The OLE directory contains a malformed stream name.");
            }

            var name = Encoding.Unicode.GetString(directoryBytes, offset, nameLength - 2).TrimEnd('\0');
            if (!acceptedNames.Any(accepted => string.Equals(name, accepted, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            // ExcelDataReader 3.9 resolves the first linearly enumerated matching entry without
            // checking the object type. Every accepted-name collision or non-stream object is
            // therefore a reader/guard selection ambiguity, not a benign container variant.
            acceptedStreamCount++;
            if (acceptedStreamCount > 1)
            {
                throw Invalid("The OLE directory contains duplicate workbook stream entries.");
            }

            if (entryType != 2)
            {
                throw Invalid("The OLE workbook entry is not a stream object.");
            }

            if (streamSize > MaxStreamBytes)
            {
                throw Invalid("The OLE stream exceeds the bounded read size.");
            }

            if (streamSize >= miniStreamCutoff)
            {
                result = ReadChain(document, fat, sectorSize, startSector, streamSize);
            }
            else
            {
                if (miniStream is null)
                {
                    throw Invalid("The OLE document keeps the workbook in a small-stream container that is missing or unreadable.");
                }

                if (miniFat is null)
                {
                    miniFat = BuildMiniFat(document, fat, sectorSize, firstMiniFatSector, miniFatSectorCount);
                }

                result = ReadMiniChain(miniStream, miniFat, miniSectorSize, startSector, streamSize);
            }
        }

        if (result is null)
        {
            throw Invalid("The OLE document does not contain the expected workbook stream.");
        }

        return result;
    }

    private static uint[] BuildFat(
        byte[] document,
        int sectorSize,
        int physicalSectorCount,
        uint fatSectorCount,
        uint firstDifatSector,
        uint difatSectorCount)
    {
        var entriesPerSector = sectorSize / 4;
        if (fatSectorCount == 0 || fatSectorCount > physicalSectorCount)
        {
            throw Invalid("The OLE file allocation table declares more sectors than the file physically contains.");
        }

        if (fatSectorCount > (uint)(MaxFatEntries / entriesPerSector))
        {
            throw Invalid("The OLE file allocation table exceeds the bounded allocation size.");
        }

        // DIFAT sectors are unique physical sectors. Duplicating a sector number does not create
        // more file data; it only multiplies parser allocations. Counts are therefore exact and
        // duplicates fail closed instead of being treated as an expandable hint.
        var requiredDifatSectorCount = fatSectorCount <= 109
            ? 0
            : (int)((fatSectorCount - 109 + entriesPerSector - 2) / (entriesPerSector - 1));
        if (difatSectorCount != requiredDifatSectorCount
            || (requiredDifatSectorCount == 0 && firstDifatSector != EndOfChain))
        {
            throw Invalid("The OLE DIFAT chain length does not match the declared FAT size.");
        }

        var fatSectors = new List<uint>((int)fatSectorCount);
        var seenFatSectors = new HashSet<uint>();
        var seenDifatSectors = new HashSet<uint>();

        void AddFatSector(uint sector)
        {
            if (sector >= physicalSectorCount || !seenFatSectors.Add(sector))
            {
                throw Invalid("The OLE DIFAT references a missing or duplicate FAT sector.");
            }

            fatSectors.Add(sector);
        }

        for (var index = 0; index < 109; index++)
        {
            var sector = ReadUInt32(document, 76 + (index * 4));
            if (fatSectors.Count < fatSectorCount)
            {
                if (sector == FreeSector)
                {
                    throw Invalid("The OLE header DIFAT ends before the declared FAT size.");
                }

                AddFatSector(sector);
            }
            else if (sector != FreeSector)
            {
                throw Invalid("The OLE header DIFAT carries entries beyond the declared FAT size.");
            }
        }

        var nextDifat = firstDifatSector;
        for (var difatIndex = 0; difatIndex < requiredDifatSectorCount; difatIndex++)
        {
            if (nextDifat is EndOfChain or FreeSector || nextDifat >= physicalSectorCount || !seenDifatSectors.Add(nextDifat))
            {
                throw Invalid("The OLE DIFAT chain is broken, cyclic or outside the file.");
            }

            var sectorBytes = ReadSector(document, sectorSize, nextDifat);
            for (var index = 0; index < entriesPerSector - 1; index++)
            {
                var sector = ReadUInt32(sectorBytes, index * 4);
                if (fatSectors.Count < fatSectorCount)
                {
                    if (sector == FreeSector)
                    {
                        throw Invalid("The OLE chained DIFAT ends before the declared FAT size.");
                    }

                    AddFatSector(sector);
                }
                else if (sector != FreeSector)
                {
                    throw Invalid("The OLE chained DIFAT carries entries beyond the declared FAT size.");
                }
            }

            nextDifat = ReadUInt32(sectorBytes, (entriesPerSector - 1) * 4);
        }

        if (requiredDifatSectorCount > 0 && nextDifat != EndOfChain)
        {
            throw Invalid("The OLE DIFAT chain continues beyond its declared length.");
        }

        if (fatSectors.Count != fatSectorCount || seenFatSectors.Overlaps(seenDifatSectors))
        {
            throw Invalid("The OLE allocation tables are incomplete or overlap.");
        }

        var fatEntryCount = checked((int)fatSectorCount * entriesPerSector);
        if (fatEntryCount > MaxFatEntries)
        {
            throw Invalid("The OLE file allocation table exceeds the bounded entry count.");
        }

        var fatEntries = new uint[fatEntryCount];
        var writeIndex = 0;
        foreach (var fatSector in fatSectors)
        {
            var sectorBytes = ReadSector(document, sectorSize, fatSector);
            for (var index = 0; index < entriesPerSector; index++)
            {
                fatEntries[writeIndex++] = ReadUInt32(sectorBytes, index * 4);
            }
        }

        return fatEntries;
    }

    private static uint[] BuildMiniFat(byte[] document, uint[] fat, int sectorSize, uint firstMiniFatSector, uint miniFatSectorCount)
    {
        if (firstMiniFatSector is EndOfChain or FreeSector || miniFatSectorCount == 0)
        {
            throw Invalid("The OLE document keeps small streams but carries no mini allocation table.");
        }

        if (miniFatSectorCount > int.MaxValue / 4)
        {
            throw Invalid("The OLE mini allocation table is implausibly large.");
        }

        var chainBytes = ReadChain(document, fat, sectorSize, firstMiniFatSector, null);
        if (chainBytes.Length != miniFatSectorCount * sectorSize)
        {
            throw Invalid("The OLE mini allocation table length does not match its declaration.");
        }

        var entries = new uint[chainBytes.Length / 4];
        for (var index = 0; index < entries.Length; index++)
        {
            entries[index] = ReadUInt32(chainBytes, index * 4);
        }

        return entries;
    }

    private static byte[] ReadChain(byte[] document, uint[] fat, int sectorSize, uint startSector, long? exactSize)
    {
        if (exactSize == 0)
        {
            if (startSector != EndOfChain)
            {
                throw Invalid("The OLE empty stream declares a sector chain.");
            }

            return Array.Empty<byte>();
        }

        if (startSector == EndOfChain)
        {
            if (exactSize is > 0)
            {
                throw Invalid("The OLE stream chain ends before its declared length.");
            }

            return Array.Empty<byte>();
        }

        if (startSector == FreeSector)
        {
            throw Invalid("The OLE sector chain starts at an unallocated sector.");
        }

        using var output = new MemoryStream();
        var sector = startSector;
        var visitedSectors = new HashSet<uint>();
        while (sector != EndOfChain)
        {
            if (sector == FreeSector || sector >= fat.Length || !visitedSectors.Add(sector))
            {
                throw Invalid("The OLE sector chain is broken or cyclic.");
            }

            var sectorBytes = ReadSector(document, sectorSize, sector);
            output.Write(sectorBytes, 0, sectorBytes.Length);
            var nextSector = fat[sector];
            if (exactSize is not null && output.Length >= exactSize.Value)
            {
                if (nextSector != EndOfChain)
                {
                    throw Invalid("The OLE stream chain continues beyond its declared length.");
                }

                break;
            }

            sector = nextSector;
        }

        var bytes = output.ToArray();
        if (exactSize is not null)
        {
            if (bytes.Length < exactSize.Value)
            {
                throw Invalid("The OLE stream chain ends before its declared length.");
            }

            Array.Resize(ref bytes, (int)exactSize.Value);
        }

        return bytes;
    }

    private static byte[] ReadMiniChain(byte[] miniStream, uint[] miniFat, int miniSectorSize, uint startSector, long exactSize)
    {
        if (exactSize == 0)
        {
            if (startSector != EndOfChain)
            {
                throw Invalid("The OLE empty stream declares a mini sector chain.");
            }

            return Array.Empty<byte>();
        }

        if (startSector == EndOfChain)
        {
            throw Invalid("The OLE mini stream chain ends before its declared length.");
        }

        if (startSector == FreeSector)
        {
            throw Invalid("The OLE mini sector chain starts at an unallocated sector.");
        }

        using var output = new MemoryStream();
        var sector = startSector;
        var visitedSectors = new HashSet<uint>();
        while (sector != EndOfChain && output.Length < exactSize)
        {
            if (sector == FreeSector || sector >= miniFat.Length || !visitedSectors.Add(sector))
            {
                throw Invalid("The OLE mini sector chain is broken or cyclic.");
            }

            var offset = (long)sector * miniSectorSize;
            if (offset + miniSectorSize > miniStream.Length)
            {
                throw Invalid("The OLE mini stream is truncated.");
            }

            output.Write(miniStream, (int)offset, miniSectorSize);
            var nextSector = miniFat[sector];
            if (output.Length >= exactSize && nextSector != EndOfChain)
            {
                throw Invalid("The OLE mini stream chain continues beyond its declared length.");
            }

            sector = nextSector;
        }

        var bytes = output.ToArray();
        if (bytes.Length < exactSize)
        {
            throw Invalid("The OLE mini stream chain ends before its declared length.");
        }

        Array.Resize(ref bytes, (int)exactSize);
        return bytes;
    }

    private static byte[] ReadSector(byte[] document, int sectorSize, uint sector)
    {
        var offset = HeaderSize + ((long)sector * sectorSize);
        if (offset < 0 || offset + sectorSize > document.Length)
        {
            throw Invalid("The OLE document is truncated inside its sector space.");
        }

        return document.AsSpan((int)offset, sectorSize).ToArray();
    }

    private static ushort ReadUInt16(byte[] bytes, int offset)
        => offset + 2 <= bytes.Length
            ? BinaryPrimitives.ReadUInt16LittleEndian(bytes.AsSpan(offset, 2))
            : throw Invalid("The OLE document is truncated.");

    private static uint ReadUInt32(byte[] bytes, int offset)
        => offset + 4 <= bytes.Length
            ? BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(offset, 4))
            : throw Invalid("The OLE document is truncated.");

    private static AdapterException Invalid(string message)
        => new("invalid-format", $"The HSBC workbook could not be read as an OLE compound document: {message}");
}
