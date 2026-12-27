using UnityEngine;

[DisallowMultipleComponent]
public sealed class JourneyEmberwing : MonoBehaviour
{
    [Header("Flight volume centred at edit-time position")]
    [Min(2)] public float radius = 9;
    [Range(0,3)] public float verticalRange = 1.2f;
    [Min(.5f)] public float speed = 3.6f;
    [Min(5)] public float sleepBeyond = 50;
    [Header("Attack")]
    [Tooltip("Base reaction distance; the game adds 2 metres to this value, including existing scene Emberwings.")]
    [Min(2)] public float engage = 13;
    public float EngagementRadius => engage + 2f;
    [Min(.4f)] public float warning = 1.1f;
    [Min(.5f)] public float cooldown = 3.4f;
    [Min(1)] public float fireSpeed = 8;
    [Min(1)] public int damage = 8;
    public AudioClip chargeSound, launchSound, impactSound;
    [Header("Generated rig")]
    public Transform body, left, right, tail, beak, spark, fire;
    public TrailRenderer trail;
    public ParticleSystem burst;
    public Renderer core;
    JourneySkeletonEnemy enemy;
    JourneyPlayerCombat player;
    Vector3 home, goal, velocity, shot, shotPosition, aim;
    float clock, reload, wind, rangeLeft, nextSight, fade, flash, direction;
    bool charging, visible, dying, returning;
    MaterialPropertyBlock block;
    readonly RaycastHit[] hits = new RaycastHit[32];
    static readonly int Glow = Shader.PropertyToID("_Flash");

