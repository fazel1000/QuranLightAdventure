using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent, RequireComponent(typeof(Rigidbody))]
public sealed class JourneyVehicle : MonoBehaviour
{
    [Serializable] public sealed class Wheel
    {
        public WheelCollider collider;
        public Transform visual;
        public bool steering;
        [NonSerialized] public Quaternion rotationOffset;
        [NonSerialized] public Vector3 pivotFromCenter;
    }
    public Wheel[] wheels = new Wheel[4];
    public Transform driverSeat, exitPoint, cameraTarget;
    public BoxCollider bodyCollider;
    [Header("Independent wheel suspension")]
    public bool tuneSuspension = true;
    [Range(0.1f, 0.8f)] public float suspensionTravel = 0.35f;
    [Range(1f, 4f)] public float suspensionFrequency = 2f;
    [Range(0.2f, 1.5f)] public float suspensionDampingRatio = 0.85f;
    [Range(0f, 1f)] public float suspensionTargetPosition = 0.5f;
    [Header("Unoccupied push resistance")]
    [Range(1f, 4f)] public float parkedMassMultiplier = 1.5f;
    [Min(0f)] public float parkedResistance = 5f;
    [Min(1f)] public float parkingBrakeMultiplier = 1.5f;
    private float drivingMass;
    private bool parkingApplied;
    [Header("Driving")]
    [Min(1f)] public float motorTorque = 1200f;
    [Min(1f)] public float brakeTorque = 3000f;
    [Min(1f)] public float maxSpeedKph = 60f;
    [Range(5f, 45f)] public float steeringAngle = 28f;
    [Min(1f)] public float steeringResponse = 90f;
    public Vector3 centerOfMass = new Vector3(0f, 0.4f, 0f);
    [Header("Reverse - release brake after stopping, then press again")]
    [Min(1f)] public float reverseMaxSpeedKph = 15f;
    [Range(0.1f, 1f)] public float reverseTorqueMultiplier = 0.6f;
    [Range(0.05f, 1f)] public float reverseEngageSpeedKph = 0.5f;
    private bool reversePedal;
    private float effectiveThrottle, effectiveBrake;
    public bool IsReversing => reversePedal && IsOccupied && !frozen;
    [Header("Coasting - torque per wheel")]
    [Min(0f)] public float coastBrakeTorque = 85f;
    [Min(0f)] public float coastBrakeResponse = 180f;
    public float Throttle01 => IsOccupied && !frozen ? effectiveThrottle : 0f;
    public float Brake01 => IsOccupied && !frozen ? effectiveBrake : 0f;
    public bool EffectsActive => Ready && IsOccupied && !frozen && !IsInWater && isActiveAndEnabled && Time.timeScale > 0f;
    public bool IsBoosting { get; private set; }
    private float coastingTorque;
    [Header("Nitro")]
    [Min(1f)] public float nitroMultiplier = 1.6f;
    [Min(0.1f)] public float nitroSeconds = 3f;
    [Min(0f)] public float nitroRechargePerSecond = 0.6f;
    [Min(0.1f)] public float nitroBurstDuration = 1.2f;
    [Min(0f)] public float nitroAcceleration = 12f;
    [Min(0f)] public float nitroCooldown = 3f;
    private float nitroBurstRemaining, nextNitroAt;
    private bool nitroRequested;
    public void RequestNitro()
    {
        if (EffectsActive && Body != null && !Body.isKinematic) nitroRequested = true;
    }
    private void CancelNitro()
    {
        nitroRequested = false; nitroBurstRemaining = 0f; IsBoosting = false;
    }
    [Header("Water and recovery")]
    [Min(0.1f)] public float tiltedExitDelay = 2.5f;
    [Min(0.01f)] public float stationarySpeed = 0.25f; // m/s
    [Min(0.01f)] public float stationaryAngularSpeed = 0.18f; // rad/s
    [Range(0f, 1f)] public float uprightDot = 0.65f;
    [Min(0.2f)] public float underwaterSinkSpeed = 1.4f;
    [Min(0f)] public float underwaterHorizontalDrag = 2.2f;
    [Min(0f)] public float underwaterAngularDrag = 3f;
    private float stationaryTime;
    public JourneyWaterVolume CurrentWater { get; private set; }
    public bool IsInWater => CurrentWater != null;
    public bool IsTilted => Vector3.Dot(transform.up, Vector3.up) < uprightDot;
    public bool CanExit(float maximumSpeedKph)
    {
        if (!Ready || Body == null || !IsOccupied) return false;
        if (IsInWater) return true;
        if (IsTilted) return stationaryTime >= tiltedExitDelay;
        return SpeedKph <= maximumSpeedKph &&
            Body.angularVelocity.sqrMagnitude <= stationaryAngularSpeed * stationaryAngularSpeed;
    }
    [Header("Camera")]
    [Min(1f)] public float cameraDistance = 5f;
    [Min(0.1f)] public float cameraHeight = 2f;
    [Header("Optional sound")]
    public AudioSource engineSource;
    public AudioClip engineLoop;
    public float SpeedKph => Body != null ? Body.linearVelocity.magnitude * 3.6f : 0f;
    public float Nitro01 => nitroRemaining / Mathf.Max(0.1f, nitroSeconds);
    public bool IsOccupied { get; private set; }
    public bool Ready { get; private set; }
    public Rigidbody Body { get; private set; }
    public static readonly HashSet<JourneyVehicle> Available = new HashSet<JourneyVehicle>();
    private float steering, gas, brake, turn, nitroRemaining;
    private bool nitroHeld, frozen, wasKinematic;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics() { Available.Clear(); }
    private void OnEnable() { Available.Add(this); }
    private void Awake()
    {
        Body = GetComponent<Rigidbody>();
        Ready = driverSeat != null && exitPoint != null && cameraTarget != null && bodyCollider != null && wheels != null && wheels.Length == 4;
        if (Ready) foreach (Wheel wheel in wheels)
            if (wheel == null || wheel.collider == null || wheel.visual == null) Ready = false;
        if (!Ready) { Debug.LogError("JourneyVehicle: run Setup Journey Vehicle and assign all four wheels and markers.", this); return; }
        drivingMass = Body.mass;
        Body.centerOfMass = centerOfMass;
        nitroRemaining = nitroSeconds;
        foreach (Wheel wheel in wheels)
        {
            MeshFilter filter = wheel.visual.GetComponent<MeshFilter>();
            Vector3 center = filter != null && filter.sharedMesh != null
                ? wheel.visual.TransformPoint(filter.sharedMesh.bounds.center) : wheel.visual.position;
            wheel.pivotFromCenter = Quaternion.Inverse(wheel.visual.rotation) * (wheel.visual.position - center);
            wheel.rotationOffset = Quaternion.Inverse(wheel.collider.transform.rotation) * wheel.visual.rotation;
            wheel.collider.ConfigureVehicleSubsteps(5f, 5, 8);
        }
        ApplyParkingMass();
    }
    private void ApplyParkingMass()
    {
        if (drivingMass <= 0f || Body == null) return;
        parkingApplied = !IsOccupied;
        Body.mass = drivingMass * (parkingApplied ? Mathf.Max(1f, parkedMassMultiplier) : 1f);
        if (!tuneSuspension) return;
        float wheelMass = Body.mass / Mathf.Max(1, wheels.Length);
        float omega = 2f * Mathf.PI * suspensionFrequency;
        foreach (var wheel in wheels)
        {
            if (wheel == null || wheel.collider == null) continue;
            wheel.collider.suspensionDistance = suspensionTravel;
            var spring = wheel.collider.suspensionSpring;
            spring.spring = wheelMass * omega * omega;
            spring.damper = 2f * suspensionDampingRatio * wheelMass * omega;
            spring.targetPosition = suspensionTargetPosition;
            wheel.collider.suspensionSpring = spring;
        }
    }
    public void SetOccupied(bool occupied)
    {
        IsOccupied = occupied;
        stationaryTime = 0f;
        ApplyParkingMass();
        CancelNitro();
        reversePedal = false; effectiveThrottle = 0f; effectiveBrake = 0f;
        brake = 1f; // Synthetic parking input must not count as a reverse-button press.
        SetInput(0f, 0f, 1f, false);
        if (engineSource == null) return;
        if (occupied && !IsInWater && engineLoop != null)
        { engineSource.clip = engineLoop; engineSource.loop = true; engineSource.Play(); }
        else engineSource.Stop();
    }
    public void SetInput(float steer, float throttle, float braking, bool nitro)
    {
        float nextBrake = Mathf.Clamp01(braking);
        float nextGas = Mathf.Clamp01(throttle);
        // Latch reverse only on a fresh press near standstill. Holding the brake
        // throughout a forward stop must never automatically select reverse.
        if (nextBrake < 0.01f || nextGas > 0.01f || !IsOccupied || frozen)
            reversePedal = false;
        else if (brake < 0.01f && nextBrake >= 0.01f)
            reversePedal = SpeedKph <= reverseEngageSpeedKph;
        steering = Mathf.Clamp(steer, -1f, 1f);
        gas = nextGas; brake = nextBrake;
        if (nitro && !nitroHeld) RequestNitro();
        nitroHeld = nitro;
        if (brake >= 0.01f) CancelNitro();
    }
    public void Freeze(bool value)
    {
        if (Body == null || frozen == value) return;
        frozen = value;
        CancelNitro();
        reversePedal = false; effectiveThrottle = effectiveBrake = 0f;
        if (value)
        {
            wasKinematic = Body.isKinematic;
            if (!Body.isKinematic) { Body.linearVelocity = Vector3.zero; Body.angularVelocity = Vector3.zero; }
            Body.isKinematic = true;
            if (engineSource != null) engineSource.Pause();
        }
        else
        {
            Body.isKinematic = wasKinematic;
            if (engineSource != null && IsOccupied) engineSource.UnPause();
        }
    }
    private void FixedUpdate()
    {
        if (!Ready || frozen || Body.isKinematic) { CancelNitro(); return; }
        float dt = Time.fixedDeltaTime;
        bool still = Body.linearVelocity.sqrMagnitude <= stationarySpeed * stationarySpeed &&
            Body.angularVelocity.sqrMagnitude <= stationaryAngularSpeed * stationaryAngularSpeed;
        stationaryTime = IsOccupied && still ? stationaryTime + dt : 0f;
        if (parkingApplied == IsOccupied || !IsOccupied && Mathf.Abs(Body.mass - drivingMass * parkedMassMultiplier) > 0.01f) ApplyParkingMass();
        // Detect the waterline from the actual chassis bounds, not a trigger enter
        // or a teleport. The collider and wheel suspension remain solid at the seabed.
        if (ApplyWaterResistance(dt)) return;
        float signedSpeed = Vector3.Dot(Body.linearVelocity, transform.forward) * 3.6f;
        bool grounded = false;
        foreach (Wheel wheel in wheels) if (wheel.collider.isGrounded) { grounded = true; break; }
        if (!IsOccupied && grounded)
        {
            Vector3 planar = Vector3.ProjectOnPlane(Body.linearVelocity, Vector3.up);
            Body.AddForce(-planar * Mathf.Min(parkedResistance, 1f / Time.fixedDeltaTime), ForceMode.Acceleration);
        }
        if (nitroRequested)
        {
            nitroRequested = false;
            float duration = Mathf.Max(0.1f, nitroBurstDuration);
            if (IsOccupied && grounded && brake < 0.01f && !reversePedal &&
                signedSpeed >= -reverseEngageSpeedKph && Time.time >= nextNitroAt &&
                nitroRemaining >= Mathf.Min(duration, Mathf.Max(0.1f, nitroSeconds)))
            {
                nitroBurstRemaining = Mathf.Min(duration, nitroRemaining);
                nextNitroAt = Time.time + nitroBurstRemaining + nitroCooldown;
            }
        }
        if (!IsOccupied || brake >= 0.01f || reversePedal || signedSpeed < -reverseEngageSpeedKph || !grounded)
            CancelNitro();
        bool boost = nitroBurstRemaining > 0f && nitroRemaining > 0f;
        float drive = 0f;
        effectiveBrake = 0f;
        if (IsOccupied)
        {
            if (brake >= 0.01f)
            {
                if (reversePedal && gas < 0.01f)
                {
                    if (signedSpeed > reverseEngageSpeedKph) effectiveBrake = brake;
                    else drive = -brake;
                }
                else effectiveBrake = brake;
            }
            else if (gas > 0f)
            {
                if (signedSpeed < -reverseEngageSpeedKph) effectiveBrake = gas;
                else drive = gas;
            }
        }
        if (boost)
        {
            drive = 1f; // One tap supplies forward throttle for the short burst.
            nitroBurstRemaining = Mathf.Max(0f, nitroBurstRemaining - Time.fixedDeltaTime);
            nitroRemaining = Mathf.Max(0f, nitroRemaining - Time.fixedDeltaTime);
        }
        else nitroRemaining = Mathf.Min(nitroSeconds, nitroRemaining + nitroRechargePerSecond * Time.fixedDeltaTime);
        effectiveThrottle = Mathf.Abs(drive);
        IsBoosting = boost;
        coastingTorque = Mathf.MoveTowards(coastingTorque,
            IsOccupied && Mathf.Abs(drive) < 0.01f && effectiveBrake < 0.01f ? coastBrakeTorque : 0f,
            coastBrakeResponse * Time.fixedDeltaTime);
        float speed = SpeedKph;
        float limit = drive < 0f ? reverseMaxSpeedKph : maxSpeedKph * (boost ? nitroMultiplier : 1f);
        float desiredTurn = IsOccupied ? steering * steeringAngle * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01(speed / maxSpeedKph)) : 0f;
        turn = Mathf.MoveTowards(turn, desiredTurn, steeringResponse * Time.fixedDeltaTime);
        foreach (Wheel wheel in wheels)
        {
            wheel.collider.steerAngle = wheel.steering ? turn : 0f;
            wheel.collider.motorTorque = IsOccupied && effectiveBrake < 0.01f && speed < limit
                ? motorTorque * drive * (drive < 0f ? reverseTorqueMultiplier : boost ? nitroMultiplier : 1f) / 4f : 0f;
            wheel.collider.brakeTorque = !IsOccupied ? brakeTorque * parkingBrakeMultiplier : Mathf.Max(brakeTorque * effectiveBrake, Mathf.Abs(drive) < 0.01f ? coastingTorque : 0f);
        }
        if (boost && speed < limit)
        {
            Vector3 direction = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float acceleration = Mathf.Min(nitroAcceleration,
                Mathf.Max(0f, limit / 3.6f - Body.linearVelocity.magnitude) / Time.fixedDeltaTime);
            Body.AddForce(direction * acceleration, ForceMode.Acceleration);
        }
        if (engineSource != null && IsOccupied) engineSource.pitch = Mathf.Lerp(0.8f, 1.8f, Mathf.Clamp01(speed / maxSpeedKph));
    }
    private bool ApplyWaterResistance(float dt)
    {
        Bounds hull = bodyCollider.bounds;
        JourneyWaterVolume volume = JourneyWaterVolume.FindAt(hull.center, gameObject.scene);
        float immersion = volume != null
            ? Mathf.Clamp01((volume.SurfaceY - hull.min.y) / Mathf.Max(0.1f, hull.size.y))
            : 0f;
        bool wasInWater = IsInWater;
        CurrentWater = immersion > 0.02f ? volume : null;
        if (wasInWater != IsInWater && engineSource != null)
        {
            if (IsInWater) engineSource.Stop();
            else if (IsOccupied && engineLoop != null)
            { engineSource.clip = engineLoop; engineSource.loop = true; engineSource.Play(); }
        }
        if (!IsInWater) return false;

        // Gravity is never disabled. Increasing resistance smoothly reduces
        // momentum and limits free-water fall to a gentle terminal speed.
        float blend = Mathf.SmoothStep(0f, 1f, immersion);
        Vector3 velocity = Body.linearVelocity;
        float verticalDrag = Mathf.Abs(Physics.gravity.y) / Mathf.Max(0.2f, underwaterSinkSpeed);
        Vector3 planar = Vector3.ProjectOnPlane(velocity, Vector3.up);
        Body.AddForce(-planar * Mathf.Min(underwaterHorizontalDrag * blend, 1f / dt) -
            Vector3.up * velocity.y * Mathf.Min(verticalDrag * blend, 1f / dt), ForceMode.Acceleration);
        Body.AddTorque(-Body.angularVelocity * Mathf.Min(underwaterAngularDrag * blend, 1f / dt), ForceMode.Acceleration);

        // Wheels can still drive through a very shallow shoreline. Once the
        // hull is sufficiently wet the motor stops; the car sinks even after exit.
        CancelNitro();
        if (immersion < 0.25f) return false;
        reversePedal = false;
        effectiveThrottle = effectiveBrake = 0f;
        coastingTorque = 0f;
        foreach (Wheel wheel in wheels)
        {
            wheel.collider.motorTorque = 0f;
            wheel.collider.brakeTorque = brakeTorque;
        }
        return true;
    }
    private void LateUpdate()
    {
        if (!Ready || (!IsOccupied && JourneyGraphicsSettings.Distant(transform.position, 30f))) return;
        foreach (Wheel wheel in wheels)
        {
            wheel.collider.GetWorldPose(out Vector3 position, out Quaternion rotation);
            Quaternion visualRotation = rotation * wheel.rotationOffset;
            wheel.visual.SetPositionAndRotation(position + visualRotation * wheel.pivotFromCenter, visualRotation);
        }
    }
    private void OnDisable()
    {
        Available.Remove(this);
        CancelNitro();
        reversePedal = false; effectiveThrottle = effectiveBrake = 0f;
        if (engineSource != null) engineSource.Stop();
        if (wheels != null) foreach (Wheel wheel in wheels)
            if (wheel != null && wheel.collider != null) { wheel.collider.motorTorque = 0f; wheel.collider.brakeTorque = brakeTorque; }
    }
}
