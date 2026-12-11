using System.ComponentModel;
using WALeg.Review;

namespace WALeg.Desktop;

internal sealed record BillRow : Result, INotifyPropertyChanged
{
    public BillRow(Result result) : base(result) {}
    // WPF tracks selected rows in a hash table. Mutable scores, notes and
    // event subscriptions must never participate in equality or hashing.
    public bool Equals(BillRow? other)=>ReferenceEquals(this,other);
    public override int GetHashCode()=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);

    public string SelectionKey=>Document.Biennium+"/"+Number;
    public static BillRow[] ExportRows(IEnumerable<BillRow> all,IReadOnlyList<BillRow> visible,bool includeAll)=>
        includeAll ? visible.Concat(all).Distinct().ToArray() : visible.ToArray();
    public static BillRow? Restore(IEnumerable<BillRow> visible,string? key)=>
        visible.FirstOrDefault(row=>row.SelectionKey==key)??visible.FirstOrDefault();

    public event PropertyChangedEventHandler? PropertyChanged;
    public string Highlights="";
    public bool Watched,Hidden,Stale;
    public Observation Snapshot=null!;
    public string FilterSponsors {get;init;}="";
    public string FilterCommittees {get;init;}="";
    public Movement Move {get;set;}=new();
    private Assignment taskInfo=new();
    public Assignment TaskInfo {
        get=>taskInfo;
        set{taskInfo=value;Changed(nameof(TaskInfo));Changed(nameof(Urgency));Changed(nameof(Next));}
    }
    private void Changed(string name)=>PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(name));
    public string Matches {get;set;}="";
    private string change="";
    public string Change {get=>change;set{change=value;Changed(nameof(Change));}}
    public int Urgency=>Civic.Urgency(Hearings,Settings.PacificNow,DateTime.TryParse(TaskInfo.Due,out var d)?d.Date.AddDays(1).AddTicks(-1):null);
    public string Next=>Hearings.Select(h=>h.Deadline(Settings.PacificNow)).Min()?.ToString("MMM d h:mm tt")??TaskInfo.Due;
    public string? Confidence=>Review?.Assessment.Confidence;
    public string Number=>Settings.BillNumber(Document.BillId);
    public Report? Review { get; private set; }
    public string? Override=>HumanEffect;
    public string? Effect => HumanEffect??Review?.Assessment.Direction;
    public string EffectSource=>HumanEffect!=null?"Reviewer override":Review!=null?"AI":"";

    public int? Score => Review?.Assessment.Score;
    public void Display(Report? review)
    {
        Review=review;
        PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Confidence)));
        PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Effect)));
        Changed(nameof(EffectSource));
        PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(nameof(Score)));
    }
    public Result PublicResult(bool[] opts){
        var r=this;
        var parts=new List<string>();
        if(opts[0])parts.Add(r.TaskInfo.Public);
        if(opts[1])parts.Add(r.TaskInfo.Position);
        if(opts[3])parts.AddRange(r.Hearings.Select(h=>h.Summary));
        if(opts[4])parts.Add((r.SponsorLine==""?r.Move.Sponsor:r.SponsorLine)+" "+r.Move.Status+" "+r.Move.History);
        if(opts[5])parts.Add(r.Change+" "+r.Highlights);
        if(opts[7])parts.Add(r.Note);
        return new Result(r.Document,r.Title,r.Hits,[],string.Join("\n",parts.Where(x=>!string.IsNullOrWhiteSpace(x)))){Participation=opts[6],HumanEffect=HumanEffect};
    }
}
