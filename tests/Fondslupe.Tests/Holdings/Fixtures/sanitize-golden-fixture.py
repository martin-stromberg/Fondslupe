"""Deterministic, length-preserving privacy patch of the golden HSBC fixture.

The byte-identical HSBC capture (original SHA-256 verified below) carries personal metadata
that is unnecessary for the fixture's function: an individual corporate e-mail address in the
BIFF WriteAccess record of the Workbook stream and the same natural person's name twice in the
OLE SummaryInformation stream (document properties author / last-saved-by). The patch replaces
exactly these three byte ranges with spaces of identical length — the byte count, the OLE/BIFF
structure, every cell value and every other byte stay untouched.

Two-stage provenance: a later verifier re-downloads the original document from the documented
HSBC source URL, verifies the original hash, applies this deterministic patch and must arrive
at the sanitized hash of the committed fixture. The patch positions are absolute file offsets
and are only meaningful for the byte-identical original — the original-hash precondition
enforces exactly that input. The personal byte contents themselves are deliberately NOT part of
this script; positions and lengths suffice because the input is hash-pinned.

Usage: python sanitize-golden-fixture.py
(offline, stdlib-only; idempotent verification by hash preconditions)
"""

import hashlib
import sys

FIXTURE = "hsbc-ie00b4x9l533-holdings-2026-12-31.xls"

ORIGINAL_SHA256 = "50284e06bd64a9ed14724360a248b37cd598a285786cf608b0eee1bb78cc79dc"
SANITIZED_SHA256 = "036d526b1f73925b72628a97182151f247bda688e33307feabb7805ac6b9a012"

# (offset, length) pairs of the three personal byte ranges, replaced by spaces:
#   0x22b/20   — BIFF WriteAccess record user field inside the Workbook stream (e-mail, space-padded field)
#   0x38c80/9  — OLE SummaryInformation property PID 4 (author)
#   0x38c94/9  — OLE SummaryInformation property PID 8 (last saved by)
PATCHES = ((0x22B, 20), (0x38C80, 9), (0x38C94, 9))


def main():
    original = open(FIXTURE, "rb").read()
    digest = hashlib.sha256(original).hexdigest()
    if digest == SANITIZED_SHA256:
        print("fixture already sanitized; nothing to do")
        return 0
    if digest != ORIGINAL_SHA256:
        print(f"error: input hash {digest} matches neither the pinned original nor the sanitized state")
        return 1

    patched = bytearray(original)
    for offset, length in PATCHES:
        patched[offset:offset + length] = b" " * length

    result = hashlib.sha256(bytes(patched)).hexdigest()
    if result != SANITIZED_SHA256:
        print(f"error: patched hash {result} differs from the expected sanitized hash {SANITIZED_SHA256}")
        return 1

    if len(patched) != len(original):
        print("error: patch changed the byte count; the patch must be length-preserving")
        return 1

    with open(FIXTURE, "wb") as target:
        target.write(bytes(patched))
    print(f"fixture sanitized in place: {len(patched)} bytes, sha256 {result}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
