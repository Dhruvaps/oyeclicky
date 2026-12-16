using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Xml;

namespace OyeClicky;

public static class SceneExport
{
    public static string Svg(VisualScene scene,int width,int height)
    {
        scene=scene.Validated();
        if(width<=0 || height<=0 || width>16384 || height>16384) throw new ArgumentOutOfRangeException(nameof(width));
        var text=new StringBuilder();
        using(var xml=XmlWriter.Create(text,new XmlWriterSettings{OmitXmlDeclaration=true})) {
            string N(double n)=>n.ToString("0.###",CultureInfo.InvariantCulture);
            string Coord(ScenePoint p)=>N(p.X*width)+","+N(p.Y*height);
            void Attr(string key,string value)=>xml.WriteAttributeString(key,value);
            xml.WriteStartElement("svg","http://www.w3.org/2000/svg");
            Attr("viewBox",$"0 0 {width} {height}");
            foreach(var o in scene.Objects) {
                var p=o.Points[0];
                var q=o.Points[^1];
                if(VisualScene.IsModel(o.Kind)) {
                    var mesh=SceneMesh.Create(o.Kind);
                    var rotation=SceneMesh.Rotation(o.Axis,o.Angle)*SceneMesh.Rotation("x",23);
                    var points=mesh.Vertices.Select(v=>SceneMesh.Project(System.Numerics.Vector3.Transform(v,rotation),o.Orthographic)).ToArray();
                    double size=Math.Min(Math.Abs(q.X-p.X)*width,Math.Abs(q.Y-p.Y)*height)*.47;
                    string Position(int i)=>N((p.X+q.X)*width/2+points[i].X*size)+","+N((p.Y+q.Y)*height/2+points[i].Y*size);
                    xml.WriteStartElement("path");
                    Attr("d",string.Join(" ",mesh.Edges.Select(e=>"M "+Position(e.A)+" L "+Position(e.B))));
                    Attr("stroke",o.Color); Attr("stroke-width",N(o.Width)); Attr("fill","none");
                    Attr("opacity",N(o.Opacity));
                    xml.WriteEndElement();
                    continue;
                }
                if(o.Kind is "rect" or "ellipse" or "spotlight") {
                    var gapX=Math.Abs(p.X-q.X)*width;
                    var gapY=Math.Abs(p.Y-q.Y)*height;
                    xml.WriteStartElement(o.Kind=="ellipse"?"ellipse":o.Kind=="spotlight"?"path":"rect");
                    if(o.Kind=="ellipse") {
                        Attr("cx",N((p.X+q.X)*width/2)); Attr("cy",N((p.Y+q.Y)*height/2));
                        Attr("rx",N(gapX/2)); Attr("ry",N(gapY/2));
                    } else if(o.Kind=="spotlight") {
                        double x=Math.Min(p.X,q.X)*width,y=Math.Min(p.Y,q.Y)*height;
                        Attr("d",$"M0,0 H{width} V{height} H0 Z M{N(x)},{N(y)} h{N(gapX)} v{N(gapY)} h-{N(gapX)} Z");
                        Attr("fill-rule","evenodd");
                    } else {
                        Attr("x",N(Math.Min(p.X,q.X)*width)); Attr("y",N(Math.Min(p.Y,q.Y)*height));
                        Attr("width",N(gapX)); Attr("height",N(gapY)); Attr("rx","8");
                    }
                    Attr("fill",o.Kind=="spotlight"?"#121420":o.Fill?o.Color:"none");
                    Attr("fill-opacity",o.Kind=="spotlight"?".56":".3");
                    Attr("stroke",o.Kind=="spotlight"?"none":o.Color); Attr("stroke-width",N(o.Width));
                    Attr("opacity",N(o.Opacity)); xml.WriteEndElement();
                } else if(o.Kind!="text") {
                    string path="M "+Coord(p);
                    if(o.Style=="curved" && o.Points.Length==3) path+=" Q "+Coord(o.Points[1])+" "+Coord(q);
                    else path+=" L "+string.Join(" ",o.Points.Skip(1).Select(Coord));
                    if(o.Kind=="polygon") path+=" Z";
                    xml.WriteStartElement("path"); Attr("d",path); Attr("fill",o.Fill?o.Color:"none");
                    Attr("stroke",o.Color); Attr("stroke-width",N(o.Width)); Attr("opacity",N(o.Opacity));
                    if(o.Style is "dashed" or "dotted") Attr("stroke-dasharray",N(o.Width*(o.Style=="dotted"?1:4))+" "+N(o.Width*3));
                    xml.WriteEndElement();
                    void Head(ScenePoint from,ScenePoint to) {
                        double a=Math.Atan2((to.Y-from.Y)*height,(to.X-from.X)*width);
                        double size=Math.Max(12,o.Width*3.3);
                        string Wing(double side)=>N(to.X*width-size*Math.Cos(a+side))+","+N(to.Y*height-size*Math.Sin(a+side));
                        xml.WriteStartElement("polygon"); Attr("fill",o.Color);
                        Attr("opacity",N(o.Opacity)); Attr("points",Coord(to)+" "+Wing(.51)+" "+Wing(-.51));
                        xml.WriteEndElement();
                    }
                    if(o.Kind=="arrow") {
                        Head(o.Points[^2],q);
                        if(o.DoubleHead) Head(o.Points[1],p);
                    }
                }
                if(o.Label!=null) {
                    xml.WriteStartElement("text"); Attr("x",N(p.X*width)); Attr("y",N(p.Y*height+14));
                    Attr("font-size","14"); Attr("fill",o.Color);
                    xml.WriteString(o.Label); xml.WriteEndElement();
                }
            }
            xml.WriteEndElement();
        }
        return text.ToString();
    }