    void Start()
    {
        enemy = GetComponent<JourneySkeletonEnemy>();
        player = enemy.playerCombat;
        if (!player) player = FindFirstObjectByType<JourneyPlayerCombat>();
        if (!player) { Debug.LogError("Emberwing needs JourneyPlayerCombat.",this); enabled=false; return; }
        home = transform.position;
        block = new MaterialPropertyBlock();
        direction = Random.value < .5f ? -1 : 1;
        clock = Random.value * 8;
        PickGoal();
        ResetAttack();
        player.onRespawn.AddListener(ResetAttack);
        enemy.onDeath.AddListener(Defeat);
    }
    void OnDestroy()
    {
        if (player) player.onRespawn.RemoveListener(ResetAttack);
        if (enemy) enemy.onDeath.RemoveListener(Defeat);
    }
    void ResetAttack()
    {
        returning = charging = visible = false;
        reload = 1.5f;
        rangeLeft = nextSight = wind = 0;
        spark.gameObject.SetActive(false);
        fire.gameObject.SetActive(false);
        trail.Clear();
    }
    void Sound(AudioClip clip,int cue)
    {
        if (player.Hud) player.Hud.BirdSound(enemy.effectsSource,clip,cue);
        else if (clip && enemy.effectsSource) enemy.effectsSource.PlayOneShot(clip);
    }
    void Defeat()
    {
        if (dying) return;
        dying = true;
        ResetAttack();
        Burst(transform.position);
    }
    void Burst(Vector3 at)
    {
        burst.transform.position = at;
        burst.Play();
    }
    void PickGoal()
    {
        Vector3 flat = transform.position-home;
        float a = Mathf.Atan2(flat.z,flat.x) + direction*Random.Range(.75f,1.65f);
        goal = home + new Vector3(Mathf.Cos(a),0,Mathf.Sin(a))*Random.Range(.48f,1f)*radius
            + Vector3.up*Random.Range(-verticalRange,verticalRange);
    }
    void Update()
    {
        if (JourneyPerformanceMonitor.EnemiesPaused) return;
        if (!player || !player.WorldGameplayActive) return;
        float dt = Time.deltaTime;
        if (dt <= 0) return;
        if (dying)
        {
            fade += dt;
            body.localScale = Vector3.one*(1-Mathf.SmoothStep(0,1,fade/.55f));
            body.Rotate(0,420*dt,0);
            body.localPosition += Vector3.up*dt;
            if (fade>1.3f) gameObject.SetActive(false);
            return;
        }
        Vector3 observerPosition = JourneyRideSession.TryGetObserverPosition(out Vector3 ridePosition)
            ? ridePosition : player.HitPoint;
        float dist = Vector3.Distance(transform.position, observerPosition);
        if (dist > (charging || rangeLeft > 0f ? sleepBeyond : JourneyGraphicsSettings.Limit(sleepBeyond, 40f)))
        {
            if (charging || rangeLeft>0) ResetAttack();
            return;
        }
        if (!player.GameplayActive)
        {
            // Passenger combat is disabled; the nearby bird's normal flight
            // animation and wandering must not be frozen with it.
            if (JourneyRideSession.IsOccupied)
            {
                if (charging || rangeLeft > 0) ResetAttack();
                clock += dt;
                Fly(dt);
            }
            return;
        }
        clock += dt;
        reload -= dt;
        nextSight -= dt;
        if (rangeLeft>0) AdvanceFire(dt);
        if (dying) return;
        if (nextSight<=0)
        {
            nextSight=.15f;
            visible = dist<=EngagementRadius && ClearShot();
        }
        if (!charging && visible && reload<=0 && rangeLeft<=0)
        {
            charging = true;
            wind = 0;
            spark.gameObject.SetActive(true);
            Sound(chargeSound,0);
        }
        if (charging)
        {
            if (!visible || dist>EngagementRadius+1) { ResetAttack(); return; }
            wind += dt;
            float t = Mathf.Clamp01(wind/warning);
            spark.localScale = Vector3.one*(.05f+.2f*t+.02f*Mathf.Sin(34*clock));
            if (t<.75f || wind<=dt) aim=player.HitPoint;
            if (t>=1)
            {
                if (ClearShot())
                {
                    returning=false;
                    trail.startColor=new Color(1,.75f,.07f);
                    trail.endColor=new Color(1,.04f,.02f);
                    shotPosition = fire.position = beak.position;
                    shot = (aim-fire.position).normalized;
                    rangeLeft = EngagementRadius+4;
                    fire.gameObject.SetActive(true);
                    trail.Clear();
                    flash=.115f;
                    Sound(launchSound,1);
                }
                spark.gameObject.SetActive(false);
                charging=false;
                reload=cooldown;
                PickGoal();
            }
        }
        Fly(dt);
        if (rangeLeft>0)
        {
            fire.position=shotPosition;
            if(shot.sqrMagnitude>.01f) fire.rotation=Quaternion.LookRotation(shot);
        }
    }
    bool ClearShot()
    {
        return player.HasClearLine(transform.position,beak.position,transform) &&
               player.HasClearLine(beak.position,player.HitPoint,transform) &&
               !Physics.CheckSphere(beak.position,.16f,~0,QueryTriggerInteraction.Ignore);
    }
    void Fly(float dt)
    {
        Vector3 delta=goal-transform.position;
        if (delta.sqrMagnitude<1) { PickGoal(); delta=goal-transform.position; }
        Vector3 desired=charging ? Vector3.zero : delta.normalized*speed;
        velocity=Vector3.MoveTowards(velocity,desired,dt*speed*2.7f);
        Vector3 next=transform.position+velocity*dt;
        Vector3 offset=next-home;
        float y=Mathf.Clamp(offset.y,-verticalRange,verticalRange);
        offset.y=0;
        next=home+Vector3.ClampMagnitude(offset,radius)+Vector3.up*y;
        Vector3 step=next-transform.position;
        if (step.sqrMagnitude>.000001f && Sweep(transform.position,step.normalized,step.magnitude,.64f,false,out _))
        {
            velocity=Vector3.zero;
            direction=-direction;
            PickGoal();
        }
        else transform.position=next;
        Vector3 look=charging ? player.HitPoint-transform.position : velocity;
        if (look.sqrMagnitude>.01f)
        {
            look.y=Mathf.Clamp(look.y,-.75f*look.magnitude,.75f*look.magnitude);
            transform.rotation=Quaternion.RotateTowards(transform.rotation,Quaternion.LookRotation(look),dt*250);
        }
        float beat=clock*12;
        float flap=Mathf.Sin(beat)*(charging?49:37)+8;
        left.localRotation=Quaternion.Euler(0,0,-flap);
        right.localRotation=Quaternion.Euler(0,0,flap);
        tail.localRotation=Quaternion.Euler(12+9*Mathf.Sin(beat-.8f),0,0);
        body.localPosition=Vector3.up*(.065f*Mathf.Cos(beat));
        body.localRotation=Quaternion.Euler(-flash*90,0,-18*Vector3.Dot(transform.right,desired)/speed);
        if (flash>0)
        {
            flash=Mathf.Max(0,flash-dt);
            block.SetFloat(Glow,flash*5);
            core.SetPropertyBlock(block);
        }
    }
    bool Sweep(Vector3 origin,Vector3 dir,float distance,float r,bool projectile,out RaycastHit closest)
    {
        int n=Physics.SphereCastNonAlloc(origin,r,dir,hits,distance,~0,QueryTriggerInteraction.Ignore);
        closest=default;
        float best=float.PositiveInfinity;
        for(int i=0;i<n;i++)
        {
            Transform tr=hits[i].collider.transform;
            if(tr.IsChildOf(transform) || (!projectile && tr.IsChildOf(player.PlayerTransform))) continue;
            if(hits[i].distance>=best) continue;
            best=hits[i].distance;
            closest=hits[i];
        }
        if (n==hits.Length) { closest=default; return true; }
        return best<float.PositiveInfinity;
    }
    void AdvanceFire(float dt)
    {
        if (returning)
        {
            // Track the original attacker, but hit scenery before dealing damage.
            Vector3 back=transform.position-shotPosition;
            float distance=back.magnitude;
            shot=back.normalized;
            float move=Mathf.Min(distance,Mathf.Min(rangeLeft,fireSpeed*1.65f*dt));
            bool blocked=move>.0001f && Sweep(shotPosition,shot,move,.16f,false,out _);
            if (!blocked) shotPosition+=shot*move;
            rangeLeft-=move;
            if (!blocked && distance-move>.73f && rangeLeft>0) return;
            returning=false;
            fire.gameObject.SetActive(false);
            Burst(shotPosition);
            rangeLeft=0;
            if (!blocked && distance-move<=.73f) enemy.ReceiveBallHit(player,true);
            return;
        }
        float step=Mathf.Min(rangeLeft,fireSpeed*dt);
        Vector3 origin=shotPosition;
        bool obstacle=Sweep(origin,shot,step,.16f,true,out var hit);
        float travel=obstacle?hit.distance:step;
        Vector3 toPlayer=player.HitPoint-origin;
        float along=Mathf.Clamp(Vector3.Dot(toPlayer,shot),0,travel);
        bool contact=obstacle && hit.collider && hit.collider.transform.IsChildOf(player.PlayerTransform);
        if (!obstacle && (toPlayer-shot*along).sqrMagnitude<.42f*.42f) {contact=true;travel=along;}
        shotPosition=fire.position=origin+shot*travel;
        rangeLeft-=travel;
        if (!contact && !obstacle && rangeLeft>0) return;
        bool guard=contact && player.ShieldActive && Vector3.Dot(player.playerAnimator.transform.forward,-shot)>.15f;
        if (guard && player.PerfectGuard)
        {
            returning=true;
            rangeLeft=EngagementRadius*2+5;
            Burst(shotPosition);
            trail.Clear();
            trail.startColor=Color.white;
            trail.endColor=Color.cyan;
            player.NotifyShieldBlock();
            if (player.Hud) player.Hud.Reflect(shotPosition);
            return;
        }
        rangeLeft=0;
        fire.gameObject.SetActive(false);
        Burst(fire.position);
        Sound(impactSound,2);
        if (!contact) return;
        if (guard)
            player.NotifyShieldBlock();
        else player.TakeDamage(damage);
    }
    void OnDrawGizmosSelected()
    {
        Vector3 center=Application.isPlaying && enemy ? home : transform.position;
        Gizmos.color=Color.cyan;
        foreach(float y in new[]{-verticalRange,verticalRange})
        {
            Vector3 p=center+Vector3.up*y;
            for(int i=0;i<48;i++)
                Gizmos.DrawLine(p+Quaternion.Euler(0,i*7.5f,0)*Vector3.right*radius,
                    p+Quaternion.Euler(0,(i+1)*7.5f,0)*Vector3.right*radius);
        }
        Gizmos.color=new Color(1,.38f,.06f,.7f);
        Gizmos.DrawWireSphere(transform.position,EngagementRadius);
    }
}
