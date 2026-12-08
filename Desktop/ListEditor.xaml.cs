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
        SetPrompt.Text=original.For().Prompt;
        if(create){Title="New list set";return;}
        var value=original.Find(original.ActiveSet);
        previous=value.Name;
        SetName.Text=value.Name;
        Terms.Text=string.Join(Environment.NewLine,value.SearchTerms);
        Ignore.Text=string.Join(Environment.NewLine,value.IgnoreList.Select(n=>Format(n)));
        Watch.Text=string.Join(Environment.NewLine,value.WatchList.Select(n=>Format(n)));
    }
    private string Format(string number)=>original.Notes.TryGetValue(number,out var note) && note.Length>0 ? number+" | "+note : number;
    private static string[] Lines(string value)=>value.Split('\n',StringSplitOptions.TrimEntries|StringSplitOptions.RemoveEmptyEntries);
    private void Save(object sender,RoutedEventArgs e)
    {
        try
        {
            var notes=new Dictionary<string,string>();
            string[] Parse(string text)=>Lines(text).Select(line=>{
                var parts=line.Split('|',2,StringSplitOptions.TrimEntries);
                string number=Settings.BillNumber(parts[0]);
                if(parts.Length==2)notes[number]=parts[1];
                else if(previous!=null && (original.Find(previous).WatchList.Contains(number) || original.Find(previous).IgnoreList.Contains(number)))
                    notes[number]="";
                return number;
            }).ToArray();
            if(string.IsNullOrWhiteSpace(SetPrompt.Text))throw new ArgumentException("Enter a scoring prompt.");
            Edited=original.WithSet(previous,new ListSet(SetName.Text,Lines(Terms.Text),Parse(Ignore.Text),Parse(Watch.Text)){Prompt=SetPrompt.Text},notes);
            DialogResult=true;
        }
        catch(ArgumentException ex){ErrorMessage.Text=ex.Message;}
    }
}
