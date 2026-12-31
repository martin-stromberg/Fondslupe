"""Builds the OLE container structure regression probes for the BIFF guard.

The workbook bytes are copied from committed, already sanitized fixtures. The probe does not
introduce personal metadata: it contains only a root entry and the two synthetic Workbook stream
entries described in acceptance-schritt-6.3.md. Run from this directory with Python 3.
"""

import hashlib
import olefile
from struct import pack, unpack_from

FREE = 0xFFFFFFFF
END_OF_CHAIN = 0xFFFFFFFE
FAT_SECTOR = 0xFFFFFFFD
SECTOR_SIZE = 512
HEADER_SIZE = 512


def read_stream(path, name="Workbook"):
    with olefile.OleFileIO(path) as ole:
        return ole.openstream(name).read()


def directory_entry(name, entry_type, color, left, right, child, start_sector, stream_size):
    encoded = name.encode("utf-16le") + b"\0\0" if name else b""
    if len(encoded) > 64:
        raise ValueError("directory entry name too long")
    result = bytearray(128)
    result[: len(encoded)] = encoded
    result[64:66] = pack("<H", len(encoded))
    result[66] = entry_type
    result[67] = color
    result[68:72] = pack("<I", left)
    result[72:76] = pack("<I", right)
    result[76:80] = pack("<I", child)
    result[116:120] = pack("<I", start_sector)
    result[120:128] = pack("<Q", stream_size)
    return bytes(result)


def pad_sector(data):
    if len(data) % SECTOR_SIZE:
        data += bytes(SECTOR_SIZE - (len(data) % SECTOR_SIZE))
    if len(data) % SECTOR_SIZE:
        raise ValueError("sector padding failed")
    return data


