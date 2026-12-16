using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public readonly record struct ScenePoint(double X,double Y);
public sealed record SceneObject(string Id,string Kind,ScenePoint[] Points,string Color="#40E9FF",double Width=4,
    double Opacity=1,string? Label=null,string Style="solid",string Motion="none",double Delay=0,
    bool DoubleHead=false,bool Fill=false,double Angle=0,string Axis="y",bool Orthographic=false);
public sealed record SceneEdge(string From,string To);
public sealed record SceneNode(string Id,string Label);
public sealed record VisualScene(SceneObject[] Objects,SceneNode[]? Nodes=null,SceneEdge[]? Edges=null)
{
    static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web) {
        UnmappedMemberHandling=JsonUnmappedMemberHandling.Disallow,MaxDepth=10,
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull
    };
    static readonly Regex IdPattern=new(@"\A[A-Za-z0-9_-]{1,32}\z",RegexOptions.CultureInvariant);
    static readonly Regex ColorPattern=new(@"\A#[0-9a-fA-F]{6}\z",RegexOptions.CultureInvariant);
    static readonly string[] Models=["cube","pyramid","sphere","cylinder","cone","axes"];
    public const int MaxJson=24000;
    public const int MaxObjects=72;
    public static VisualScene Empty {get;}=new([]);
    public static bool IsModel(string kind)=>Models.Contains(kind);
    static bool ValidId(string? id)=>id!=null && IdPattern.IsMatch(id);
    static bool ValidText(string? text)=>text==null || text.Length<=96 && !text.Any(char.IsControl);

    public static VisualScene Parse(string json)
    {
        if(json.Length>MaxJson) throw new InvalidDataException("Drawing exceeds its size limit.");
        try {
            var scene=JsonSerializer.Deserialize<VisualScene>(json,Json)
                ?? throw new InvalidDataException("Missing drawing.");
            return scene.Validated();
        } catch(JsonException ex) { throw new InvalidDataException("Invalid drawing format.",ex); }
    }

    public string Serialize()=>JsonSerializer.Serialize(this,Json);
    public VisualScene Validated()
    {
        if(Objects==null || Objects.Length>MaxObjects ||
            Objects.Sum(o=>o?.Points?.Length??0)>900 ||
            Objects.Count(o=>o!=null && IsModel(o.Kind))>8)
            throw new InvalidDataException("Drawing has too many objects or points.");
        var ids=new HashSet<string>(StringComparer.Ordinal);
        foreach(var o in Objects) {
            if(o is null || !ValidId(o.Id) || !ids.Add(o.Id) || o.Points==null ||
                o.Color==null || !ColorPattern.IsMatch(o.Color) || !ValidText(o.Label) ||
                !(o.Width>=1 && o.Width<=40 && o.Opacity>0 && o.Opacity<=1 &&
                  o.Delay>=0 && o.Delay<=60 && Math.Abs(o.Angle)<=360) ||
                o.Style is not ("solid" or "dashed" or "dotted" or "curved") ||
                o.Motion is not ("none" or "draw" or "pulse" or "spin") ||
                o.Axis is not ("x" or "y" or "z" or "xyz") ||
                !ValidGeometry(o) || (o.Kind!="spotlight" && o.Color.Equals("#010203",StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("Invalid drawing object.");
            if(o.Points.Any(p=> !(p.X>=0 && p.X<=1 && p.Y>=0 && p.Y<=1)))
                throw new InvalidDataException("Drawing coordinates must be between 0 and 1.");
        }
        if(Nodes==null && Edges==null) return this;
        if(Nodes is not {Length:>0 and <=16} nodes || Edges is not {Length:<=30} edges ||
            Objects.Length+nodes.Length*2+edges.Length>MaxObjects)
            throw new InvalidDataException("Diagram exceeds its layout limits.");
        if(nodes.Any(n=>n==null || !ValidId(n.Id) || n.Label==null || !ValidText(n.Label)) ||
            nodes.Select(n=>n.Id).Distinct(StringComparer.Ordinal).Count()!=nodes.Length)
            throw new InvalidDataException("Invalid diagram nodes.");
        var names=nodes.Select(n=>n.Id).ToHashSet(StringComparer.Ordinal);
        if(edges.Any(e=>e==null || !names.Contains(e.From) || !names.Contains(e.To) || e.From==e.To))
            throw new InvalidDataException("Invalid diagram connection.");
        return (this with {Objects=[..Objects,..Layout(nodes,edges)],Nodes=null,Edges=null}).Validated();
    }

    static bool ValidGeometry(SceneObject o)=>o.Kind switch {
        "text"=>o.Points.Length==1 && !string.IsNullOrWhiteSpace(o.Label),
        "arrow" or "line" or "pen"=>o.Points.Length is >=2 and <=128,
        "polygon"=>o.Points.Length is >=3 and <=128,
        "rect" or "ellipse" or "spotlight"=>o.Points.Length==2 &&
            Math.Abs(o.Points[0].X-o.Points[1].X)>=.002 && Math.Abs(o.Points[0].Y-o.Points[1].Y)>=.002,
        _=>IsModel(o.Kind) && o.Points.Length==2 &&
            Math.Abs(o.Points[0].X-o.Points[1].X)>=.02 && Math.Abs(o.Points[0].Y-o.Points[1].Y)>=.02
    };

    static IEnumerable<SceneObject> Layout(SceneNode[] nodes,SceneEdge[] edges)
    {
        var first=nodes.Where(n=>!edges.Any(e=>e.To==n.Id)).Select(n=>n.Id).ToArray();
        var levels=new Dictionary<string,int>(StringComparer.Ordinal);
        var queue=new Queue<(string Id,int Level)>(first.Select(id=>(id,0)));
        while(queue.TryDequeue(out var item)) {
            if(!levels.TryAdd(item.Id,item.Level)) continue;
            foreach(var edge in edges.Where(e=>e.From==item.Id)) queue.Enqueue((edge.To,item.Level+1));
        }
        var rows=nodes.GroupBy(n=>Math.Min(5,levels.GetValueOrDefault(n.Id))).OrderBy(g=>g.Key).ToArray();
        if(rows.Any(g=>g.Count()>4)) rows=nodes.Chunk(4).SelectMany((row,i)=>row.Select(n=>(Node:n,Row:i)))
            .GroupBy(entry=>entry.Row,entry=>entry.Node).ToArray();
        var positions=new Dictionary<string,(ScenePoint Center,double Width,double Height)>(StringComparer.Ordinal);
        for(int i=0;i<rows.Length;i++) {
            var row=rows[i].ToArray();
            for(int j=0;j<row.Length;j++)
                positions[row[j].Id]=(new((j+.5)/row.Length,(i+.5)/rows.Length),
                    Math.Min(.28,.77/row.Length),Math.Min(.13,.55/rows.Length));
        }
        int index=0;
        foreach(var edge in edges) {
            var a=positions[edge.From];
            var b=positions[edge.To];
            bool vertical=Math.Abs(a.Center.Y-b.Center.Y)>.03;
            var direction=vertical?Math.Sign(b.Center.Y-a.Center.Y):Math.Sign(b.Center.X-a.Center.X);
            var start=vertical?a.Center with {Y=a.Center.Y+direction*a.Height/2}:a.Center with {X=a.Center.X+direction*a.Width/2};
            var end=vertical?b.Center with {Y=b.Center.Y-direction*b.Height/2}:b.Center with {X=b.Center.X-direction*b.Width/2};
            yield return new($"graph_edge_{index++}","arrow",[start,end],Width:3,Motion:"draw",Delay:.3);
        }
        index=0;
        foreach(var node in nodes) {
            var (p,w,h)=positions[node.Id];
            yield return new($"graph_box_{index}","rect",[new(p.X-w/2,p.Y-h/2),new(p.X+w/2,p.Y+h/2)],
                Color:"#62DCCB",Width:3,Fill:true);
            yield return new($"graph_text_{index++}","text",[new(p.X-w/2+.012,p.Y-h*.22)],Label:node.Label);
        }
    }

    public static bool LooksVisual(string request)=>Regex.IsMatch(request,
        @"\b(draw|annotate|circle|highlight|spotlight|flowchart|diagram|visualize|walkthrough|3d|arrow)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    public static string? LocalCommand(string request)
    {
        string text=request.Trim().TrimEnd('.','!','?').ToLowerInvariant();
        if(text is "undo drawing" or "undo the previous drawing" or "undo annotation") return "undo";
        if(text is "redo drawing" or "redo annotation") return "redo";
        if(text is "clear the screen" or "clear drawing" or "clear annotations") return "clear";
        if(text=="remove all arrows") return "remove arrows";
        if(text is "pause drawing" or "pause animation") return "pause";
        if(text is "resume drawing" or "resume animation") return "resume";
        if(text is "replay drawing" or "replay animation") return "replay";
        foreach(var kind in Models)
            if(text==$"draw a rotating 3d {kind}" || text==$"draw a rotating {kind}") return "spin "+kind;
        if(Regex.IsMatch(text,@"^rotate the model [0-9]{1,3} degrees(?: (?:around|on) [xyz])?$")) return text;
        if(text.Contains("arrow",StringComparison.Ordinal) && Regex.IsMatch(text,@"^make (?:the|this|that) arrow (?:thicker|thinner|blue|red|green|yellow|purple|white)\b"))
            return text;
        if(text is "move the diagram to the left" or "move the diagram to the right" or "make the background dimmer") return text;
        return null;
    }

    public const string ModelProtocol="""
        Draw with action draw and value as compact JSON {"objects":[{"id":"a","kind":"arrow","points":[{"x":0.3,"y":0.2},{"x":0.5,"y":0.4}]}]}.
        Use normalized coordinates relative to the supplied image, or the visible monitor if no image is needed. Types: arrow, line, pen, polygon,
        rect, ellipse, spotlight, text, cube, sphere, cylinder, cone, pyramid, axes. Text uses one point and label. Rect/ellipse/model/spotlight
        use opposite corners. Optional color "#RRGGBB", width 1–40, opacity 0–1, style solid/dashed/dotted/curved (curved uses three points),
        motion none/draw/pulse/spin, delay 0–60 seconds, doubleHead, fill, axis x/y/z/xyz, orthographic and angle. To automatically lay out a graph
        use {"objects":[],"nodes":[{"id":"n","label":"Start"}],"edges":[{"from":"n","to":"other"}]}. Keep labels short. Draw is one retained scene.
        If explanation follows, propose the drawing before the spoken answer and use delays relative to playback. For a specific visible UI target use its current control ID.
        For walkthroughs, guide one control at a time. Wait for the expected changed title or a newly visible control before advancing.
        """;
}
