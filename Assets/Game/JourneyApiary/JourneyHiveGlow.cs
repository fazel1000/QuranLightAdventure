using UnityEngine;
public sealed partial class JourneyApiary
{
    Mesh motes;
    MeshRenderer glints;
    void EmitHoney()
    {
        if(!glints)
        {
            const int count=26;
            Vector3[] v=new Vector3[count*6];
            Color32[] color=new Color32[v.Length];
            int[] tris=new int[count*24];
            for(int i=0;i<count;i++)
            {
                int k=6*i;
                float a=i*2.4f;
                Vector3 p=new Vector3(Mathf.Sin(a),0,Mathf.Cos(a))*(1.03f+.13f*Mathf.Sin(i));
                p.y=.08f+(i%5)*.09f;
                v[k]=p+Vector3.up*.055f;v[k+1]=p-Vector3.up*.055f;
                for(int j=0;j<4;j++)
                {
                    int o=24*i+j*6;
                    v[k+2+j]=p+Quaternion.Euler(0,j*90,0)*Vector3.forward*.022f;
                    tris[o]=k;tris[o+1]=tris[o+4]=k+2+j;
                    tris[o+2]=tris[o+3]=k+2+(j+1)%4;tris[o+5]=k+1;
                }
                for(int j=k;j<k+6;j++)color[j]=new Color32(255,174,31,(byte)(i+4));
            }
            motes=new Mesh{name="Pollen burst",vertices=v,colors32=color,triangles=tris};
            motes.RecalculateNormals();motes.bounds=new Bounds(Vector3.up,Vector3.one*5);
            glints=RenderPart(motes);
            glints.transform.SetParent(hive,false);
        }
        glints.enabled=true;
    }
}
