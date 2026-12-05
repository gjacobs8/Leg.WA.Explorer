using System.Windows;
using WALeg.Review;

namespace WALeg.Desktop;
public partial class ListEditor : Window
{
    private readonly ListSettings original;
    private readonly string? previous;
    public ListSettings? Edited {get;private set;}
    public ListEditor(ListSettings original,bool create)
    {
        InitializeComponent();
        this.original=original;
        if(create){Title="New list set";return;}
        var value=original.Find(original.ActiveSet);
        previous=value.Name;
        SetName.Text=value.Name;
        Terms.Text=string.Join(Environment.NewLine,value.SearchTerms);
        Ignore.Text=string.Join(Environment.NewLine,value.IgnoreList);
        Watch.Text=string.Join(Environment.NewLine,value.WatchList);
    }
    private static string[] Lines(string value)=>value.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    private void Save(object sender,RoutedEventArgs e)
    {
        try
        {
            Edited=original.WithSet(previous,new(SetName.Text,Lines(Terms.Text),Lines(Ignore.Text),Lines(Watch.Text)));
            DialogResult=true;
        }
        catch(ArgumentException ex){ErrorMessage.Text=ex.Message;}
    }
}
