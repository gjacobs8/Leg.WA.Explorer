using System.IO;
using System.Windows;
using System.Windows.Controls;
using WALeg.Review;

namespace WALeg.Desktop;

public partial class MainWindow
{
    private async void ReadAloud(object sender, RoutedEventArgs e)
    {
        if (Results.SelectedItem is not BillRow row || sender is not MenuItem item ||
            !Enum.TryParse<ReadingMode>(item.Tag?.ToString(), out var mode)) return;
        string label = item.Header?.ToString() ?? mode.ToString();
        try
        {
            string text;
            var assessment = row.Review?.Assessment;
            if (mode == ReadingMode.Selection)
            {
                string selection = Details.SelectedText;
                if (BillView.IsVisible)
                {
                    dynamic doc = BillView.Document!;
                    selection = (string)doc.selection.createRange().text;
                }
                text = BillSpeech.Format(selection ?? "");
                if (text.Length == 0) throw new InvalidOperationException("Highlight text in Bill details first.");
            }
            else if (mode == ReadingMode.Summary)
            {
                var summary = assessment?.Sections?.GetValueOrDefault("Summary");
                text = BillSpeech.Format(string.IsNullOrWhiteSpace(summary)
                    ? $"Bill overview. {row.Document.BillId}. {row.Title}\n{row.SponsorLine}\n" +
                        string.Join("\n",row.Hearings.Select(h => h.Summary))
                    : $"Saved AI summary. {row.Document.BillId}. {summary}");
            }
            else if (mode == ReadingMode.Analysis)
            {
                if (assessment == null) throw new InvalidOperationException("No saved AI assessment for this version and prompt.");
                text = BillSpeech.Format($"Saved AI analysis. {row.Document.BillId}. Attention score {assessment.Score} out of 100. {assessment.Direction}.\n" +
                    assessment.Rationale + "\n" +
                    string.Join("\n",assessment.Sections?.Select(s => s.Key + ". " + s.Value) ?? Enumerable.Empty<string>()) +
                    "\n" + string.Join("\n",assessment.Evidence.Select(q => "Evidence. " + q)));
            }
            else
            {
                string html = await texts.ReadHtmlAsync(row.Document,CancellationToken.None);
                text = await Task.Run(() => BillSpeech.FromHtml(html,mode));
                if (text.Length == 0) throw new InvalidDataException($"No readable {mode.ToString().ToLowerInvariant()} found in this version.");
                if (mode != ReadingMode.Bill) text = BillSpeech.Format(row.Document.BillId) + ". " + label + ".\n\n" + text;
            }
            // Finish the requested revision even when the user has moved to another row.
            if (!IsVisible) return;
            var reader = new ReaderWindow(text) { Title=$"{row.Document.BillId} • {label} • NaturalReader" };
            ShowReader(this, reader);
        }
        catch (Exception ex) { MessageBox.Show(this,ex.Message,"Read aloud"); }
    }

    internal static void ShowReader(Window desk, Window reader)
    {
        // An owned WPF window stays above its owner. Let users switch freely
        // between the desk and readers, but keep their lifetime tied to WALeg.
        void CloseReader(object? sender, EventArgs args) => reader.Close();
        reader.Closed += (_, _) => desk.Closed -= CloseReader;
        desk.Closed += CloseReader;
        try { reader.Show(); }
        catch
        {
            desk.Closed -= CloseReader;
            throw;
        }
    }
}
