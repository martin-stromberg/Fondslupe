"""Generates the mutated HSBC test fixtures mechanically from the golden fixture.

Every output copies all cell values 1:1 (type-preserving) and applies exactly one declared
mutation per file. No values are invented beyond the declared corruption. Run with Python 3,
requires xlrd and xlwt (both pure-python, offline). Usage:

    python generate-mutated-fixtures.py

The mutation inventory is documented in hsbc-mutated-fixtures.provenance.json.
"""

import xlrd
import xlwt
from struct import pack

SOURCE = "hsbc-ie00b4x9l533-holdings-2026-12-31.xls"
DATE_STYLE = xlwt.easyxf(num_format_str="yyyy-mm-dd")

# Zero-based cell coordinates: row 2/col 1 = reference date, row 6 = header,
# row 7 = first data row (Apple). Columns: A ISIN, B CUSIP, C SecurityName,
# D NumberOfShare, E MarketValue, F Country, G LocalCurrencyCode, H Weighting.
MUTATIONS = {
    "hsbc-mutated-changed-columns.xls": ("text", 6, 7, "Weightings"),
    "hsbc-mutated-missing-date.xls": ("blank", 2, 1, None),
    "hsbc-mutated-empty-table.xls": ("drop-data-rows", None, None, None),
    "hsbc-mutated-numeric-isin.xls": ("number", 7, 0, 378331005.0),
    "hsbc-mutated-bad-luhn-isin.xls": ("text", 7, 0, "US0378331006"),
    "hsbc-mutated-lowercase-isin.xls": ("text", 7, 0, "us0378331005"),
    "hsbc-mutated-numeric-name.xls": ("number", 7, 2, 420.0),
    "hsbc-mutated-numeric-currency.xls": ("number", 7, 6, 840.0),
    "hsbc-mutated-numeric-country.xls": ("number", 7, 5, 1.0),
    "hsbc-mutated-empty-name.xls": ("blank", 7, 2, None),
    "hsbc-mutated-empty-currency.xls": ("blank", 7, 6, None),
    "hsbc-mutated-text-date.xls": ("text", 2, 1, "2026-12-09"),
    "hsbc-mutated-text-weight.xls": ("text", 7, 7, "5.95402"),
    "hsbc-mutated-boolean-isin.xls": ("boolean", 7, 0, True),
    "hsbc-mutated-error-isin.xls": ("error", 7, 0, 42),
    "hsbc-mutated-error-country.xls": ("error", 7, 5, 42),
    "hsbc-mutated-error-name.xls": ("error", 7, 2, 42),
    "hsbc-mutated-error-weight.xls": ("error", 7, 7, 42),
    "hsbc-mutated-error-date.xls": ("error", 2, 1, 42),
    "hsbc-mutated-formula-uncached-isin.xls": ("formula-uncached", 7, 0, None),
    "hsbc-mutated-formula-cached-isin.xls": ("formula-cached-text", 7, 0, "US0378331005"),
    "hsbc-mutated-formula-cached-weight.xls": ("formula-cached-number", 7, 7, 5.95402),
}


class CachedStringFormulaCell:
    """BIFF8 FORMULA record carrying a correct cached string result plus its STRING record.

    This is the most dangerous shape: at the value layer the cell is indistinguishable from a
    directly typed text cell, so only the record-level formula scan can reject it. The token
    bytes are a minimal dummy — readers consume the cached result, never the tokens.
    """

    def __init__(self, rowx, colx, xf_idx, cached):
        self.rowx, self.colx, self.xf_idx, self.cached = rowx, colx, xf_idx, cached

    def get_biff_data(self):
        result = bytes([0x00, 0, 0, 0, 0, 0, 0xFF, 0xFF])
        tokens = bytes([0x1E, 0x00, 0x00])
        body = (
            pack("<3H", self.rowx, self.colx, self.xf_idx)
            + result
            + pack("<H", 0)
            + bytes(4)
            + pack("<H", len(tokens))
            + tokens
        )
        formula_rec = pack("<HH", 0x0006, len(body)) + body
        enc = self.cached.encode("latin-1")
        strbody = pack("<H", len(self.cached)) + bytes(1) + enc
        string_rec = pack("<HH", 0x0207, len(strbody)) + strbody
        return formula_rec + string_rec


