using ClosedXML.Excel;
using Regira.IO.Abstractions;
using Regira.IO.Extensions;
using Regira.Office.Excel.Abstractions;
using Regira.Office.Excel.Models;

namespace Regira.Fleet.Manager.Api.Infrastructure;

/// <summary>
/// Writes the statistics: a bold header, the rows, and a bold row of SUM formulas in place of the last row, which holds the
/// totals. The library's ExcelManager writes plain values only, so the workbook is built with ClosedXML directly.
/// </summary>
public class FleetExcelManager : IExcelService
{
    // Excel refuses a longer sheet name
    private const int MaxSheetNameLength = 31;

    public Task<IEnumerable<ExcelSheet>> Read(IBinaryFile input, string[]? headers = null, CancellationToken cancellationToken = new())
    {
        throw new NotImplementedException();
    }

    public Task<IMemoryFile> Create(IEnumerable<ExcelSheet> sheets, CancellationToken cancellationToken = new())
    {
        using var workbook = new XLWorkbook();
        foreach (var sheet in sheets)
        {
            var excelSheet = workbook.Worksheets.Add(sheet.Name!.Length > MaxSheetNameLength ? sheet.Name[..MaxSheetNameLength] : sheet.Name);
            var data = sheet.Data!.Cast<IDictionary<string, object?>>().ToList();
            if (data.Count == 0)
            {
                continue;
            }

            var keys = data[0].Keys.ToArray();
            for (var i = 0; i < keys.Length; i++)
            {
                excelSheet.Cell(1, i + 1).Value = keys[i];
            }
            excelSheet.Row(1).Style.Font.Bold = true;

            for (var r = 0; r < data.Count - 1; r++)
            {
                var column = 1;
                foreach (var value in data[r].Values)
                {
                    excelSheet.Cell(r + 2, column++).Value = XLCellValue.FromObject(value ?? 0);
                }
            }

            var totalsRow = data.Count + 1;
            excelSheet.Cell(totalsRow, 1).Value = "Totalen";
            for (var column = 2; column <= keys.Length; column++)
            {
                var letter = excelSheet.Column(column).ColumnLetter();
                excelSheet.Cell(totalsRow, column).FormulaA1 = $"SUM({letter}2:{letter}{data.Count})";
            }
            excelSheet.Row(totalsRow).Style.Font.Bold = true;

            excelSheet.Columns().AdjustToContents();
        }

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return Task.FromResult(stream.ToArray().ToMemoryFile());
    }
}
