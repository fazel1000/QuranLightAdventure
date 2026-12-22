using UnityEngine;
using UnityEngine.UI;

// Tiny batched HUD meshes. All coordinates are in the game's canvas units.
public sealed class JourneyCombatGlyph : MaskableGraphic
{
    internal enum Shape { Lock, Reticle, Hit, Bar, Star, Shield }
    internal Shape shape;
    internal float fraction=1;
    static readonly Color Ink=new Color32(45,24,57,245), Gold=new Color32(255,185,35,255);
    static Vector2 Dir(float degrees) => new Vector2(Mathf.Cos(degrees*Mathf.Deg2Rad),Mathf.Sin(degrees*Mathf.Deg2Rad));
    static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color c)
    {
        Vector2 d=(b-a).normalized;
        Vector2 n=new Vector2(-d.y,d.x)*width*.5f;
        int i=vh.currentVertCount;
        vh.AddVert(a+n,c,Vector2.zero); vh.AddVert(b+n,c,Vector2.zero);
        vh.AddVert(b-n,c,Vector2.zero); vh.AddVert(a-n,c,Vector2.zero);
        vh.AddTriangle(i,i+1,i+2); vh.AddTriangle(i,i+2,i+3);
    }
    static void Badge(VertexHelper vh, int tips, float a, float b, Color c)
    {
        int start=vh.currentVertCount;
        vh.AddVert(Vector3.zero,c,Vector2.zero);
        for(int i=0;i<tips*2;i++)
            vh.AddVert(Dir(90-i*180f/tips)*(i%2==0?a:b),c,Vector2.zero);
        for(int i=0;i<tips*2;i++) vh.AddTriangle(start,start+i+1,start+(i+1)%(tips*2)+1);
    }
    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if(shape==Shape.Bar)
        {
            Line(vh,new Vector2(-61,0),new Vector2(61,0),19,Ink);
            Line(vh,new Vector2(-59,0),new Vector2(59,0),15,Gold);
            Line(vh,new Vector2(-57,0),new Vector2(57,0),11,Ink);
            float end=-57+114*fraction;
            if(fraction>0)
            {
                Line(vh,new Vector2(-57,0),new Vector2(end,0),11,
                    fraction>.3f ? new Color32(47,218,122,255) : new Color32(255,112,68,255));
                Line(vh,new Vector2(-57,3),new Vector2(end,3),3,new Color(1,1,1,.48f));
            }
            return;
        }
        if(shape==Shape.Star || shape==Shape.Shield)
        {
            int tips=shape==Shape.Star?5:4;
            Badge(vh,tips,26,14,Ink);
            Badge(vh,tips,23,11,Gold);
            Badge(vh,tips,17,9,color);
            return;
        }
        for(int pass=0;pass<2;pass++)
        {
            float w=pass==0?8:4;
            Color c=pass==0?Ink:color;
            for(int j=0;j<4;j++)
            {
                float a=j*90;
                if(shape==Shape.Lock)
                {
                    for(int i=0;i<7;i++)
                        Line(vh,Dir(a+18+i*8)*32,Dir(a+26+i*8)*32,w,c);
                    Line(vh,Dir(a)*26,Dir(a)*37,w,c);
                }
                else
                {
                    Vector2 d=Dir(a+(shape==Shape.Hit?45:0));
                    Line(vh,d*10,d*24,w,c);
                }
            }
        }
        if(shape==Shape.Reticle) Badge(vh,4,5,3,color);
    }
}
