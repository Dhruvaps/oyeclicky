using System.Numerics;

namespace OyeClicky;

public sealed record SceneMesh(Vector3[] Vertices,(int A,int B)[] Edges,int[][] Faces)
{
    public static SceneMesh Create(string kind, string? meshData = null)
    {
        if(kind=="mesh") {
            if(string.IsNullOrWhiteSpace(meshData)) throw new InvalidDataException("Missing 3D mesh data.");
            return meshData.TrimStart().StartsWith('{') ? SceneImport.FromGltf(meshData) : SceneImport.FromObj(meshData);
        }
        if(kind=="axes") return new([Vector3.Zero,Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ],
            [(0,1),(0,2),(0,3)],[]);
        if(kind=="cube") return FromFaces(
            [new(-.65f,-.65f,-.65f),new(.65f,-.65f,-.65f),new(.65f,.65f,-.65f),new(-.65f,.65f,-.65f),
             new(-.65f,-.65f,.65f),new(.65f,-.65f,.65f),new(.65f,.65f,.65f),new(-.65f,.65f,.65f)],
            [[3,2,1,0],[4,5,6,7],[0,1,5,4],[2,3,7,6],[1,2,6,5],[3,0,4,7]]);
        if(kind=="pyramid") return FromFaces(
            [new(-.7f,-.65f,-.7f),new(.7f,-.65f,-.7f),new(.7f,-.65f,.7f),new(-.7f,-.65f,.7f),new(0,.85f,0)],
            [[0,1,2,3],[1,0,4],[2,1,4],[3,2,4],[0,3,4]]);
        if(kind is not ("sphere" or "cone" or "cylinder")) throw new ArgumentException("Unknown 3D primitive.");
        int layers=kind=="sphere"?7:2;
        const int segments=12;
        var vertices=new Vector3[layers*segments];
        var faces=new List<int[]>();
        for(int row=0;row<layers;row++) {
            double latitude=-Math.PI/2+Math.PI*row/(layers-1);
            double radius=kind=="sphere"?.86*Math.Cos(latitude):row==0 || kind=="cylinder"?.72:0;
            double height=kind=="sphere"?.86*Math.Sin(latitude):row==0?-.72:.72;
            for(int col=0;col<segments;col++) {
                double longitude=2*Math.PI*col/segments;
                int index=row*segments+col;
                vertices[index]=new((float)(radius*Math.Cos(longitude)),(float)height,(float)(radius*Math.Sin(longitude)));
                int next=row*segments+(col+1)%segments;
                if(row>0) faces.Add([index,next,next-segments,index-segments]);
            }
        }
        if(kind!="sphere") {
            faces.Add(Enumerable.Range(0,segments).ToArray());
            if(kind=="cylinder") faces.Add(Enumerable.Range(segments,segments).Reverse().ToArray());
        }
        return FromFaces(vertices,[..faces]);
    }

    static SceneMesh FromFaces(Vector3[] vertices,int[][] faces)
    {
        var edges=new HashSet<(int,int)>();
        foreach(var face in faces)
            for(int i=0;i<face.Length;i++) {
                int a=face[i],b=face[(i+1)%face.Length];
                edges.Add((Math.Min(a,b),Math.Max(a,b)));
            }
        return new(vertices,[..edges],faces);
    }

    public static Quaternion Rotation(string axis,double angle)
    {
        var direction=axis switch {"x"=>Vector3.UnitX,"z"=>Vector3.UnitZ,
            "xyz"=>Vector3.Normalize(Vector3.One),_=>Vector3.UnitY};
        return Quaternion.CreateFromAxisAngle(direction,(float)(angle*Math.PI/180));
    }

    public static Vector2 Project(Vector3 point,bool orthographic)
    {
        float scale=orthographic?1:3/(3-point.Z);
        return new(point.X*scale,-point.Y*scale);
    }
}
