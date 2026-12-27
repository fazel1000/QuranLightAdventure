using UnityEngine;

public sealed partial class JourneyReef
{
    [Header("Whale wake-up")]
    [Tooltip("Override Whale Shore Point and automatic shore selection.")]
    [SerializeField] private bool useWhaleWakePosition;
    [Tooltip("Exact world coordinates of the player's feet. Choose clear, dry ground. No ground snapping.")]
    [SerializeField] private Vector3 whaleWakePosition;

    bool story, landed, previousControl;
    float elapsed, previousScale;
    Vector3 shore, startFeet, destination, forward, cameraOffset;
    Quaternion cameraRotation;
    Camera storyCamera;
    ShorePose pose;
    Vector3 biteOrigin,biteStep;
    bool healed;

    bool DryGround(Vector3 p)
    {
        if(!Physics.Raycast(p+Vector3.up*2.5f,Vector3.down,out var h,9,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) || h.normal.y<.94f ||
            h.rigidbody || h.transform.IsChildOf(Player) || h.point.y<sea.SurfaceY+.03f)return false;
        Vector3 feet=h.point+Vector3.up*.04f;
        if(Physics.CheckCapsule(feet+Vector3.up*.39f,feet+Vector3.up*1.58f,.34f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return false;
        Vector3 axis=forward*.86f;
        if(Physics.CheckCapsule(feet+Vector3.up*.33f-axis,feet+Vector3.up*.33f+axis,.26f,
            Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore))return false;
        shore=feet;
        return true;
    }
    bool FindShore()
    {
        if(useWhaleWakePosition && float.IsFinite(whaleWakePosition.sqrMagnitude))
        {
            shore=whaleWakePosition;
            forward=whaleShorePoint ? Vector3.ProjectOnPlane(whaleShorePoint.forward,Vector3.up).normalized : Vector3.forward;
            if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
            return true;
        }

        Transform point=whaleShorePoint;
        if(!point)
        {
            var air=Local<JourneyPlayerBreathing>();
            if(air)point=air.drowningRespawnPoint;
        }
        if(!point)
        {
            var g=GameObject.Find("Diving Respawn Point");
            if(g && g.scene==gameObject.scene)point=g.transform;
        }
        forward=point?Vector3.ProjectOnPlane(point.forward,Vector3.up).normalized:Vector3.forward;
        if(forward.sqrMagnitude<.1f)forward=Vector3.forward;
        if(point)
        {
            if(DryGround(point.position))return true;
            for(int i=0;i<16;i++)
                if(DryGround(point.position+Quaternion.AngleAxis(i*137.5f,Vector3.up)*forward*(1+i*.3f)))return true;
        }
        for(int r=4;r<=100;r+=4)for(int i=0;i<12;i++)
        {
            Vector3 dir=Quaternion.AngleAxis(i*30,Vector3.up)*Vector3.forward;
            forward=-dir;
            Vector3 candidate=Player.position+dir*r;
            candidate.y=sea.SurfaceY;
            if(DryGround(candidate))return true;
        }
        return false;
    }

    void BeginStory()
    {
        cooldown=Time.time+6;
        if(!FindShore())
        {
            Debug.LogWarning("Set Whale Shore Point on clear dry ground.",this);
            return;
        }
        EnsureCanvas();
        var actor=swimmer.player;
        startFeet=actor.Feet;
        biteOrigin=whale.position;
        biteStep=whale.forward*Mathf.Clamp(Vector3.Dot(Player.position-Lip,whale.forward)+.65f,0,2.3f);
        if(!Passage(biteOrigin+biteStep,whale.forward))biteStep=Vector3.zero;
        destination=startFeet+Lip+biteStep-Player.position-whale.forward*PullDistance;
        healed=false;
        previousScale=Time.timeScale;
        previousControl=actor.Player.IsControllable;
        storyCamera=Camera.main;
        if(storyCamera)
        {
            cameraOffset=storyCamera.transform.position-startFeet;
            cameraRotation=storyCamera.transform.rotation;
        }
        remaining=elapsed=0;
        landed=false; story=true;
        try
        {
            PrepareReadings();
            actor.Player.IsControllable=false;
            actor.Motion.StopToDirection(1);
            Time.timeScale=0;
            ShowCard(null,0);
            curtain.raycastTarget=true;
        }
        catch { FinishStory(); throw; }
    }

    static float Ease(float a,float b,float t)=>Mathf.SmoothStep(0,1,Mathf.InverseLerp(a,b,t));
    void LateUpdate()
    {
        if(!story)return;
        try
        {
            if(!swimmer || !swimmer.player || swimmer.player.IsDead || !menu || !menu.IsGameplayActive)
            {FinishStory();return;}
            var actor=swimmer.player;
            float dt=Mathf.Min(.08f,Time.unscaledDeltaTime);
            elapsed=AdvanceReading(elapsed,dt);
            float t=elapsed;
            float black=Ease(.72f,1.55f,t)*(1-Ease(10.6f,12,t));
            curtain.color=new Color(0,0,0,black);
            if(t<1.6f)
            {
                whale.position=biteOrigin+biteStep*Ease(0,.88f,t);
                wave.SetVector(Motion,new Vector4(phase+t*1.6f,.118f,0,1));
                bodyRenderer.SetPropertyBlock(wave);
                mandible.localRotation=Quaternion.Euler(30*Mathf.Lerp(open,1,Ease(0,.35f,t))*(1-Ease(1,1.55f,t)),0,0);
                actor.Driver.SetPosition(Vector3.Lerp(startFeet,destination,Ease(.24f,1.4f,t)));
                return;
            }
            if(!landed)
            {
                swimmer.ResetForRespawn();
                actor.Driver.SetPosition(shore);
                actor.Driver.SetRotation(Quaternion.LookRotation(forward));
                actor.Driver.ResetVerticalVelocity();
                actor.Player.IsControllable=false;
                landed=true;
                StartWhaleRest(); // Persist even if the app closes during the shore sequence.
                SetWaterState(false);
                PlantVine();
            }
            if(t<6.85f)ShowCard("Depth",Ease(1.7f,2.1f,t)*(1-Ease(6.4f,6.85f,t)));
            else if(t<10.65f)ShowCard("Prayer",Ease(6.85f,7.25f,t)*(1-Ease(10.2f,10.65f,t)));
            else if(t<15.4f)ShowCard(null,0);
            else if(t<18.65f)ShowCard("Shore",Ease(15.4f,15.9f,t)*(1-Ease(18.1f,18.65f,t)),.81f);
            else if(t<21.6f)ShowCard(null,0);
            else ShowCard("Vine",Ease(21.6f,22.1f,t)*(1-Ease(25.4f,26,t)),.76f);
            // Let the plant blossom naturally even during a long verse.
            if(t>=16.2f && !AudioListener.pause)growthClock+=dt;
            if(growthClock>0 && vine!=null)vine.Grow(growthClock);
            if(growthClock>=4.65f && !healed)
            {
                healed=true;
                var combat=Local<JourneyPlayerCombat>();
                if(combat && combat.player==actor)combat.RestoreAtVine();
            }
            if(t>9.8f)
            {
                if(pose==null)pose=new ShorePose(actor.Animim.Animator,shore,forward);
                pose.Apply(t-12);
                FrameShore(t);
            }
            if(t>=26f)FinishStory();
        }
        catch { FinishStory(); throw; }
    }
    void FrameShore(float t)
    {
        if(!storyCamera)return;
        Vector3 right=Vector3.Cross(Vector3.up,forward);
        Vector3 focus=shore+Vector3.up*Mathf.Lerp(.38f,1, Ease(12,15.7f,t));
        Vector3 arm=right*3.35f+forward*1.45f+Vector3.up*1.42f;
        float reveal=Ease(15.7f,19.6f,t);
        if(vine!=null)focus+=Vector3.ProjectOnPlane(vine.Root-shore,Vector3.up)*(.34f*reveal);
        focus+=Vector3.up*.32f*reveal;
        arm*=1+.32f*reveal;
        float blend=Ease(23.85f,26f,t);
        Vector3 pos=Vector3.Lerp(focus+arm,shore+cameraOffset,blend);
        Quaternion rot=Quaternion.Slerp(Quaternion.LookRotation(-arm),cameraRotation,blend);
        if(Physics.Linecast(focus,pos,out var hit,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore)
            && !hit.transform.IsChildOf(Player))pos=hit.point+hit.normal*.18f;
        storyCamera.transform.SetPositionAndRotation(pos,rot);
    }
    void FinishStory()
    {
        if(overlay)overlay.gameObject.SetActive(false);
        if(!story)return;
        story=false;
        Time.timeScale=previousScale;
        StopReadings();
        cooldown=Time.time;
        if(curtain)curtain.raycastTarget=false;
        if(swimmer && swimmer.player)
        {
            var actor=swimmer.player;
            actor.Player.IsControllable=previousControl;
            if(!landed && !actor.IsDead)actor.Driver.SetPosition(startFeet);
        }
        if(pose!=null)pose.Restore();
        pose=null;
        if(vine!=null)vine.Finish();
        if(landed)StartWhaleRest(); // Give the player a full 30 minutes after control returns.
    }

    // Drive actual bones without replacing the current outfit, avatar or controller.
    sealed class ShorePose
    {
        readonly Transform[] bones=new Transform[(int)HumanBodyBones.LastBone];
        readonly Quaternion[] rest=new Quaternion[(int)HumanBodyBones.LastBone];
        readonly Vector3 origin,f,r,localHip;
        readonly Transform hips;
        readonly float height;
        readonly Vector3 up=Vector3.up;
        Transform Bone(HumanBodyBones id)=>bones[(int)id];
        public ShorePose(Animator animator,Vector3 ground,Vector3 facing)
        {
            if(!animator || !animator.isHuman)return;
            origin=ground; f=facing; r=Vector3.Cross(up,f);
            for(int i=0;i<bones.Length;i++)
            {
                var b=bones[i]=animator.GetBoneTransform((HumanBodyBones)i);
                if(b)rest[i]=b.localRotation;
            }
            hips=Bone(HumanBodyBones.Hips);
            if(!hips)return;
            localHip=hips.localPosition;
            Transform a=Bone(HumanBodyBones.LeftUpperLeg),b1=Bone(HumanBodyBones.LeftLowerLeg),c=Bone(HumanBodyBones.LeftFoot);
            height=Mathf.Clamp(Vector3.Distance(a.position,b1.position)+Vector3.Distance(b1.position,c.position)+.08f,.48f,1.3f);
        }
        public void Restore()
        {
            if(!hips)return;
            hips.localPosition=localHip;
            for(int i=0;i<bones.Length;i++)if(bones[i])bones[i].localRotation=rest[i];
        }
        void Aim(HumanBodyBones a,HumanBodyBones b,Vector3 direction)
        {
            Transform x=Bone(a),y=Bone(b);
            if(x && y)x.rotation=Quaternion.FromToRotation(y.position-x.position,direction)*x.rotation;
        }
        public void Apply(float t)
        {
            if(!hips)return;
            Restore();
            if(t>4.2f)return;
            float sit=Ease(.3f,2.15f,t),bend=Ease(1,2.6f,t),rise=Ease(2.4f,3.95f,t);
            float lean=Mathf.Lerp(-88,26,sit)*(1-rise);
            hips.position=origin+height*(up*Mathf.Lerp(.205f+.15f*bend,1,rise)-f*.19f*(1-rise));
            Vector3 across=Bone(HumanBodyBones.RightUpperLeg).position-Bone(HumanBodyBones.LeftUpperLeg).position;
            hips.rotation=Quaternion.FromToRotation(across,r)*hips.rotation;
            Aim(HumanBodyBones.Hips,HumanBodyBones.Spine,Quaternion.AngleAxis(lean,r)*up);
            if(Bone(HumanBodyBones.Head))Bone(HumanBodyBones.Head).rotation=
                Quaternion.AngleAxis(12*Ease(0,1,t)*(1-rise),r)*Bone(HumanBodyBones.Head).rotation;
            for(int s=-1;s<=1;s+=2)
            {
                bool l=s<0;
                var thigh=l?HumanBodyBones.LeftUpperLeg:HumanBodyBones.RightUpperLeg;
                var knee=l?HumanBodyBones.LeftLowerLeg:HumanBodyBones.RightLowerLeg;
                var foot=l?HumanBodyBones.LeftFoot:HumanBodyBones.RightFoot;
                var arm=l?HumanBodyBones.LeftUpperArm:HumanBodyBones.RightUpperArm;
                var elbow=l?HumanBodyBones.LeftLowerArm:HumanBodyBones.RightLowerArm;
                var hand=l?HumanBodyBones.LeftHand:HumanBodyBones.RightHand;
                float flex=bend*(.8f+.14f*s);
                Aim(thigh,knee,Vector3.Slerp(f+r*s*.13f+up*flex,-up,rise));
                Aim(knee,foot,Vector3.Slerp(f-up*.16f,-up-f*.19f,Mathf.Clamp01(flex+rise)));
                Aim(arm,elbow,Vector3.Slerp(f+r*s*.43f-up*.21f,-up+r*s*.36f,sit));
                Aim(elbow,hand,Vector3.Slerp(f-up*.1f,-up+f*.36f,sit));
            }
            float release=Ease(3.3f,4.2f,t);
            hips.localPosition=Vector3.Lerp(hips.localPosition,localHip,release);
            for(int i=0;i<bones.Length;i++)if(bones[i])
                bones[i].localRotation=Quaternion.Slerp(bones[i].localRotation,rest[i],release);
        }
    }
}
