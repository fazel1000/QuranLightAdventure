using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

// Only the half-built variant uses the Hodaart performances.
// The original site retains its authored hands, audio cues and tools.
[DisallowMultipleComponent]
public sealed class TimberCrew : MonoBehaviour
{
    [System.Serializable] public class Performance
    {
        public int actor;
        public Animator animator;
        public AnimationClip wait,walk;
        public Vector3 from,to;
        [System.NonSerialized] public PlayableGraph graph;
        [System.NonSerialized] public AnimationClipPlayable idleClip,walkClip;
        [System.NonSerialized] public AnimationMixerPlayable mixer;
        [System.NonSerialized] public float clock,previous;
        [System.NonSerialized] public bool started;
        [System.NonSerialized] public Vector3 home;
        [System.NonSerialized] public Quaternion facing;

        public void Clear()
        {
            if(graph.IsValid())graph.Destroy();
            started=false;
        }
        void Setup()
        {
            var target=animator.transform;
            home=target.localPosition;facing=target.localRotation;
            graph=PlayableGraph.Create("Shipyard | Hodaart");
            graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
            mixer=AnimationMixerPlayable.Create(graph,2);
            idleClip=AnimationClipPlayable.Create(graph,wait);
            walkClip=AnimationClipPlayable.Create(graph,walk);
            idleClip.SetApplyFootIK(false);walkClip.SetApplyFootIK(false);
            graph.Connect(idleClip,0,mixer,0);graph.Connect(walkClip,0,mixer,1);
            var output=AnimationPlayableOutput.Create(graph,"Crew",animator);
            output.SetSourcePlayable(mixer);
            graph.Play();
        }
        public void Sample(Transform pivot,float t,bool greeting)
        {
            if(!pivot.gameObject.activeInHierarchy || !animator)return;
            if(!graph.IsValid())Setup();
            if(!started){previous=t;clock=actor*.97f;started=true;}
            float dt=Mathf.Clamp(t-previous,0,.12f);
            previous=t;
            if(!greeting)clock+=dt;
            float distance=(to-from).magnitude;
            float weight=0;
            if(distance>.05f)
            {
                float travel=distance/1.38f+.36f;
                float duration=travel+4.3f;
                float u=Mathf.Repeat(clock,2*duration);
                bool reverse=u>=duration;
                if(reverse)u-=duration;
                float time=Mathf.Min(travel,u);
                const float ramp=.36f;
                float covered=time<ramp?.5f*time*time/ramp:time>travel-ramp?
                    travel-ramp-.5f*(travel-time)*(travel-time)/ramp:time-ramp*.5f;
                float progress=Mathf.Clamp01(covered/(travel-ramp));
                pivot.localPosition=Vector3.Lerp(from,to,reverse?1-progress:progress);
                float yaw=to.x>from.x?90:-90;
                float turn=Mathf.SmoothStep(0,1,Mathf.Clamp01((u-travel-2.7f)/1.4f));
                pivot.localRotation=Quaternion.Euler(0,Mathf.Lerp(reverse?-yaw:yaw,reverse?yaw:-yaw,turn),0);
                weight=greeting?0:Mathf.Clamp01(Mathf.Min(time,travel-time)/ramp);
                float stride=Mathf.Max(1.05f,walk.averageSpeed.magnitude*walk.length*animator.transform.localScale.x);
                walkClip.SetTime(progress*distance/stride*walk.length);
            }
            idleClip.SetTime(t+actor*1.17f);
            mixer.SetInputWeight(0,1-weight);mixer.SetInputWeight(1,weight);
            graph.Evaluate(0);
            animator.transform.localPosition=home;
            animator.transform.localRotation=facing;
        }
    }
    public Performance[] cast;
    public bool Owns(int index, Transform root,float t,bool speaking)
    {
        if(index==9)return true;
        foreach(var p in cast)
        {
            if(p.actor!=index)continue;
            if(Application.isPlaying)p.Sample(root,t,speaking);
            return true;
        }
        return false;
    }
    void OnDisable()
    {
        if(cast!=null)foreach(var p in cast)p?.Clear();
    }
}
