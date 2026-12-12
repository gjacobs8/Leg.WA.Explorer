using WALeg.Review;
using Xunit;

public class BillSpeechTests
{
    private const string Html = """
        <style>ignore</style><div>Sec. 1. The fee is ((<s>$50</s>))<u>$25</u>.</div>
        <p>NEW SECTION. Sec. 2. A city<br>must publish.</p>
        <div>(1) The deadline is July 1.</div>
        <p>Sec. 3. Existing <span style="text-decoration:line-through">old</span><ins>new</ins> law.</p>
        <script>ignore</script>
        """;

    [Fact]
    public void ProposedWording()
    {
        Assert.Equal("Section 1. The fee is $25.\n\nNEW SECTION. Section 2. A city must publish.\n\nSubsection 1. The deadline is July 1.\n\nSection 3. Existing new law.",
            BillSpeech.FromHtml(Html,ReadingMode.Bill));
    }

    [Fact]
    public void ChangesAreScopedToSections()
    {
        Assert.Equal("Section 1.\n\n$50\n\nSection 3.\n\nold",BillSpeech.FromHtml(Html,ReadingMode.Deletions));
        Assert.Equal("Section 1.\n\n$25\n\nNEW SECTION. Section 2. A city must publish.\n\nSubsection 1. The deadline is July 1.\n\nSection 3.\n\nnew",
            BillSpeech.FromHtml(Html,ReadingMode.Additions));
        Assert.Equal("",BillSpeech.FromHtml("<p>No changes.</p>",ReadingMode.Additions));
    }

    [Fact]
    public void SpeechPreservesAmountsAndCitationZeros()
    {
        Assert.Equal("House Bill 1000. R C W 42 dot 56 dot 0 3 0. $1,200.50 at 2.5 percent.",
            BillSpeech.Format("HB 1000. RCW 42.56.030. $1,200.50 at 2.5%."));
    }
}
