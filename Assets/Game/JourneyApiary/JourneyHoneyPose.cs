using UnityEngine;

public sealed partial class JourneyApiary
{
    sealed class HoneyPose
    {
        readonly Transform[] bone=new Transform[(int)HumanBodyBones.LastBone];
        readonly Quaternion[] rest=new Quaternion[(int)HumanBodyBones.LastBone];
        Transform B(HumanBodyBones b)=>bone[(int)b];
        public HoneyPose(Animator model)
        {
            if(!model || !model.isHuman)return;
            foreach(var id in new[]{HumanBodyBones.Head,HumanBodyBones.Spine,
                HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,
                HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftUpperLeg,HumanBodyBones.RightUpperLeg,
                HumanBodyBones.LeftLowerLeg,HumanBodyBones.RightLowerLeg})
            {
                var b=bone[(int)id]=model.GetBoneTransform(id);
                if(b)rest[(int)id]=b.localRotation;
            }
        }
        public void Restore()
        {
            for(int i=0;i<bone.Length;i++)if(bone[i])bone[i].localRotation=rest[i];
        }
        public Vector3 HeadPoint(Vector3 feet)
        {
            var head=B(HumanBodyBones.Head);
            return head?head.position:feet+Vector3.up*1.4f;
        }
        void Bend(HumanBodyBones id,Vector3 axis,float amount)
        {
            Transform b=B(id);
            if(b)b.rotation=Quaternion.AngleAxis(amount,axis)*b.rotation;
        }
        static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
        // Solve the shoulder and elbow triangle against the spoon grip in world space.
        void Reach(Vector3 point,Vector3 pole,float weight)
        {
            Transform a=B(HumanBodyBones.RightUpperArm),b=B(HumanBodyBones.RightLowerArm),c=B(HumanBodyBones.RightHand);
            if(!a || !b || !c || weight<=0)return;
            float x=(a.position-b.position).magnitude,y=(c.position-b.position).magnitude;
            Vector3 axis=point-a.position;
            if(x<.02f || y<.02f || axis.sqrMagnitude<.0001f)return;
            float d=Mathf.Clamp(axis.magnitude,Mathf.Abs(x-y)+.005f,x+y-.002f);
            axis.Normalize();
            float along=(x*x+d*d-y*y)/(2*d);
            Vector3 bend=Vector3.ProjectOnPlane(pole,axis).normalized;
            Vector3 elbow=a.position+axis*along+bend*Mathf.Sqrt(Mathf.Max(0,x*x-along*along));
            Vector3 wrist=a.position+axis*d;
            Quaternion ar=a.localRotation,br=b.localRotation;
            a.rotation=Quaternion.FromToRotation(b.position-a.position,elbow-a.position)*a.rotation;
            b.rotation=Quaternion.FromToRotation(c.position-b.position,wrist-b.position)*b.rotation;
            a.localRotation=Quaternion.Slerp(ar,a.localRotation,weight);
            b.localRotation=Quaternion.Slerp(br,b.localRotation,weight);
        }
        public void Apply(JourneyApiary h)
        {
            Restore();
            Vector3 f=h.player.forward,r=h.player.right,up=Vector3.up;
            if(h.walking)
            {
                float wave=Mathf.Sin(h.walkPhase);
                Bend(HumanBodyBones.LeftUpperLeg,r,24*wave);
                Bend(HumanBodyBones.RightUpperLeg,r,-24*wave);
                Bend(HumanBodyBones.LeftLowerLeg,r,-30*Mathf.Max(0,Mathf.Cos(h.walkPhase)));
                Bend(HumanBodyBones.RightLowerLeg,r,-30*Mathf.Max(0,-Mathf.Cos(h.walkPhase)));
                Bend(HumanBodyBones.RightUpperArm,r,16*wave);
                Bend(HumanBodyBones.LeftUpperArm,r,-16*wave);
                return;
            }
            float t=h.elapsedHoney;
            float scoop=Ease(.03f,.69f,t)*(1-Ease(.86f,1.55f,t));
            float bring=Ease(.79f,1.64f,t)*(1-Ease(2.15f,3.04f,t));
            float take=Ease(.52f,.8f,t)*(1-Ease(2.87f,3.28f,t));
            float reach=Ease(.02f,.62f,t)*(1-Ease(3.04f,3.6f,t));
            Bend(HumanBodyBones.Spine,r,22*scoop+3*bring);
            Bend(HumanBodyBones.Head,r,14*scoop-9*bring+8*Mathf.Sin(Mathf.PI*Ease(3.84f,4.55f,t)));
            Vector3 lip=HeadPoint(h.eater.Feet)+f*.124f+up*.018f;
            Vector3 dip=h.jar.TransformPoint(0,.655f,0)-f*.14f;
            Vector3 target=Vector3.Lerp(dip,lip,bring)+up*(.23f*Mathf.Sin(Mathf.PI*bring));
            Vector3 grip=Vector3.Lerp(dip-f*.18f+r*.12f+up*.21f,lip+f*.205f+r*.14f-up*.14f,bring);
            Reach(grip,r*.66f-up-f*.15f,reach);
            var hand=B(HumanBodyBones.RightHand);
            Vector3 held=hand?hand.position:grip;
            h.RestSpoon();
            if(take>0)
            {
                Vector3 delta=target-held;
                h.spoon.position=Vector3.Lerp(h.spoon.position,held,take);
                if(delta.sqrMagnitude>.001f)
                    h.spoon.rotation=Quaternion.Slerp(h.spoon.rotation,Quaternion.LookRotation(delta),take);
                h.spoon.localScale=Vector3.Lerp(h.spoon.localScale,Vector3.one*Mathf.Clamp(delta.magnitude/.286f,.72f,1.52f),take);
            }
        }
    }
}
