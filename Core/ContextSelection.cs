using System.Text.RegularExpressions;

namespace OyeClicky;

public static class ContextSelection
{
    public const int Limit=40;
    static readonly Regex Words=new(@"[\p{L}\p{N}]{2,}",RegexOptions.CultureInvariant);
    static readonly HashSet<string> Common=new(StringComparer.OrdinalIgnoreCase){
        "the","and","for","that","this","with","what","where","show","point","please",
        "click","open","button","control","current","all","again","inspect","verified"
    };

    static string[] Terms(string text)=>Words.Matches(text).Select(m=>m.Value)
        .Where(word=>!Common.Contains(word)).Distinct(StringComparer.OrdinalIgnoreCase).Take(24).ToArray();

    public static IEnumerable<T> Relevant<T>(IEnumerable<T> source,string request,string observation,
        Func<T,string> label,Func<T,int> kind,Func<T,int> id,int? preserve)
    {
        var terms=Terms(request+" "+observation);
        return source.Select(item=>{
            var tokens=Terms(label(item));
            int matches=terms.Count(term=>tokens.Any(token=>token.Equals(term,StringComparison.OrdinalIgnoreCase)));
            int role=kind(item) switch { 50037=>12,50004=>8,50000=>6,50019=>4,50030=>4,_=>0 };
            return (Item:item,Score:(id(item)==preserve?1000:0)+matches*16+role);
        }).OrderByDescending(item=>item.Score).Take(Limit).Select(item=>item.Item);
    }

    public static bool CropToWindow(string request)=>!Regex.IsMatch(request,
        @"\b(?:screen|display|monitor|desktop|everything|all windows)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    public static ScenePoint Map(ScenePoint point,MonitorBounds source,MonitorBounds destination)=>
        new((source.Left-destination.Left+point.X*source.Width)/destination.Width,
            (source.Top-destination.Top+point.Y*source.Height)/destination.Height);
}
