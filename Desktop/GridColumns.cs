using System.Windows;
using System.Windows.Controls;
using WALeg.Review;

namespace WALeg.Desktop;

public partial class MainWindow
{
    private void ApplyGridColumns(ListSettings book)
    {
        var columns = Results.Columns;
        var hidden = book.HiddenGridColumns.ToHashSet(StringComparer.Ordinal);
        // Keep the grid usable if an imported profile hides every available column.
        if (columns.All(c => hidden.Contains(c.Header.ToString()!))) hidden.Clear();
        foreach (var column in columns)
            column.Visibility = hidden.Contains(column.Header.ToString()!) ? Visibility.Collapsed : Visibility.Visible;
    }

    private void ChooseGridColumns(object sender, RoutedEventArgs e)
    {
        if (lists == null || active != null) return;
        var choices = Results.Columns.OrderBy(c => c.DisplayIndex)
            .Select(c => new CheckBox { Content = c.Header, IsChecked = c.Visibility == Visibility.Visible })
            .ToArray();

        void KeepOneVisible()
        {
            bool several = choices.Count(c => c.IsChecked == true) > 1;
            foreach (var choice in choices)
                choice.IsEnabled = several || choice.IsChecked != true;
        }
        foreach (var choice in choices)
            choice.Click += (_, _) => KeepOneVisible();
        KeepOneVisible();

        var fields = choices.Select(c => ("", (Control)c)).ToArray();
        if (!ReviewDialogs.Ask(this, "Visible columns", fields)) return;
        var hidden = choices.Where(c => c.IsChecked != true).Select(c => c.Content.ToString()!).ToArray();
        SaveLists(lists with { HiddenGridColumns = hidden }, false);
    }
}
