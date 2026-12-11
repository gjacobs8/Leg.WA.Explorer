using System.IO;
using System.Windows;
using System.Windows.Controls;
using WALeg.Review;
using Microsoft.Win32;

namespace WALeg.Desktop;
public partial class MainWindow
{
    private async void People(object sender,RoutedEventArgs e)=>await Work(async ct=>{
        LoadLocal();var people=journal.Read<Person>(Period+"/people");
        var committees=journal.Read<Person[]>(Period+"/committees");
        var watch=lists!.ListSets.SelectMany(x=>x.WatchList).Distinct().ToArray();
        if(people.Count==0||MessageBox.Show(this,"Refresh members, committees, sponsors and votes for watched bills? Choose No to use cached records.","Legislators",MessageBoxButton.YesNo)==MessageBoxResult.Yes){
            Status.Text="Reading members…";
            var fetched=await feed.Directory(Period,ct);
            if(fetched.Length>0){people=fetched.ToDictionary(x=>x.Id);journal.Write(Period+"/people",people,true);}
            try{committees=await feed.Committees(Period,ct);journal.Write(Period+"/committees",committees,true);}
            catch(Exception ex) when(!ct.IsCancellationRequested){Show(new("warning","Committee list incomplete. "+ex.Message));}
            foreach(var n in watch){
                Status.Text="Loading votes and sponsors • "+n;
                try{
                    journal.Put(Period+"/votes",n,await feed.Votes(Period,n,ct));
                    var doc=rows.FirstOrDefault(r=>r.Number==n)?.Document;
                    if(doc==null){
                        var xml=await new Washington.Legislature.LegislatureClient(http).GetLegislationAsync(Period,n,ct);
                        var id=xml.Descendants().FirstOrDefault(x=>x.Name.LocalName=="BillId")?.Value;
                        if(id!=null)doc=new(Period,id,n,"","","");
                    }
                    if(doc!=null)journal.Put(Period+"/sponsors",n,await feed.Sponsors(doc,ct));
                }catch(Exception ex)when(!ct.IsCancellationRequested){Show(new("warning",n+" "+ex.Message));}
            }
        }
        var sponsor=journal.Read<Person[]>(Period+"/sponsors");
        var votes=journal.Read<Ballot[]>(Period+"/votes");
        var session=Period;
        var activity=moves;
        var assignments=new Dictionary<string,Assignment>(tasks);
        var district=prefs.District;
        string Detail(Person p){
            var lines=new List<string>{$"{p.Name} • {p.Chamber} • District {p.District} • {p.Party}",p.Contact,"","Committee assignments"};
            lines.AddRange(committees.Where(x=>x.Value.Any(m=>m.Id==p.Id)).Select(x=>x.Key));
            lines.Add("\nPrimary sponsorship from status feed");
            lines.AddRange(activity.Where(x=>x.Value.SponsorId==p.Id).Select(x=>x.Key+"  "+x.Value.Status));
            lines.Add("\nSponsors and co-sponsors • loaded bills");
            lines.AddRange(sponsor.SelectMany(x=>x.Value.Where(v=>v.Id==p.Id).Select(v=>x.Key+" "+v.Role)));
            lines.Add("\nRecorded votes • loaded bills");
            int support=0,yes=0,oppose=0,no=0,missed=0;
            foreach(var v in votes.SelectMany(x=>x.Value).Where(v=>v.Member==p.Id).OrderBy(v=>v.Date)){
                var n=Settings.BillNumber(v.Bill);var pos=assignments.GetValueOrDefault(n)?.Position;
                lines.Add($"{v.Date}  {v.Bill}  {v.Chamber}  {v.Motion}  •  {v.Choice}   [{pos}]");
                if(!watch.Contains(n)||!v.Motion.Contains("Final Passage",StringComparison.OrdinalIgnoreCase))continue;
                if(v.Choice is not ("Yea" or "Nay")){missed++;continue;}
                if(pos=="Support"){support++;if(v.Choice=="Yea")yes++;}
                if(pos=="Oppose"){oppose++;if(v.Choice=="Nay")no++;}
            }
            lines.Insert(2,$"Watched final passage roll calls • Yea on Support {yes}/{support} • Nay on Oppose {no}/{oppose} • Other / excused {missed}");
            return string.Join("\n",lines);
        }
        var panel=new DockPanel{Margin=new Thickness(15)};
        var bar=new WrapPanel();DockPanel.SetDock(bar,Dock.Top);panel.Children.Add(bar);
        var query=Field("");query.Width=180;bar.Children.Add(new TextBlock{Text="Name or district   "});bar.Children.Add(query);
        var save=new Button{Content="Save voting report…"};bar.Children.Add(save);
        var link=new Button{Content="Verify selected bill"};bar.Children.Add(link);
        var ids=new ComboBox{
            ItemsSource=votes.Keys.Order().ToArray(), IsEditable=true, IsTextSearchEnabled=false,
            Width=118, Text=Choice?.Number ?? votes.Keys.Order().FirstOrDefault() ?? "",
            ToolTip="Type a bill number or choose a cached bill. Selecting a different bill in the main grid updates this field."
        };
        bar.Children.Add(ids);
        var targetPeriod=session;
        string? followedBill=null;
        void FollowGrid(object? source,EventArgs args){
            var row=Results.CurrentItem as BillRow;
            if(row==null || !Results.SelectedItems.Contains(row))row=Choice;
            if(row==null){followedBill=null;return;}
            if(followedBill==row.SelectionKey)return;
            followedBill=row.SelectionKey;
            if(targetPeriod!=row.Document.Biennium){
                targetPeriod=row.Document.Biennium;
                ids.ItemsSource=journal.Read<Ballot[]>(targetPeriod+"/votes").Keys.Order().ToArray();
            }
            ids.Text=row.Number;
            link.ToolTip="Open the official bill page for "+targetPeriod;
        }
        void VerifyBill(){
            string number;
            try{number=Settings.BillNumber(ids.Text);}
            catch(ArgumentException){
                MessageBox.Show(Window.GetWindow(ids),"Enter a four-digit bill number, such as 5029 or SB 5029.","Verify bill");
                ids.Focus();
                return;
            }
            Go($"https://app.leg.wa.gov/billsummary/?BillNumber={number}&Year={targetPeriod[..4]}");
        }
        link.Click+=(_,_)=>VerifyBill();
        ids.PreviewKeyDown+=(_,key)=>{
            if(key.Key==System.Windows.Input.Key.Enter && !ids.IsDropDownOpen){key.Handled=true;VerifyBill();}
        };
        var list=new ListBox{Width=250};DockPanel.SetDock(list,Dock.Left);panel.Children.Add(list);
        var detail=new TextBox{IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};panel.Children.Add(detail);
        var window=new Window{Title=$"{session} • Members • {votes.Count} bills with roll call lookups • ★ selected district",Owner=this,Content=panel,Width=980,Height=670};
        void Fill(){
            list.Items.Clear();
            foreach(var p in people.Values.Where(p=>p.Name.Contains(query.Text,StringComparison.OrdinalIgnoreCase)||p.District==query.Text).OrderByDescending(p=>p.District==district).ThenBy(p=>p.Name))
                list.Items.Add(new ListBoxItem{Content=(p.District==district?"★ ":"")+p.Name+" • "+p.District+" "+p.Party,Tag=p});
            list.SelectedIndex=0;
        }
        list.SelectionChanged+=(_,_)=>detail.Text=list.SelectedItem is ListBoxItem{Tag:Person p}?Detail(p):"";
        query.TextChanged+=(_,_)=>Fill();Fill();
        save.Click+=(_,_)=>{
            var file=new SaveFileDialog{FileName=session+"-votes.txt",Filter="Text|*.txt"};
            try{if(file.ShowDialog(window)==true)File.WriteAllText(file.FileName,$"{session} • Loaded roll calls only. Verify motions and votes on official bill pages.\n"+string.Join("\n\n",list.Items.Cast<ListBoxItem>().Select(i=>Detail((Person)i.Tag))));}
            catch(Exception ex){MessageBox.Show(window,ex.Message);}
        };
        Results.SelectionChanged+=FollowGrid;
        Results.CurrentCellChanged+=FollowGrid;
        window.Closed+=(_,_)=>{
            Results.SelectionChanged-=FollowGrid;
            Results.CurrentCellChanged-=FollowGrid;
        };
        FollowGrid(null,EventArgs.Empty);
        window.Show();
    });
}
