using System.Collections.Generic;
using UnityEngine;

public sealed partial class JourneyReef
{
    ShoreVine vine;
    void RemoveVine()
    {
        if(vine==null)return;
        vine.Dispose();
        vine=null;
    }

    void PlantVine()
    {
        RemoveVine();
        var shader=Resources.Load<Shader>("JourneyVine");
        if(!shader || !shader.isSupported){Debug.LogWarning("Missing JourneyVine shader",this);return;}
        // Prefer the far side of the actor, where the stem won't obscure the wake-up.
        Vector3 side=Vector3.Cross(Vector3.up,forward);
        Vector3 root=shore-forward*1.22f-side*.65f;
        for(int i=0;i<10;i++)
        {
            Vector3 p=shore+Quaternion.AngleAxis(i*137.5f,Vector3.up)*(root-shore);
            if(!Physics.Raycast(p+Vector3.up*1.6f,Vector3.down,out var hit,3.2f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            if(hit.rigidbody || hit.normal.y<.78f || hit.transform.IsChildOf(Player) ||
                Mathf.Abs(hit.point.y-shore.y)>.62f || sea.ContainsWaterAt(hit.point+Vector3.up*.05f))continue;
            if(Physics.CheckCapsule(hit.point+Vector3.up*.39f,hit.point+Vector3.up*2.35f,.32f,
                Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))continue;
            root=hit.point;break;
        }
        vine=new ShoreVine(transform,root,shore,shader);
    }

    sealed class ShoreVine
    {
        readonly GameObject plant;
        readonly Mesh mesh;
        readonly Material material;
        readonly Light glow;
        readonly List<Vector3> v=new List<Vector3>(9000);
        readonly List<Color> colors=new List<Color>(9000);
        readonly List<int> indices=new List<int>(46000);
        public Vector3 Root {get;}
        readonly Vector3 toActor;
        float last=-1;
        bool done;
        static readonly Vector3 U=Vector3.up;
        static readonly Color stem=new Color(.17f,.38f,.034f,0);
        static readonly Color vein=new Color(.48f,.73f,.11f,0);
        static readonly Color leaf=new Color(.035f,.29f,.068f,0);
        static readonly Color gold=new Color(1,.71f,.085f,1);

        public ShoreVine(Transform owner,Vector3 root,Vector3 feet,Shader shader)
        {
            Root=root;
            plant=new GameObject("Yaqtin | Shore",typeof(MeshFilter),typeof(MeshRenderer));
            plant.transform.SetParent(owner,false);
            plant.transform.SetPositionAndRotation(root,Quaternion.LookRotation(Vector3.ProjectOnPlane(feet-root,U)));
            toActor=plant.transform.InverseTransformPoint(feet);
            mesh=new Mesh{name="Yaqtin vine, leaves and pollen"};
            mesh.MarkDynamic();
            material=new Material(shader);
            plant.GetComponent<MeshFilter>().sharedMesh=mesh;
            plant.GetComponent<MeshRenderer>().sharedMaterial=material;
            glow=new GameObject("Spring light",typeof(Light)).GetComponent<Light>();
            glow.transform.SetParent(plant.transform,false);
            glow.type=LightType.Point;
            glow.color=new Color(.52f,1,.29f);
            glow.shadows=LightShadows.None;
            glow.range=3.6f;
            glow.intensity=0;
        }
        public void Dispose()
        {
            Object.Destroy(plant);Object.Destroy(mesh);Object.Destroy(material);
        }
        public void Finish()
        {
            if(!done)Grow(8);
        }
        static Vector3 Rad(float angle)=>new Vector3(Mathf.Sin(angle),0,Mathf.Cos(angle));
        static Vector3 StemAt(float u)
        {
            return U*(2.68f*u-.105f)+Rad(8*u)*(.115f*Mathf.Sin(u*3.14f))+
                Vector3.forward*(.99f*u*u*u);
        }
        void Add(Vector3 p,Color c){v.Add(p);colors.Add(c);}
        void Join(int stride,int row,int col)
        {
            if(row==0 || col==0)return;
            int n=v.Count-1;
            indices.Add(n-stride-1);indices.Add(n-stride);indices.Add(n);
            indices.Add(n-stride-1);indices.Add(n);indices.Add(n-1);
        }
        // Extrude the curved vine, petioles and fine curling tendrils.
        void Shoot(float growth,Vector3 origin,Vector3 axis,int mode)
        {
            int rows=mode==0?34:mode==1?7:28;
            Vector3 across=mode==0?Vector3.right:Vector3.Cross(axis,U).normalized;
            Vector3 lastPoint=origin;
            for(int j=0;j<=rows;j++)
            {
                float u=growth*j/rows;
                Vector3 p=mode==0?StemAt(u):origin+axis*u+U*(.18f*Mathf.Sin(u*2.35f));
                if(mode==2)p+=(across*Mathf.Sin(u*17)+U*(1-Mathf.Cos(u*17)))*(.085f*u);
                Vector3 tangent=j==0?(mode==0?U:axis.normalized):(p-lastPoint).normalized;
                Vector3 b=Vector3.Cross(tangent,across).normalized;
                Vector3 a=Vector3.Cross(b,tangent);
                float radius=(mode==0? .062f:mode==1? .023f:.009f)*(1-.64f*u);
                for(int k=0;k<=8;k++)
                {
                    float angle=k*Mathf.PI/4;
                    Add(p+radius*(a*Mathf.Cos(angle)+b*Mathf.Sin(angle)),Color.Lerp(stem,vein,.26f*u+.15f*(k%2)));
                    Join(9,j,k);
                }
                lastPoint=p;
            }
        }
        void Blade(Vector3 basePoint,Vector3 axis,float size,float unfurl,int id)
        {
            Vector3 side=Vector3.Cross(U,axis);
            float roll=1-unfurl;
            for(int j=0;j<=20;j++)
            {
                float u=j/20f;
                float width=.61f*Mathf.Pow(Mathf.Max(0,Mathf.Sin(Mathf.PI*Mathf.Pow(u,.72f))),.67f);
                width*=1+.087f*Mathf.Sin(5*Mathf.PI*u)+.024f*(j%2);
                for(int k=-10;k<=10;k++)
                {
                    float x=k*.1f;
                    float fold=Mathf.Abs(x);
                    float curve=.15f*Mathf.Sin(u*Mathf.PI)-.18f*u*u+.095f*fold*fold;
                    curve+=roll*(u*.72f+fold*width*.55f)+.026f*Mathf.Sin(17*u+id)*fold;
                    float length=u-.19f*fold*Mathf.Sin(Mathf.PI*u);
                    Vector3 p=axis*(length*(1-.55f*roll))+side*(width*x*(1-.83f*roll))+U*curve;
                    float rib=k==0? .88f:Mathf.Pow(Mathf.Abs(Mathf.Cos(15.71f*(u-fold*.19f))),15)*.48f;
                    Color c=Color.Lerp(leaf,vein,Mathf.Clamp01(.13f*u+.11f*fold+rib+.055f*(id%3)));
                    Add(basePoint+p*size*unfurl,c);
                    Join(21,j,k+10);
                }
            }
        }
        void Fruit(Vector3 start,float growth)
        {
            for(int j=0;j<=18;j++)
            {
                float t=j/18f;
                float r=.19f*Mathf.Sin(Mathf.PI*t)*(.83f-.34f*Mathf.Sin(2*Mathf.PI*t));
                for(int k=0;k<=24;k++)
                {
                    float a=k*Mathf.PI/12;
                    float stripe=Mathf.Cos(a*8);
                    Add(start+growth*(Rad(a)*r*(1+.045f*stripe)-U*.54f*t),
                        Color.Lerp(stem,new Color(.74f,.83f,.21f,0),.36f+.24f*stripe+.18f*t));
                    Join(25,j,k);
                }
            }
        }
        void Mote(Vector3 p,float r,Color c)
        {
            for(int i=0;i<=2;i++)for(int k=0;k<=4;k++)
            {
                Add(p+(i==1?Rad(k*Mathf.PI*.5f):U*((i-1)*1.85f))*r,c);
                Join(5,i,k);
            }
        }
        // The story pauses game time. Its own clock drives all growth, light and drifting pollen.
        public void Grow(float t)
        {
            if(done || t-last<.032f)return;
            last=t;
            v.Clear();colors.Clear();indices.Clear();
            float height=Ease(0,3.65f,t);
            if(height>.0001f)Shoot(height,Vector3.zero,U,0);
            for(int i=0;i<11;i++)
            {
                float node=.095f+.089f*i;
                if(height<node)continue;
                float age=t-3.65f*(.5f-Mathf.Sin(Mathf.Asin(1-2*node)/3));
                float reach=Ease(0,.58f,age);
                if(reach<=.001f)continue;
                Vector3 start=StemAt(node);
                Vector3 radial=Rad((i-10)*2.4f);
                Vector3 axis=radial*(.24f+.17f*node)+U*.08f;
                Shoot(reach,start,axis,1);
                Vector3 tip=start+axis*reach+U*(.18f*Mathf.Sin(reach*2.35f));
                float unfold=Ease(.23f,1.58f,age);
                if(unfold>.001f)Blade(tip,radial,.46f+.69f*node,unfold,i);
                if(i%3==1)Shoot(reach,start,Rad(i*2.4f+2)*.54f,2);
                if((i==5 || i==8) && age>1)Fruit(tip,Ease(1,2.25f,age));
            }
            float pulse=Ease(0,.85f,t)*(1-Ease(5.1f,6.8f,t));
            if(pulse>0)
            {
                float heal=Ease(3.15f,4.95f,t);
                glow.transform.localPosition=Vector3.Lerp(StemAt(height),toActor+U,heal);
                glow.intensity=pulse*(1.7f+1.2f*heal+.15f*Mathf.Sin(5*t));
                for(int i=0;i<56;i++)
                {
                    float life=Mathf.Repeat(i*.618f+t*(.38f+.035f*(i%5)),1);
                    float angle=i*2.4f+life*3.4f;
                    Vector3 p=Vector3.Lerp(StemAt(life*height),toActor+U*(life*1.96f),heal);
                    p+=Rad(angle)*(.23f+.45f*life);
                    Mote(p,pulse*(.009f+.004f*(i%4))*Mathf.Sin(Mathf.PI*life),Color.Lerp(gold,new Color(.52f,1,.26f,1),i%2));
                }
            }
            mesh.Clear();
            mesh.SetVertices(v);mesh.SetColors(colors);mesh.SetTriangles(indices,0);mesh.RecalculateNormals();
            mesh.bounds=new Bounds(new Vector3(0,1.55f,.6f),new Vector3(5,4.5f,6));
            if(t>=6.8f)
            {
                done=true;
                glow.enabled=false;
                Object.Destroy(glow.gameObject);
            }
        }
    }
}
