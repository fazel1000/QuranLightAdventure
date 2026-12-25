using UnityEngine;

internal sealed partial class JourneyReefMesh
{
    // Separate lower mandible with a hinge 17% of a body length ahead of the centre.
    public Mesh Whale(bool jaw)
    {
        float[] z={-.425f,-.39f,-.34f,-.27f,-.18f,-.09f,0,.09f,.17f,.23f,.30f,.36f,.41f,.45f,.475f,.49f};
        float[] w={.001f,.022f,.026f,.037f,.057f,.082f,.101f,.114f,.119f,.119f,.113f,.101f,.084f,.059f,.036f,.001f};
        Color blue=new Color(.13f,.27f,.37f), grey=new Color(.32f,.52f,.61f), pearl=new Color(.83f,.88f,.84f);
        Color inside=new Color(.19f,.065f,.095f);
        const int n=40;
        for(int side=0;side<2;side++)
        {
            if(jaw && side==0) continue;
            int start=jaw?8:0, last=!jaw && side==1?8:z.Length-1;
            for(int j=start;j<=last;j++)
            {
                float h=w[j]*(side==1?-.84f:Mathf.Lerp(1.14f,.48f,Mathf.InverseLerp(.1f,.49f,z[j])));
                float depth=z[j]-(jaw? .17f:0);
                for(int i=0;i<=n;i++)
                {
                    float a=i*Mathf.PI/n, y=Mathf.Sin(a);
                    Color c=Color.Lerp(grey,blue,y);
                    if(side==1)
                    {
                        c=Color.Lerp(grey,pearl,Mathf.Clamp01(y*2.25f));
                        if(j>=7 && i%2==0 && y>.23f)c*=.82f;
                    }
                    else c*=.96f+.12f*Mathf.PerlinNoise(i*.72f,j*.81f);
                    int k=Add(new Vector3(w[j]*Mathf.Cos(a),h*y,depth),c);
                    if(j==start || i==0)continue;
                    if(side==0){Face(k-n-2,k-n-1,k);Face(k-n-2,k,k-1);}
                    else {Face(k-n-2,k,k-n-1);Face(k-n-2,k-1,k);}
                }
            }
            // Separate palate faces keep the exterior normals smooth.
            if(jaw || side==0) for(int m=9;m<=last;m++)
            {
                int b=v.Count;
                for(int l=m-1;l<=m;l++) for(int s=-1;s<=1;s+=2)
                    Add(new Vector3(s*w[l],0,z[l]-(jaw? .17f:0)),inside);
                Face(b,b+1,b+2);Face(b+1,b+3,b+2);
            }
        }
        if(!jaw)
        {
            Fin(new Vector3(0,.035f,-.25f),new Vector3(0,.08f,-.115f),new Vector3(0,.112f,-.232f),blue,grey);
            for(int s=-1;s<=1;s+=2)
            {
                Blade(s,true,blue,grey); Blade(s,false,grey,pearl);
                var eye=new Vector3(s*.116f,.009f,.258f);
                Eye(eye,Vector3.one*.011f,blue);
                Eye(eye+Vector3.right*s*.006f,Vector3.one*.008f,new Color(.025f,.04f,.06f));
                Eye(eye+new Vector3(.013f*s,.003f,.002f),Vector3.one*.002f,Color.white);
                for(int i=0;i<6;i++)
                {
                    float a=.36f+i*.42f;
                    Eye(new Vector3(s*.1f*Mathf.Cos(a),.068f*Mathf.Sin(a),.36f),Vector3.one*.004f,grey);
                }
            }
        }
        var mesh=new Mesh{name=jaw?"Whale jaw":"Gentle whale"};
        mesh.SetVertices(v);mesh.SetColors(colors);mesh.SetTriangles(tri,0);mesh.RecalculateNormals();
        mesh.bounds=new Bounds(Vector3.zero,Vector3.one*1.3f);
        return mesh;
    }

    void Blade(int side,bool tail,Color root,Color edge)
    {
        for(int j=0;j<=16;j++)
        {
            float t=j/16f;
            float x=tail? .216f*t:.083f+.22f*t;
            float y=tail? .031f*t*t:-.027f-.097f*t+.021f*t*t;
            float z=tail?-.408f-.108f*t*t:.165f-.27f*t;
            float width=(tail? .057f:.046f)*Mathf.Sqrt(1-t)*(.75f+.65f*Mathf.Sin(t*Mathf.PI));
            for(int i=0;i<12;i++)
            {
                float a=i*Mathf.PI/6;
                int k=Add(new Vector3(side*x,y+width*.19f*Mathf.Sin(a),z+width*Mathf.Cos(a)),Color.Lerp(root,edge,t*t));
                if(j==0)continue;
                int next=i==11?k-11:k+1;
                Face(k-12,next-12,k); Face(next-12,next,k);
            }
        }
    }
}