class CachedNumberFormulaCell:
    """BIFF8 FORMULA record carrying a correct cached numeric result."""

    def __init__(self, rowx, colx, xf_idx, cached):
        self.rowx, self.colx, self.xf_idx, self.cached = rowx, colx, xf_idx, cached

    def get_biff_data(self):
        result = pack("<d", self.cached)
        tokens = bytes([0x1E, 0x00, 0x00])
        body = (
            pack("<3H", self.rowx, self.colx, self.xf_idx)
            + result
            + pack("<H", 0)
            + bytes(4)
            + pack("<H", len(tokens))
            + tokens
        )
        return pack("<HH", 0x0006, len(body)) + body


def copy_sheet(target_sheet, source_sheet, mutation):
    kind, mut_row, mut_col, mut_value = mutation
    out_row = 0
    for row in range(source_sheet.nrows):
        if kind == "drop-data-rows" and row >= 7:
            continue
        for col in range(source_sheet.ncols):
            cell = source_sheet.cell(row, col)
            write_cell(target_sheet, out_row, col, cell, mutation if row == mut_row else None, col)
        out_row += 1


def write_cell(target_sheet, row, col, cell, mutation, col_index):
    if mutation is not None and col_index == mutation[2]:
        kind, _, _, value = mutation
        if kind == "blank":
            return
        if kind == "number":
            target_sheet.write(row, col, float(value))
            return
        if kind == "text":
            target_sheet.write(row, col, str(value))
            return
        if kind == "boolean":
            target_sheet.row(row).set_cell_boolean(col, bool(value))
            return
        if kind == "error":
            # 42 is the BIFF error code of #N/A; written as a genuine BOOLERR error record.
            target_sheet.row(row).set_cell_error(col, int(value))
            return
        if kind == "formula-uncached":
            # xlwt writes the formula without any calculated cache — the acceptance probe shape
            # that silently degraded to null before the correction.
            target_sheet.write(row, col, xlwt.Formula('"' + "uncached" + '"'))
            return
        if kind == "formula-cached-text":
            target_sheet.write(row, col, "placeholder")
            target_sheet.row(row).insert_cell(col, CachedStringFormulaCell(row, col, 0x0F, str(value)))
            return
        if kind == "formula-cached-number":
            target_sheet.write(row, col, 0.0)
            target_sheet.row(row).insert_cell(col, CachedNumberFormulaCell(row, col, 0x0F, float(value)))
            return
        raise ValueError(f"unsupported mutation kind {kind}")

    if cell.ctype in (xlrd.XL_CELL_EMPTY, xlrd.XL_CELL_BLANK):
        return
    if cell.ctype == xlrd.XL_CELL_TEXT:
        target_sheet.write(row, col, cell.value)
    elif cell.ctype == xlrd.XL_CELL_NUMBER:
        target_sheet.write(row, col, cell.value)
    elif cell.ctype == xlrd.XL_CELL_DATE:
        target_sheet.write(row, col, cell.value, DATE_STYLE)
    elif cell.ctype == xlrd.XL_CELL_BOOLEAN:
        target_sheet.write(row, col, bool(cell.value))
    else:
        raise ValueError(f"unsupported source cell type {cell.ctype} at row {row} col {col}")


def main():
    book = xlrd.open_workbook(SOURCE)
    source_sheet = book.sheet_by_name("Report")
    for filename, mutation in MUTATIONS.items():
        out = xlwt.Workbook()
        target_sheet = out.add_sheet("Report", cell_overwrite_ok=True)
        copy_sheet(target_sheet, source_sheet, mutation)
        out.save(filename)
        print(f"wrote {filename}")


if __name__ == "__main__":
    main()
