using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Data;

namespace WALeg.Desktop;

public partial class MainWindow
{
    private void ResultsCopyCommand(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Command != ApplicationCommands.Copy) return;
        e.Handled = true;
        CopyGridRows();
    }

    private void CopyGridRows(BillRow? clicked = null)
    {
        var selected = Results.SelectedItems.OfType<BillRow>().ToHashSet();
        if (clicked != null && !selected.Contains(clicked))
            selected = [clicked];

        var rowsToCopy = Results.Items.OfType<BillRow>().Where(selected.Contains).ToArray();
        if (rowsToCopy.Length == 0) return;
        var columns = Results.Columns.Where(c => c.Visibility == Visibility.Visible)
            .OrderBy(c => c.DisplayIndex).ToArray();
        try
        {
            var data = new DataObject();
            data.SetData(DataFormats.UnicodeText, FormatGridRows(rowsToCopy, columns), false);
            Clipboard.SetDataObject(data, true);
            Status.Text = $"Copied {rowsToCopy.Length} bill row(s) for Excel.";
        }
        catch (System.Runtime.InteropServices.ExternalException ex)
        {
            Status.Text = "Could not write to the clipboard. Try copying the rows again. " + ex.Message;
        }
    }

    internal static string FormatGridRows(IEnumerable<BillRow> rows, IEnumerable<DataGridColumn> columns)
    {
        var paths = columns.Select(column =>
        {
            var binding = column.ClipboardContentBinding as Binding
                ?? (column as DataGridBoundColumn)?.Binding as Binding;
            return binding?.Path?.Path?.Split('.') ?? Array.Empty<string>();
        }).ToArray();

        // The grid uses simple property paths. Read them directly so virtualized cells
        // and detached WPF controls do not need a layout or dispatcher pass.
        return SpreadsheetRows.Format(rows.Select(row => paths.Select(path => ReadCell(row, path))));
    }

    private static string ReadCell(BillRow row, string[] path)
    {
        if (path.Length == 0) return "";
        object? value = row;
        foreach (var name in path)
        {
            if (value == null) return "";
            value = TypeDescriptor.GetProperties(value)[name]?.GetValue(value);
        }
        return value?.ToString() ?? "";
    }
}
