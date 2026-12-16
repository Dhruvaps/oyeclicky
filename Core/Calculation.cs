using System.Globalization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public sealed record Calculation(long Left,string Operator,long Right)
{
    public static Calculation? Parse(string text)
    {
        var m=Regex.Match(text.Trim().TrimEnd('.','?','!'),
            @"^(?:please\s+)?(?:(?:open|launch)\s+(?:windows\s+)?calculator\s+and\s+)?(?:calculate|compute|work out)\s+(?<left>[\p{L}0-9 ,\-]{1,100}?)\s*(?<operator>×|\bx\b|\*|\btimes\b|\bmultiplied by\b|\+|\bplus\b|(?<=\d)-(?=\d)|(?<=\s)-(?=\s)|\bminus\b|÷|/|\bdivided by\b)\s*(?<right>[\p{L}0-9 ,\-]{1,100}?)(?:\s+in\s+(?:windows\s+)?calculator)?$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!m.Success || !SpokenNumber.TryParse(m.Groups["left"].Value,out long left) ||
            !SpokenNumber.TryParse(m.Groups["right"].Value,out long right)) return null;
        string op=m.Groups["operator"].Value.ToLowerInvariant() switch {
            "×" or "x" or "*" or "times" or "multiplied by"=>"*",
            "+" or "plus"=>"+",
            "-" or "minus"=>"-",
            _=>"/"
        };
        return new(left,op,right);
    }

    public decimal Evaluate() => Operator switch {
        "+"=>Left+Right,
        "-"=>Left-Right,
        "*"=>Left*Right,
        "/" when Right==0=>throw new ArgumentException("Cannot divide by zero."),
        "/"=>decimal.Round(Left/(decimal)Right,14),
        _=>throw new ArgumentException("Unsupported Calculator operation.")
    };

    public string Expression => $"{Left} {Operator} {Right}";

    public static bool MatchesDisplay(string? label, decimal expected,CultureInfo culture)
    {
        if(label==null) return false;
        var number=Regex.Match(label.TrimEnd('.','\u200e','\u200f',' '),@"[-−+]?[0-9][0-9,. '\u00a0\u202f]*$");
        if(!number.Success) return false;
        var value=number.Value.Replace('−','-').Trim();
        return decimal.TryParse(value,NumberStyles.Number,culture,out var observed) &&
            decimal.Round(observed,14)==expected;
    }
}
