using System.Globalization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public sealed record Calculation(string Expression,string NativeExpression,decimal Result,bool Scientific)
{
    const RegexOptions Options=RegexOptions.IgnoreCase|RegexOptions.CultureInvariant;
    static readonly Regex Envelope=new(
        @"^(?:(?:(?:can|could|would)\s+you\s+)?(?:please\s+)?(?:(?:open|launch|use|start)\s+(?:the\s+)?(?:windows\s+)?calculator[,\s]+(?:and(?:\s+then)?|to|then)\s+)?(?:calculate|compute|evaluate|work out|what is)\s+)(?<expression>.+?)(?:\s+(?:in|on|using|with)\s+(?:the\s+)?(?:windows\s+)?calculator)?$",
        Options|RegexOptions.Compiled);
    static readonly Regex Operation=new(@"^(?:(?:can|could|would)\s+you\s+)?(?:please\s+)?(?:(?:open|use|launch)\s+(?:the\s+)?(?:windows\s+)?calculator[,\s]+(?:and(?:\s+then)?|to|then)\s+)?(?<verb>multiply|divide|add|subtract)\s+(?<operands>.+?)(?:\s+(?:in|on|using|with)\s+(?:the\s+)?(?:windows\s+)?calculator)?$",
        Options|RegexOptions.Compiled);
    static readonly (Regex Words,string Operator)[] Operators = [
        (new(@"\b(?:to the power of|raised to(?: the power of)?)\b",Options),"^"),
        (new(@"\b(?:divided by|over)\b",Options),"/"),
        (new(@"\b(?:multiplied by|times|x)\b",Options),"*"),
        (new(@"\bplus\b",Options),"+"),
        (new(@"\bminus\b",Options),"-"),
        (new(@"\b(?:percent of|percentage of)\b",Options),"%*"),
        (new(@"\b(?:percent|per cent)\b",Options),"%"),
        (new(@"\bsquared\b",Options),"^2"),
        (new(@"\bcubed\b",Options),"^3"),
        (new(@"\b(?:open|left)\s+(?:bracket|parenthesis|parentheses)\b",Options),"("),
        (new(@"\b(?:close|right)\s+(?:bracket|parenthesis|parentheses)\b",Options),")")
    ];

    public static Calculation? Parse(string text)
    {
        if(text.Length>512) return null;
        text=text.Trim().TrimEnd('.','?','!').Trim();
        string? expression=null;
        var verb=Operation.Match(text);
        if(verb.Success) {
            string operation=verb.Groups["verb"].Value.ToLowerInvariant();
            string operands=verb.Groups["operands"].Value;
            string separator=operation switch {"multiply" or "divide"=>"by","subtract"=>"from",_=>"and|to"};
            var op=operation switch {"multiply"=>"*","divide"=>"/","subtract"=>"-",_=>"+"};
            foreach(Match separatorMatch in Regex.Matches(operands,@"\s+(?:"+separator+@")\s+",Options)) {
                string left=operands[..separatorMatch.Index];
                string right=operands[(separatorMatch.Index+separatorMatch.Length)..];
                // The join can also occur inside a spoken number, such as "one hundred and five".
                var result=ReadExpression(operation=="subtract"?$"{right} {op} {left}":$"{left} {op} {right}");
                if(result!=null) return result;
            }
        } else {
            var match=Envelope.Match(text);
            if(match.Success) expression=match.Groups["expression"].Value;
            else {
                var direct=Regex.Match(text,@"^(?:calculator[,:\s]+(?<expression>.+?)|(?<expression>.+?)\s+(?:in|on)\s+(?:the\s+)?calculator)$",Options);
                if(direct.Success) expression=direct.Groups["expression"].Value;
            }
        }
        return expression==null ? null : ReadExpression(expression);
    }

    public static Calculation? ReadExpression(string source)
    {
        if(source.Length>256) return null;
        string text=source.Trim().TrimEnd('=').Trim().ToLowerInvariant()
            .Replace('×','*').Replace('÷','/').Replace('−','-').Replace('[','(').Replace(']',')');
        foreach(var (words,op) in Operators) text=words.Replace(text," "+op+" ");
        text=Regex.Replace(text,@"(?<=\d)x(?=\d)","*");
        if(text.Contains(" by ",StringComparison.Ordinal)) return null;
        var pieces=Regex.Split(text,@"([()+*/^%−]|(?<![A-Za-z])-(?![A-Za-z])|(?<=[0-9\s])-(?=[0-9\s]))");
        for(int i=0;i<pieces.Length;i+=2) {
            var part=pieces[i].Trim();
            if(part.Length==0) { pieces[i]=""; continue; }
            if(SpokenNumber.TryParse(part,out long integer))
                pieces[i]=integer.ToString(CultureInfo.InvariantCulture);
            else if(TrySpokenDecimal(part,out var decimalText)) pieces[i]=decimalText;
            else if(Regex.IsMatch(part,@"^(?:[0-9]+(?:\.[0-9]+)?|\.[0-9]+)$")) pieces[i]=part;
            else return null;
        }
        try {
            var parser=new Parser(string.Concat(pieces));
            var node=parser.Parse();
            bool scientific=node.Operations>1 || node.Keys.Contains('(') || node.Keys.Contains('^');
            return new(parser.Source,node.Keys,node.Value,scientific);
        } catch(FormatException) { return null; }
    }

    static bool TrySpokenDecimal(string text,out string result)
    {
        result="";
        var words=text.Split(" point ",StringSplitOptions.None);
        if(words.Length!=2 || !SpokenNumber.TryParse(words[0],out long whole)) return false;
        string fraction="";
        foreach(var word in words[1].Split(' ',StringSplitOptions.RemoveEmptyEntries)) {
            if(!SpokenNumber.TryParse(word,out long digit) || digit>9 || fraction.Length>=12) return false;
            fraction+=(char)('0'+digit);
        }
        if(fraction.Length==0) return false;
        result=$"{whole}.{fraction}";
        return true;
    }

    public decimal Evaluate() => Result;

    public static bool MatchesDisplay(string? label,decimal expected,CultureInfo culture)
    {
        if(label==null) return false;
        var match=Regex.Match(label.TrimEnd('.','\u200e','\u200f',' '),
            @"[-−+]?[0-9][0-9,. '\u00a0\u202f]*(?:[eE][-+]?[0-9]+)?$");
        if(!match.Success) return false;
        string value=match.Value.Replace('−','-').Trim();
        if(!decimal.TryParse(value,NumberStyles.Number|NumberStyles.AllowExponent,culture,out var observed)) return false;
        if(observed==expected) return true;
        if(observed==0 || expected==0 || Math.Sign(observed)!=Math.Sign(expected)) return false;
        return Math.Abs(observed-expected)<=Math.Abs(expected)*0.000000000000001m;
    }

    readonly record struct Node(decimal Value,string Keys,int Operations);
    sealed class Parser(string source)
    {
        int position;
        int nodes;
        public string Source=>source;
        char Current=>position<source.Length?source[position]:'\0';
        bool Eat(char ch) { if(Current!=ch) return false; position++; return true; }
        public Node Parse()
        {
            var node=Sum(0);
            if(position!=source.Length || node.Keys.Length>196) throw new FormatException();
            return node;
        }

        Node Sum(int depth)
        {
            var left=Product(depth+1);
            while(Current is '+' or '-') {
                char op=source[position++];
                var right=Product(depth+1);
                left=Combine(left,right,op,op=='+'?left.Value+right.Value:left.Value-right.Value);
            }
            return left;
        }

        Node Product(int depth)
        {
            var left=Unary(depth+1);
            while(Current is '*' or '/') {
                char op=source[position++];
                var right=Unary(depth+1);
                left=Combine(left,right,op,op=='*'?left.Value*right.Value:left.Value/right.Value);
            }
            return left;
        }

        Node Unary(int depth)
        {
            if(depth>40 || ++nodes>96) throw new FormatException();
            if(Eat('+')) return Unary(depth+1);
            if(Eat('-')) {
                var node=Unary(depth+1);
                return new(-node.Value,"(0-"+node.Keys+")",node.Operations+1);
            }
            var primary=Primary(depth+1);
            if(!Eat('^')) return primary;
            var exponent=Unary(depth+1);
            if(exponent.Value!=decimal.Truncate(exponent.Value) || Math.Abs(exponent.Value)>28)
                throw new ArgumentException("Use an integer exponent between −28 and 28.");
            int n=(int)exponent.Value;
            decimal value=1;
            for(int i=0;i<Math.Abs(n);i++) value*=primary.Value;
            if(exponent.Operations>0) exponent=exponent with {Keys="("+exponent.Keys+")"};
            return Combine(primary,exponent,'^',n<0?1/value:value);
        }

        Node Primary(int depth)
        {
            Node result;
            if(Eat('(')) {
                result=Sum(depth+1);
                if(!Eat(')')) throw new FormatException();
                result=result with {Keys="("+result.Keys+")"};
            } else {
                int start=position;
                while(Current is >= '0' and <= '9' or '.') position++;
                if(position==start || !decimal.TryParse(source.AsSpan(start,position-start),
                    NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var n)) throw new FormatException();
                result=new(n,n.ToString(CultureInfo.InvariantCulture),0);
            }
            if(Eat('%')) result=new(result.Value/100,"("+result.Keys+"/100)",result.Operations+1);
            return result;
        }

        static Node Combine(Node a,Node b,char op,decimal result)=>
            new(result,a.Keys+op+b.Keys,a.Operations+b.Operations+1);
    }
}
