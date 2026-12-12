#if WINDOWS
using System.Windows;
using System.Windows.Threading;
using WALeg.Desktop;
using Xunit;

public class ReaderWindowTests
{
    [Fact]
    public void DuplicateReadersLeaveDeskEnabledAndCloseIndependently()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                // Use plain windows to exercise WPF without contacting NaturalReader.
                var desk = new Window { ShowInTaskbar = false };
                var first = new Window { Title = "HB 1000", ShowInTaskbar = false };
                var second = new Window { Title = first.Title, ShowInTaskbar = false };
                desk.Show();
                // Prevent a regression to ShowDialog from hanging the test.
                desk.Dispatcher.InvokeAsync(() => { if (desk.IsVisible) desk.Close(); }, DispatcherPriority.ApplicationIdle);
                MainWindow.ShowReader(desk, first);
                MainWindow.ShowReader(desk, second);
                Assert.True(desk.IsEnabled && first.IsVisible && second.IsVisible);
                Assert.Null(first.Owner);
                first.Close();
                Assert.True(second.IsVisible && desk.IsVisible);
                desk.Close();
                Assert.False(second.IsVisible);
            }
            catch (Exception ex) { failure = ex; }
            finally { Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(15)));
        Assert.Null(failure);
    }
}
#endif
