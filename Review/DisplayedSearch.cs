namespace WALeg.Review;

// Work only on the caller's snapshot. Never run the legislature or archive catalog query.
public sealed class DisplayedSearch(string expression,int part,string sponsor,string committee,bool alteredOnly=false)
{
    public bool HasExpression=>!string.IsNullOrWhiteSpace(expression);
    public bool IsEmpty=>!HasExpression && part==0 && string.IsNullOrWhiteSpace(sponsor) && string.IsNullOrWhiteSpace(committee) && !alteredOnly;
    public bool RestoresOriginal(bool expressionApplied)=>IsEmpty || (expressionApplied && !HasExpression);

    readonly ExpressionFilter filter=new(expression.Trim());
    public async Task<bool> MatchesAsync(BillText texts,Document doc,string sponsors,string committees,CancellationToken ct){
        ct.ThrowIfCancellationRequested();
        if(!sponsors.Contains(sponsor.Trim(),StringComparison.OrdinalIgnoreCase) ||
           !committees.Contains(committee.Trim(),StringComparison.OrdinalIgnoreCase))return false;
        if(!alteredOnly && part==0 && string.IsNullOrWhiteSpace(expression))return true;
        string body=part switch{
            0 when !alteredOnly=>await texts.ReadAsync(doc,ct).ConfigureAwait(false),
            0 or 1 or 2=>BillReading.Changes(await texts.ReadHtmlAsync(doc,ct).ConfigureAwait(false),part),
            _=>throw new ArgumentException("Select all, added or deleted text.")};
        return body.Length>0 && filter.Matches(body);
    }
}
