using System.Windows;
using System.Windows.Controls;

namespace WALeg.Desktop;

internal static class ReviewDialogs
{
    internal static bool Ask(Window owner,string title, params (string Label,Control Input)[] fields)
    {
        var panel=new StackPanel{Margin=new Thickness(20)};
        var window=new Window{Title=title,Owner=owner,WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Width=520,MaxHeight=SystemParameters.WorkArea.Height-50,SizeToContent=SizeToContent.Height,Content=new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}};
        foreach(var (label,input) in fields)
        {
            if(label.Length>0) panel.Children.Add(new TextBlock{Text=label});
            input.Margin=new Thickness(0,3,0,12);
            panel.Children.Add(input);
        }
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=System.Windows.HorizontalAlignment.Right};
        var ok=new Button{Content=title=="Start bill review"?"Start":"Save",IsDefault=true};
        ok.Click+=(_,_)=>window.DialogResult=true;
        buttons.Children.Add(ok);
        buttons.Children.Add(new Button{Content="Cancel",IsCancel=true});
        panel.Children.Add(buttons);
        return window.ShowDialog()==true;
    }

}
