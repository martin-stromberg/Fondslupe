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

    /// <summary>
    /// Throws a controlled <see cref="AdapterException"/> when the OLE compound document's
    /// Workbook stream carries any formula cell record.
    /// </summary>
    public static void ThrowIfWorkbookContainsFormulas(byte[] oleCompoundDocument)
    {
        var workbookStream = OleCompoundDocumentReader.ReadStream(oleCompoundDocument, "Workbook", "Book");
        if (ContainsFormulaRecord(workbookStream))
        {
            throw new AdapterException(
                "invalid-format",
                "The HSBC workbook contains formula cells; the verified export delivers plain values only, so formulas are treated as corruption instead of trusting or dropping their cached results.");
        }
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
/// Minimal, strictly bounded reader for OLE compound documents (CFB), sufficient to extract a
/// single named stream. Implements the full sector mechanics — regular FAT chains, the mini
/// stream/mini-FAT for small streams, version-4 sector sizes and DIFAT chains — so any document
/// ExcelDataReader can open is read here as well. Every structural inconsistency throws the same
/// controlled invalid-format error the ExcelDataReader parse would produce; nothing is guessed.
/// </summary>
internal static class OleCompoundDocumentReader
{
    private const uint FreeSector = 0xFFFFFFFF;
    private const uint EndOfChain = 0xFFFFFFFE;
    private const int HeaderSize = 512;
    private const int DirectoryEntrySize = 128;
    private const long MaxStreamBytes = 64L * 1024 * 1024;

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
        var fatSectorCount = ReadUInt32(document, 44);
        var firstDirectorySector = ReadUInt32(document, 48);
        var miniStreamCutoff = ReadUInt32(document, 56);
        var firstMiniFatSector = ReadUInt32(document, 60);
        var miniFatSectorCount = ReadUInt32(document, 64);
        var firstDifatSector = ReadUInt32(document, 68);
        var difatSectorCount = ReadUInt32(document, 72);

        var fat = BuildFat(document, sectorSize, fatSectorCount, firstDifatSector, difatSectorCount);
        var directoryBytes = ReadChain(document, fat, sectorSize, firstDirectorySector, null);

        // The root entry holds the mini stream container for small streams. Directory order is
        // not guaranteed, so the root is resolved in a first pass before any stream is read —
        // reading a mini-stream sector number through the regular FAT would silently yield
        // wrong bytes.
        byte[]? miniStream = null;
        for (var offset = 0; offset + DirectoryEntrySize <= directoryBytes.Length; offset += DirectoryEntrySize)
        {
            if (directoryBytes[offset + 66] == 5)
            {
                var rootStartSector = ReadUInt32(directoryBytes, offset + 116);
                var rootStreamSize = ReadUInt32(directoryBytes, offset + 120);
                if (rootStartSector != EndOfChain && rootStreamSize > 0)
                {
                    miniStream = ReadChain(document, fat, sectorSize, rootStartSector, rootStreamSize);
                }

                break;
            }
        }

        uint[]? miniFat = null;
        byte[]? result = null;
        for (var offset = 0; offset + DirectoryEntrySize <= directoryBytes.Length; offset += DirectoryEntrySize)
        {
            var nameLength = ReadUInt16(directoryBytes, offset + 64);
            var entryType = directoryBytes[offset + 66];
            var startSector = ReadUInt32(directoryBytes, offset + 116);
            var streamSize = ReadUInt32(directoryBytes, offset + 120);

            if (entryType != 2 || nameLength < 2)
            {
                continue;
            }

            var name = Encoding.Unicode.GetString(directoryBytes, offset, Math.Min(nameLength - 2, 64)).TrimEnd('\0');
            if (!acceptedNames.Any(accepted => string.Equals(name, accepted, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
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

    private static uint[] BuildFat(byte[] document, int sectorSize, uint fatSectorCount, uint firstDifatSector, uint difatSectorCount)
    {
        var entriesPerSector = sectorSize / 4;
        var difatEntries = new List<uint>();
        for (var index = 0; index < 109; index++)
        {
            var sector = ReadUInt32(document, 76 + (index * 4));
            if (sector != FreeSector)
            {
                difatEntries.Add(sector);
            }
        }

        // Very large documents chain additional DIFAT sectors; each carries entries plus the
        // link to the next DIFAT sector in its final slot.
        var nextDifat = firstDifatSector;
        var guard = 0;
        while (nextDifat != EndOfChain && nextDifat != FreeSector && difatSectorCount > 0 && guard++ < 1024)
        {
            var sectorBytes = ReadSector(document, sectorSize, nextDifat);
            for (var index = 0; index < entriesPerSector - 1; index++)
            {
                var sector = ReadUInt32(sectorBytes, index * 4);
                if (sector != FreeSector)
                {
                    difatEntries.Add(sector);
                }
            }

            nextDifat = ReadUInt32(sectorBytes, (entriesPerSector - 1) * 4);
        }

        var fatEntries = new List<uint>();
        foreach (var fatSector in difatEntries.Take((int)Math.Min(fatSectorCount, difatEntries.Count)))
        {
            var sectorBytes = ReadSector(document, sectorSize, fatSector);
            for (var index = 0; index < entriesPerSector; index++)
            {
                fatEntries.Add(ReadUInt32(sectorBytes, index * 4));
            }
        }

        if (fatEntries.Count == 0)
        {
            throw Invalid("The OLE document carries no file allocation table.");
        }

        return fatEntries.ToArray();
    }

    private static uint[] BuildMiniFat(byte[] document, uint[] fat, int sectorSize, uint firstMiniFatSector, uint miniFatSectorCount)
    {
        if (firstMiniFatSector is EndOfChain or FreeSector || miniFatSectorCount == 0)
        {
            throw Invalid("The OLE document keeps small streams but carries no mini allocation table.");
        }

        var chainBytes = ReadChain(document, fat, sectorSize, firstMiniFatSector, null);
        var entries = new uint[chainBytes.Length / 4];
        for (var index = 0; index < entries.Length; index++)
        {
            entries[index] = ReadUInt32(chainBytes, index * 4);
        }

        return entries;
    }

    private static byte[] ReadChain(byte[] document, uint[] fat, int sectorSize, uint startSector, long? exactSize)
    {
        if (startSector is EndOfChain or FreeSector)
        {
            return Array.Empty<byte>();
        }

        using var output = new MemoryStream();
        var sector = startSector;
        var visited = 0;
        while (sector != EndOfChain)
        {
            if (sector == FreeSector || sector >= fat.Length || ++visited > fat.Length)
            {
                throw Invalid("The OLE sector chain is broken or cyclic.");
            }

            var sectorBytes = ReadSector(document, sectorSize, sector);
            output.Write(sectorBytes, 0, sectorBytes.Length);
            if (exactSize is not null && output.Length >= exactSize.Value + sectorSize)
            {
                break;
            }

            sector = fat[sector];
        }

        var bytes = output.ToArray();
        if (exactSize is not null && exactSize.Value <= bytes.Length)
        {
            Array.Resize(ref bytes, (int)exactSize.Value);
        }

        return bytes;
    }

    private static byte[] ReadMiniChain(byte[] miniStream, uint[] miniFat, int miniSectorSize, uint startSector, long exactSize)
    {
        using var output = new MemoryStream();
        var sector = startSector;
        var visited = 0;
        while (sector != EndOfChain && output.Length < exactSize)
        {
            if (sector == FreeSector || sector >= miniFat.Length || ++visited > miniFat.Length)
            {
                throw Invalid("The OLE mini sector chain is broken or cyclic.");
            }

            var offset = (long)sector * miniSectorSize;
            if (offset + miniSectorSize > miniStream.Length)
            {
                throw Invalid("The OLE mini stream is truncated.");
            }

            output.Write(miniStream, (int)offset, miniSectorSize);
            sector = miniFat[sector];
        }

        var bytes = output.ToArray();
        if (exactSize <= bytes.Length)
        {
            Array.Resize(ref bytes, (int)exactSize);
        }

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