def build_duplicate_workbook_probe(real_workbook, neutral_workbook, output):
    if len(real_workbook) % SECTOR_SIZE or len(neutral_workbook) % SECTOR_SIZE:
        raise ValueError("this probe intentionally uses exact sector-sized regular streams")

    real_sectors = len(real_workbook) // SECTOR_SIZE
    neutral_sectors = len(neutral_workbook) // SECTOR_SIZE
    directory_sector = real_sectors + neutral_sectors
    content_sector_count = directory_sector + 1
    fat_sector_count = 0
    while True:
        needed = -(-(content_sector_count + fat_sector_count) // (SECTOR_SIZE // 4))
        if needed == fat_sector_count:
            break
        fat_sector_count = needed

    total_sectors = content_sector_count + fat_sector_count
    first_fat_sector = content_sector_count
    if total_sectors > first_fat_sector + fat_sector_count:
        raise ValueError("internal FAT layout error")

    fat = [FREE] * (fat_sector_count * (SECTOR_SIZE // 4))
    for chain_start, sector_count in ((0, real_sectors), (real_sectors, neutral_sectors)):
        for index in range(sector_count):
            sector = chain_start + index
            fat[sector] = chain_start + index + 1 if index + 1 < sector_count else END_OF_CHAIN
    fat[directory_sector] = END_OF_CHAIN
    for index in range(fat_sector_count):
        fat[first_fat_sector + index] = FAT_SECTOR

    header = bytearray(HEADER_SIZE)
    header[0:8] = bytes.fromhex("d0cf11e0a1b11ae1")
    header[24:26] = pack("<H", 0x003E)  # minor version
    header[26:28] = pack("<H", 0x0003)  # major version: 512-byte sectors
    header[28:30] = pack("<H", 0xFFFE)  # little endian
    header[30:32] = pack("<H", 9)
    header[32:34] = pack("<H", 6)
    header[44:48] = pack("<I", fat_sector_count)
    header[48:52] = pack("<I", directory_sector)
    header[56:60] = pack("<I", 4096)
    header[60:64] = pack("<I", END_OF_CHAIN)
    header[64:68] = pack("<I", 0)
    header[68:72] = pack("<I", END_OF_CHAIN)
    header[72:76] = pack("<I", 0)
    for index in range(109):
        value = first_fat_sector + index if index < fat_sector_count else FREE
        header[76 + index * 4 : 80 + index * 4] = pack("<I", value)

    entries = [
        directory_entry("Root Entry", 5, 1, FREE, FREE, 1, END_OF_CHAIN, 0),
        # The tree-reachable real workbook is first in linear directory order. ExcelDataReader
        # 3.9 selects this entry; xlrd also reaches it through the root child SID.
        directory_entry("Workbook", 2, 1, FREE, FREE, FREE, 0, len(real_workbook)),
        # Same accepted name, but orphaned from the directory tree. A linear last-match scan
        # incorrectly ends on this neutral stream instead of the reader's real workbook bytes.
        directory_entry("Workbook", 2, 1, FREE, FREE, FREE, real_sectors, len(neutral_workbook)),
        bytes(128),
    ]

    fat_bytes = b"".join(pack("<I", value) for value in fat)
    image = bytes(header) + real_workbook + neutral_workbook + b"".join(entries) + fat_bytes
    expected = HEADER_SIZE + total_sectors * SECTOR_SIZE
    if len(image) != expected:
        raise ValueError((len(image), expected))
    with open(output, "wb") as target:
        target.write(image)


def build_single_workbook_probe(workbook, logical_size, output):
    """Builds the minimal one-stream compound container used by the offset-framing probe."""
    if len(workbook) % SECTOR_SIZE or logical_size > len(workbook):
        raise ValueError("the workbook bytes must be sector-padded and at least the logical size")

    workbook_sectors = len(workbook) // SECTOR_SIZE
    directory_sector = workbook_sectors
    content_sector_count = directory_sector + 1
    fat_sector_count = 0
    while True:
        needed = -(-(content_sector_count + fat_sector_count) // (SECTOR_SIZE // 4))
        if needed == fat_sector_count:
            break
        fat_sector_count = needed

    first_fat_sector = content_sector_count
    fat = [FREE] * (fat_sector_count * (SECTOR_SIZE // 4))
    for index in range(workbook_sectors):
        fat[index] = index + 1 if index + 1 < workbook_sectors else END_OF_CHAIN
    fat[directory_sector] = END_OF_CHAIN
    for index in range(fat_sector_count):
        fat[first_fat_sector + index] = FAT_SECTOR

    header = bytearray(HEADER_SIZE)
    header[0:8] = bytes.fromhex("d0cf11e0a1b11ae1")
    header[24:26] = pack("<H", 0x003E)
    header[26:28] = pack("<H", 0x0003)
    header[28:30] = pack("<H", 0xFFFE)
    header[30:32] = pack("<H", 9)
    header[32:34] = pack("<H", 6)
    header[44:48] = pack("<I", fat_sector_count)
    header[48:52] = pack("<I", directory_sector)
    header[56:60] = pack("<I", 4096)
    header[60:64] = pack("<I", END_OF_CHAIN)
    header[64:68] = pack("<I", 0)
    header[68:72] = pack("<I", END_OF_CHAIN)
    header[72:76] = pack("<I", 0)
    for index in range(109):
        value = first_fat_sector + index if index < fat_sector_count else FREE
        header[76 + index * 4 : 80 + index * 4] = pack("<I", value)

    entries = [
        directory_entry("Root Entry", 5, 1, FREE, FREE, 1, END_OF_CHAIN, 0),
        directory_entry("Workbook", 2, 1, FREE, FREE, FREE, 0, logical_size),
        bytes(128),
        bytes(128),
    ]
    image = bytes(header) + workbook + b"".join(entries) + b"".join(pack("<I", value) for value in fat)
    expected = HEADER_SIZE + (content_sector_count + fat_sector_count) * SECTOR_SIZE
    if len(image) != expected:
        raise ValueError((len(image), expected))
    with open(output, "wb") as target:
        target.write(image)


def build_biff_offset_formula_probe(source_workbook, output):
    """Recreates the final verifier's byte-exact four-byte BOUNDSHEET desynchronization probe."""
    insert_at = 56755
    boundsheet_record = 975
    fake_length = 1000
    mutated = bytearray(source_workbook[:insert_at] + pack("<HH", 0x0000, fake_length) + source_workbook[insert_at:])
    old_offset = unpack_from("<I", mutated, boundsheet_record + 4)[0]
    if old_offset != insert_at:
        raise ValueError((old_offset, insert_at))
    mutated[boundsheet_record + 4 : boundsheet_record + 8] = pack("<I", old_offset + 4)
    logical_size = len(mutated)
    mutated.extend(bytes((-logical_size) % SECTOR_SIZE))
    build_single_workbook_probe(bytes(mutated), logical_size, output)


def main():
    real = read_stream("hsbc-mutated-formula-cached-isin.xls")
    neutral = read_stream("hsbc-mutated-formula-cached-isin.xls")[:4096]
    build_duplicate_workbook_probe(real, neutral, "hsbc-ole-duplicate-workbook-formula-probe.xls")
    print("wrote hsbc-ole-duplicate-workbook-formula-probe.xls")

    build_biff_offset_formula_probe(real, "hsbc-biff-offset-formula-bypass-probe.xls")
    digest = hashlib.sha256(open("hsbc-biff-offset-formula-bypass-probe.xls", "rb").read()).hexdigest()
    expected = "b0cc37089f510ecc2e54e12353cb7f3afc942e165f0bc4aceade07358f74c756"
    if digest != expected:
        raise ValueError(f"offset probe hash mismatch: {digest}")
    print("wrote hsbc-biff-offset-formula-bypass-probe.xls")


if __name__ == "__main__":
    main()
