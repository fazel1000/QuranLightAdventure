using System.Collections.Generic;
using UnityEngine;

// +Z is the nose. Vertices are expressed in body lengths.
internal sealed partial class JourneyReefMesh
{
    readonly List<Vector3> v = new List<Vector3>();
    readonly List<Color> colors = new List<Color>();
    readonly List<int> tri = new List<int>();
    int Add(Vector3 p, Color c) { v.Add(p); colors.Add(c.linear); return v.Count-1; }
    void Face(int a,int b,int c) { tri.Add(a);tri.Add(b);tri.Add(c); }
    void Fin(Vector3 a, Vector3 b, Vector3 c, Color root, Color tip)
    {
        int i=Add(a,root); Add(b,root); Add(c,tip);
        Face(i,i+1,i+2);
    }
    void Eye(Vector3 o, Vector3 size, Color c)
    {
        for(int j=0;j<=6;j++)
        {
            float lat=(j/6f-.5f)*Mathf.PI;
            for(int i=0;i<10;i++)
            {
                float a=i*Mathf.PI*.2f;
                int k=Add(o+Vector3.Scale(size,new Vector3(Mathf.Cos(a)*Mathf.Cos(lat),Mathf.Sin(lat),Mathf.Sin(a)*Mathf.Cos(lat))),c);
                if(j==0) continue;
                int next=i==9?k-9:k+1;
                Face(k-10,k,next); Face(k-10,next,next-10);
            }
        }
    }
    public Mesh Build(int type)
    {
        bool shark=type==2;
        Color back=shark?new Color(.11f,.24f,.34f):type==0?new Color(.03f,.29f,.64f):new Color(.89f,.21f,.045f);
        Color flank=shark?new Color(.43f,.61f,.69f):type==0?new Color(.05f,.85f,.83f):new Color(1,.64f,.09f);
        Color belly=new Color(.89f,.97f,.91f);
        Color fin=shark?back:new Color(1,.67f,.075f);
        float[] z={-.39f,-.33f,-.26f,-.17f,-.09f,0,.07f,.13f,.18f,.23f,.28f,.32f,.36f,.39f,.42f,.45f,.47f};
        float[] width={.006f,.022f,.035f,.05f,.068f,.082f,.09f,.096f,.098f,.096f,.09f,.082f,.073f,.063f,.048f,.028f,.002f};
        float high=shark?1.04f:1.92f;
        const int sides=16;
        for(int j=0;j<z.Length;j++)
        for(int i=0;i<sides;i++)
        {
            float angle=i*2*Mathf.PI/sides, y=Mathf.Sin(angle), x=Mathf.Cos(angle);
            float w=width[j];
            Color c=Color.Lerp(flank,back,Mathf.SmoothStep(0,1,Mathf.Clamp01(y*1.3f)));
            c=Color.Lerp(c,belly,Mathf.Clamp01((-y-.13f)*2.25f));
            if(!shark && (j==3 || j==6 || j==9) && y>-.42f) c=Color.Lerp(c,type==0?back:belly,.88f);
            if(shark && i%8==0 && j>=13) c=back;
            int k=Add(new Vector3(w*x,w*y*high,z[j]),c);
            if(j==0) continue;
            int next=i==sides-1?k-sides+1:k+1;
            Face(k-sides,next-sides,k); Face(k,next-sides,next);
        }
        for(int i=1;i<sides-1;i++)
        {
            Face(0,i+1,i);int k=v.Count-sides;Face(k,k+i,k+i+1);
        }
        // Swept dorsal, rear stabilizer and two tails with different lobe lengths.
        Fin(new Vector3(0,.044f,-.12f),new Vector3(0,.08f*high,.14f),new Vector3(0,shark? 0.242f:.258f,-.105f),back,fin);
        Fin(new Vector3(0,.02f,-.29f),new Vector3(0,.04f,-.19f),new Vector3(0,.084f,-.29f),back,fin);
        for(int s=-1;s<=1;s+=2)
        {
            Fin(new Vector3(0,0,-.432f),new Vector3(0,s*.019f,-.30f),new Vector3(0,s*(shark && s<0? 0.114f:.171f),-.53f),flank,fin);
            Fin(new Vector3(.065f*s,-.028f,.2f),new Vector3(.05f*s,-.035f,.01f),new Vector3((shark? 0.286f:.182f)*s,-.085f,-.101f),flank,back);
            Fin(new Vector3(.045f*s,-.035f,-.08f),new Vector3(0,-.032f,-.20f),new Vector3(.098f*s,-.088f,-.22f),flank,fin);
            float r=shark? 0.014f:.028f;
            Vector3 eye=new Vector3(.071f*s,.017f,.355f);
            Eye(eye,Vector3.one*r,belly);
            Eye(eye+new Vector3(s*r*.54f,0,r*.22f),Vector3.one*r*.8f,new Color(.01f,.04f,.08f));
            Eye(eye+new Vector3(s*r*1.22f,r*.32f,r*.36f),Vector3.one*r*.2f,Color.white);
            if(shark) for(int j=0;j<5;j++)
            {
                float a=.16f+j*.015f;
                Fin(new Vector3(.099f*s,0,a),new Vector3(.098f*s,0,a+.007f),new Vector3(.089f*s,.046f,a-.009f),back,back);
                Fin(new Vector3(.099f*s,0,a),new Vector3(.098f*s,0,a+.007f),new Vector3(.093f*s,-.03f,a+.003f),back,back);
            }
        }
        var mesh=new Mesh {name=shark?"Reef shark":"Butterfly fish"};
        mesh.SetVertices(v);mesh.SetColors(colors);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();
        mesh.bounds=new Bounds(Vector3.zero,new Vector3(1.2f,.65f,1.2f));
        return mesh;
    }
}
