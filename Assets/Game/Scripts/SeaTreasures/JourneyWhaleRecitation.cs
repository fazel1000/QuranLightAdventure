using UnityEngine;

public sealed partial class JourneyReef
{
    [Header("Whale recitation")]
    [SerializeField] bool playWhaleRecitation=true;
    [Range(0,1)] [SerializeField] float recitationVolume=.9f;
    [Tooltip("Optional combined reading of 37:142-144. Takes priority over the next three clips.")]
    [SerializeField] AudioClip saffat142To144;
    [SerializeField] AudioClip saffat142, saffat143, saffat144;
    [Tooltip("Only the prayer beginning La ilaha illa anta, through the end of 21:87.")]
    [SerializeField] AudioClip anbiya87Prayer;
    [SerializeField] AudioClip saffat145, saffat146;

    // Times are on the original V4.4 story clock. Only hold a fully visible card.
    static readonly float[] ReadAt={2.1f,7.25f,15.9f,22.1f};
    static readonly float[] HoldAt={6.33f,10.12f,18.02f,25.32f};
    readonly AudioClip[] readings=new AudioClip[6];
    AudioSource reciter;
    int nextCard, nextReading, readingEnd;
    float loadWait, gap, playedFor;
    bool playingVerse;
    float growthClock;

    static AudioClip Reading(AudioClip custom,string id)
    {
        return custom ? custom : Resources.Load<AudioClip>("WhaleRecitation/"+id);
    }
    void PrepareReadings()
    {
        StopReadings();
        growthClock=0;
        if(!playWhaleRecitation || recitationVolume<=0)return;
        readings[0]=Reading(saffat142,"037142");
        readings[1]=Reading(saffat143,"037143");
        readings[2]=Reading(saffat144,"037144");
        if(saffat142To144 || (!saffat142 && !saffat143 && !saffat144))
        {
            var combined=Reading(saffat142To144,"037142-144");
            if(combined)
            {
                readings[0]=combined;
                readings[1]=readings[2]=null;
            }
        }
        readings[3]=Reading(anbiya87Prayer,"021087-Prayer");
        readings[4]=Reading(saffat145,"037145");
        readings[5]=Reading(saffat146,"037146");
        foreach(var clip in readings)
        {
            if(!clip)continue;
            if(clip.loadState==AudioDataLoadState.Unloaded)clip.LoadAudioData();
            if(reciter)continue;
            reciter=gameObject.AddComponent<AudioSource>();
            reciter.playOnAwake=false;
            reciter.loop=false;
            reciter.spatialBlend=0;
            reciter.dopplerLevel=0;
            reciter.priority=8;
        }
        if(reciter)nextCard=0;
    }
    void StopReadings()
    {
        if(reciter){reciter.Stop();reciter.clip=null;}
        nextCard=4;
        nextReading=readingEnd=0;
        playingVerse=false;
        loadWait=gap=playedFor=0;
    }

    void UpdateReading(float dt)
    {
        reciter.volume=recitationVolume;
        if(playingVerse)
        {
            playedFor+=dt;
            if(reciter.isPlaying)return;
            // Give Unity a short start-up window on slower devices.
            if(playedFor<.2f)return;
            playingVerse=false;
            gap=.32f;
        }
        if(gap>0){gap=Mathf.Max(0,gap-dt);return;}
        while(nextReading<readingEnd)
        {
            var clip=readings[nextReading];
            if(!clip){nextReading++;continue;}
            if(clip.loadState!=AudioDataLoadState.Loaded)
            {
                loadWait+=dt;
                if(clip.loadState!=AudioDataLoadState.Failed && loadWait<4)return;
                Debug.LogWarning("Unable to load whale recitation: "+clip.name,this);
                nextReading++;loadWait=0;continue;
            }
            nextReading++;
            reciter.clip=clip;
            reciter.Play();
            playingVerse=true;
            playedFor=loadWait=0;
            return;
        }
    }
    float AdvanceReading(float clock,float dt)
    {
        if(!playWhaleRecitation || recitationVolume<=0 || !reciter)
        {
            if(nextCard<4 || playingVerse || nextReading<readingEnd)StopReadings();
            return clock+dt;
        }
        if(nextCard<4 && clock+dt>=ReadAt[nextCard])
        {
            nextReading=nextCard==0?0:nextCard+2;
            readingEnd=nextCard+3;
            nextCard++;
        }
        if(nextCard==0)return clock+dt;
        if(AudioListener.pause)return clock;
        UpdateReading(dt);
        if(playingVerse || nextReading<readingEnd || gap>0)
            return Mathf.Min(clock+dt,HoldAt[nextCard-1]);
        return clock+dt;
    }
}
