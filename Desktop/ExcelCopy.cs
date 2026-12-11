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
        // Read the same bindings as the grid, including columns or rows outside the viewport.
        var cells = columns.Select(column =>
        {
            var cell = new TextBlock();
            if (column.ClipboardContentBinding is { } binding)
                BindingOperations.SetBinding(cell, TextBlock.TextProperty, binding);
            return cell;
        }).ToArray();
        return SpreadsheetRows.Format(rows.Select(row => cells.Select(cell =>
        {
            cell.DataContext = row;
            return cell.Text;
        })));
    }
}
