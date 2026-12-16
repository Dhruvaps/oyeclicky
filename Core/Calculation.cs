using System.Globalization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public sealed record Calculation(long Left,string Operator,long Right)
{
    public static Calculation? Parse(string text)
    {
        var m=Regex.Match(text.Trim().TrimEnd('.','?','!'),
            @"^(?:please\s+)?(?:(?:open|launch)\s+(?:windows\s+)?calculator\s+and\s+)?(?:calculate|compute|work out)\s+(?<left>[0-9]{1,8})\s*(?<operator>×|x|\*|times|multiplied by|\+|plus|-|minus|÷|/|divided by)\s*(?<right>[0-9]{1,8})(?:\s+in\s+(?:windows\s+)?calculator)?$",
            RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);
        if(!m.Success) return null;
        string op=m.Groups["operator"].Value.ToLowerInvariant() switch {
            "×" or "x" or "*" or "times" or "multiplied by"=>"*",
            "+" or "plus"=>"+",
            "-" or "minus"=>"-",
            _=>"/"
        };
        return new(long.Parse(m.Groups["left"].Value,CultureInfo.InvariantCulture),op,
            long.Parse(m.Groups["right"].Value,CultureInfo.InvariantCulture));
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