    public static string Gltf(VisualScene scene)
    {
        var models=scene.Validated().Objects.Where(o=>VisualScene.IsModel(o.Kind)).ToArray();
        if(models.Length==0) throw new InvalidDataException("The drawing has no 3D objects.");
        using var buffer=new MemoryStream();
        using var data=new BinaryWriter(buffer,Encoding.UTF8,true);
        var views=new List<object>();
        var accessors=new List<object>();
        var meshes=new List<object>();
        var nodes=new List<object>();
        foreach(var o in models) {
            var model=SceneMesh.Create(o.Kind);
            int positionView=views.Count;
            long offset=buffer.Position;
            foreach(var p in model.Vertices) { data.Write(p.X); data.Write(p.Y); data.Write(p.Z); }
            views.Add(new{buffer=0,byteOffset=offset,byteLength=buffer.Position-offset,target=34962});
            int positionAccessor=accessors.Count;
            accessors.Add(new{bufferView=positionView,componentType=5126,count=model.Vertices.Length,type="VEC3",
                min=new[]{model.Vertices.Min(v=>v.X),model.Vertices.Min(v=>v.Y),model.Vertices.Min(v=>v.Z)},
                max=new[]{model.Vertices.Max(v=>v.X),model.Vertices.Max(v=>v.Y),model.Vertices.Max(v=>v.Z)}});
            int indexView=views.Count;
            offset=buffer.Position;
            foreach(var (a,b) in model.Edges) { data.Write((ushort)a); data.Write((ushort)b); }
            views.Add(new{buffer=0,byteOffset=offset,byteLength=buffer.Position-offset,target=34963});
            int indexAccessor=accessors.Count;
            accessors.Add(new{bufferView=indexView,componentType=5123,count=model.Edges.Length*2,type="SCALAR"});
            var orientation=SceneMesh.Rotation(o.Axis,o.Angle);
            nodes.Add(new{name=o.Id,mesh=meshes.Count,rotation=new[]{orientation.X,orientation.Y,orientation.Z,orientation.W}});
            meshes.Add(new{primitives=new[]{new{attributes=new{POSITION=positionAccessor},indices=indexAccessor,mode=1}}});
        }
        return JsonSerializer.Serialize(new{asset=new{version="2.0",generator="OyeClicky"},scene=0,
            scenes=new[]{new{nodes=Enumerable.Range(0,nodes.Count).ToArray()}},nodes,meshes,accessors,bufferViews=views,
            buffers=new[]{new{byteLength=buffer.Length,uri="data:application/octet-stream;base64,"+Convert.ToBase64String(buffer.ToArray())}}});
    }
}
