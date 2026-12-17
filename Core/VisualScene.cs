using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace OyeClicky;

public readonly record struct ScenePoint(double X,double Y);
public sealed record SceneObject(string Id,string Kind,ScenePoint[] Points,string Color="#40E9FF",double Width=4,
    double Opacity=1,string? Label=null,string Style="solid",string Motion="none",double Delay=0,
    bool DoubleHead=false,bool Fill=false,double Angle=0,string Axis="y",bool Orthographic=false,
    int Cue=0,string? Anchor=null,string? MeshData=null,string? Physics=null,string? Formula=null);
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
    static readonly string[] Models=["cube","pyramid","sphere","cylinder","cone","axes","mesh"];
    public const int MaxJson=64000;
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
                o.Motion is not ("none" or "draw" or "pulse" or "spin" or "bounce" or "flow") ||
                o.Axis is not ("x" or "y" or "z" or "xyz") ||
                o.Cue<0 || o.Cue>64 ||
                (o.Anchor!=null && o.Anchor.Length>128) ||
                (o.MeshData!=null && o.MeshData.Length>48000) ||
                (o.Formula!=null && (o.Formula.Length>128 || SceneImport.EvaluateFormula(o.Formula,0.5) is null && SceneImport.EvaluateFormula(o.Formula,1.0) is null)) ||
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
        "text" or "badge"=>o.Points.Length==1 && !string.IsNullOrWhiteSpace(o.Label),
        "callout"=>o.Points.Length is >=2 and <=4 && !string.IsNullOrWhiteSpace(o.Label),
        "arrow" or "line" or "pen"=>o.Points.Length is >=2 and <=128,
        "polygon"=>o.Points.Length is >=3 and <=128,
        "rect" or "ellipse" or "spotlight" or "plot" or "physics"=>o.Points.Length==2 &&
            Math.Abs(o.Points[0].X-o.Points[1].X)>=.002 && Math.Abs(o.Points[0].Y-o.Points[1].Y)>=.002 &&
            (o.Kind!="plot" || !string.IsNullOrWhiteSpace(o.Formula)),
        _=>IsModel(o.Kind) && o.Points.Length==2 &&
            Math.Abs(o.Points[0].X-o.Points[1].X)>=.02 && Math.Abs(o.Points[0].Y-o.Points[1].Y)>=.02 &&
            (o.Kind!="mesh" || !string.IsNullOrWhiteSpace(o.MeshData))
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
        @"\b(draw|annotate|circle|highlight|spotlight|flowchart|diagram|visualize|walkthrough|3d|arrow|plot|graph|physics|pendulum|projectile|orbit|callout)\b",
        RegexOptions.IgnoreCase|RegexOptions.CultureInvariant);

    public static string? LocalCommand(string request)
    {
        string text=request.Trim().TrimEnd('.','!','?').ToLowerInvariant();
        if(text is "pin drawing" or "keep drawing" or "pin this drawing") return "pin";
        if(text is "unpin drawing" or "unpin this drawing") return "unpin";
        if(text.Contains(" and ",StringComparison.Ordinal)) {
            var parts=text.Split(" and ",StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            if(parts.Length>=2) {
                var resolved=new List<string>(parts.Length);
                foreach(var part in parts) {
                    var single=SingleLocalCommand(part);
                    if(single==null) { resolved.Clear(); break; }
                    resolved.Add(single);
                }
                if(resolved.Count==parts.Length) return string.Join(";",resolved);
            }
        }
        return SingleLocalCommand(text);
    }

    static string? SingleLocalCommand(string text)
    {
        if(text is "undo drawing" or "undo the previous drawing" or "undo annotation") return "undo";
        if(text is "redo drawing" or "redo annotation") return "redo";
        if(text is "clear the screen" or "clear drawing" or "clear annotations") return "clear";
        if(text=="remove all arrows") return "remove arrows";
        if(text is "remove spotlights" or "remove spotlight") return "remove spotlights";
        if(text is "remove text" or "remove labels") return "remove text";
        if(text is "pause drawing" or "pause animation") return "pause";
        if(text is "resume drawing" or "resume animation") return "resume";
        if(text is "replay drawing" or "replay animation") return "replay";
        if(text is "zoom in" or "make it larger" or "make the drawing larger") return "zoom in";
        if(text is "zoom out" or "make it smaller" or "make the drawing smaller") return "zoom out";
        if(text is "show wireframe" or "wireframe mode" or "switch to wireframe" or "switch to wireframe mode") return "wireframe";
        if(text is "show solid" or "solid mode" or "switch to solid" or "switch to solid mode") return "solid";
        if(text is "orthographic view" or "switch to orthographic" or "switch to orthographic view") return "orthographic";
        if(text is "perspective view" or "switch to perspective" or "switch to perspective view") return "perspective";
        if(text is "next step" or "advance walkthrough") return "next step";
        if(text is "previous step" or "back step") return "previous step";
        foreach(var kind in Models.Where(k=>k!="mesh"))
            if(text==$"draw a rotating 3d {kind}" || text==$"draw a rotating {kind}") return "spin "+kind;
        if(text is "demonstrate projectile motion" or "show projectile motion" or "draw projectile physics") return "physics projectile";
        if(text is "demonstrate a pendulum" or "show pendulum" or "draw pendulum physics") return "physics pendulum";
        if(text is "demonstrate a spring" or "show spring physics") return "physics spring";
        if(text is "demonstrate an orbit" or "show orbit physics") return "physics orbit";
        if(text is "demonstrate elastic collision" or "show collision physics") return "physics collision";
        if(Regex.IsMatch(text,@"^rotate (?:the )?(?:model|cube|sphere|pyramid|cylinder|cone|axes|mesh) [0-9]{1,3} degrees(?: (?:around|on) [xyz])?$")) {
            var m=Regex.Match(text,@"([0-9]{1,3}) degrees(?: (?:around|on) ([xyz]))?$");
            return "rotate the model "+m.Groups[1].Value+" degrees"+(m.Groups[2].Success?" around "+m.Groups[2].Value:"");
        }
        if(text.Contains("arrow",StringComparison.Ordinal) && Regex.IsMatch(text,@"^make (?:the|this|that) arrow (?:thicker|thinner|blue|red|green|yellow|purple|white)\b"))
            return text;
        if(text is "move the diagram to the left" or "move the diagram to the right" or "make the background dimmer") return text;
        return null;
    }

    public const string ModelProtocol="""
        Draw with action draw and value as compact JSON {"objects":[{"id":"a","kind":"arrow","points":[{"x":0.3,"y":0.2},{"x":0.5,"y":0.4}]}]}.
        Use normalized coordinates relative to the supplied image, or the visible monitor if no image is needed. Types: arrow, line, pen, polygon,
        rect, ellipse, spotlight, text, badge, callout, plot, physics, cube, sphere, cylinder, cone, pyramid, axes. Text/badge use one point and label.
        Callout uses two points (target, badge) and label. Plot uses two corners and formula (e.g. "sin(x*3)*0.4"). Physics uses two corners and
        physics preset ("projectile","pendulum","spring","orbit","collision"). Rect/ellipse/model/spotlight use opposite corners. Optional color "#RRGGBB",
        width 1–40, opacity 0–1, style solid/dashed/dotted/curved (curved supports 3+ points), motion none/draw/pulse/spin/bounce/flow,
        delay 0–60 seconds, cue 0–64 (speech phrase index to reveal on), doubleHead, fill, axis x/y/z/xyz, orthographic and angle.
        To automatically lay out a graph use {"objects":[],"nodes":[{"id":"n","label":"Start"}],"edges":[{"from":"n","to":"other"}]}. Keep labels short. Draw is one retained scene.
        If explanation follows, propose the drawing before the spoken answer and use cue or delays relative to playback. For a specific visible UI target use its current control ID.
        For walkthroughs, guide one control at a time. Wait for the expected changed title or a newly visible control before advancing.
        """;
}
