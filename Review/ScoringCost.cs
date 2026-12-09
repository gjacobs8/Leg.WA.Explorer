using Microsoft.ML.Tokenizers;

namespace WALeg.Review;

public static class ScoringCost
{
    public const int OutputLimit = 4096;
    public const decimal Threshold = 0.10m;
    private static readonly Lazy<TiktokenTokenizer> Encoder =
        new(() => TiktokenTokenizer.CreateForEncoding("o200k_base"));

    // Standard uncached USD per million tokens, https://developers.openai.com/api/docs/pricing
    public static decimal LunaCost(int inputTokens) => inputTokens > 272_000
        ? (inputTokens * .20m + OutputLimit * .75m) / 1_000_000m
        : (inputTokens * .10m + OutputLimit * .50m) / 1_000_000m;

    internal static decimal Estimate(string instructions,string input,string schema)
    {
        var encoder=Encoder.Value;
        int count=encoder.CountTokens(instructions)+encoder.CountTokens(input)+encoder.CountTokens(schema);
        // Allow for message framing and variation in the model's tokenizer.
        return LunaCost(checked((int)Math.Ceiling(count*1.05)+128));
    }

    public static string? Warning(decimal? total)
    {
        if(total is <= Threshold)return null;
        string detail=total is decimal usd
            ? FormattableString.Invariant($"The estimated total exceeds $0.10 (about ${Math.Ceiling(usd*10000)/10000:0.0000} including the response allowance).")
            : "The total cost could not be estimated and may exceed $0.10.";
        return "This request may use more compute than normal.\n\n"+detail+"\n\nAre you sure you want to continue?";
    }
}
