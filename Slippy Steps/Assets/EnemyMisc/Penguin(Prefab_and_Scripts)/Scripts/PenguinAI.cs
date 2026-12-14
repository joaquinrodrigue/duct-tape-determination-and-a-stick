using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
[RequireComponent(typeof(FloorCheck))]
public class PenguinAI : MonoBehaviour
{
    private const int PositionHistoryCapacity = 4;
    private const float PositionSampleInterval = 0.25f;

    public enum State { Wander, Charging, Sliding, Braking, Cooldown, Crash, Approaching }

    [Header("Target")]
    [SerializeField] private Transform target;
    [SerializeField] private float turnSpeed = 360f;         // how fast it tracks the target while charging
    [SerializeField] private float facingLineLength = 1f;    // debug gizmo only

    [Header("Distance Thresholds")]
    [SerializeField] private float trailingDistance = 3f;
    [SerializeField] private float chargeDistance = 10f;
    [SerializeField] private float dashingDistance = 30f;

    [Header("Approach")]
    [SerializeField] private float approachSpeed = 2.5f;
    [Header("Wander")]
    [SerializeField] private float wanderSpeed = 1.5f;
    [SerializeField] private float wanderTurnSpeed = 120f;
    [SerializeField] private Vector2 wanderRetargetTime = new Vector2(2f, 5f);

    [Header("Attack")]
    [SerializeField] private float chargeTime = 1.5f;
    [SerializeField] private float launchSpeed = 12f;
    [SerializeField] private float safetyMargin = 0.15f;      // smaller = slidier, stops closer to the edge
    [SerializeField] private float stopSpeed = 0.1f;
    [SerializeField] private float cooldownTime = 3f;
    [SerializeField] private float cooldownTurnSpeed = 180f;  // finishes the 180 if braking didn't

    [Header("Crash")]
    [SerializeField] public float crashTime = 2f;

    [Header("Other")]
    private Rigidbody body;
    private FloorCheck floorCheck;
    [SerializeField] private Animator animator;

    public State state;
    private float stateTimer;

    private Vector3 wanderDir;

    private Vector3 slideDir;
    private float brakeAcceleration;
    private float brakeTurnSpeed;
    private Quaternion turnAroundRotation;   // the "facing away" goal, set at launch
    private readonly List<Vector3> positionHistory = new List<Vector3>(PositionHistoryCapacity);
    private float positionSampleTimer;

    private void Awake()
    {
        body = GetComponent<Rigidbody>();
        floorCheck = GetComponent<FloorCheck>();

        for (int i = 0; i < PositionHistoryCapacity; i++)
        {
            positionHistory.Add(transform.position);
        }
    }

    private void Start()
    {
        SetState(State.Wander);
    }

    private void OnDrawGizmos()
    {
        Vector3 facingEnd = transform.position + transform.forward * facingLineLength;
        Gizmos.color = Color.cyan;
        Gizmos.DrawLine(transform.position, facingEnd);
        Gizmos.DrawSphere(facingEnd, 0.05f);
    }

    private void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, dashingDistance);
        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, trailingDistance);
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, chargeDistance);
    }

    // ---------- State machine core ----------

    public void SetState(State newState, float timer = 0f)
    {
        state = newState;
        stateTimer = timer;

        if (newState == State.Wander) PickWanderDirection();
    }

    private void OnValidate()
    {
        trailingDistance = Mathf.Max(0f, trailingDistance);
        chargeDistance = Mathf.Max(trailingDistance, chargeDistance);
        dashingDistance = Mathf.Max(chargeDistance, dashingDistance);
    }

    private void FixedUpdate()
    {
        positionSampleTimer += Time.fixedDeltaTime;
        if (positionSampleTimer >= PositionSampleInterval)
        {
            positionSampleTimer -= PositionSampleInterval;
            if (floorCheck.IsGrounded())
            {
                positionHistory.RemoveAt(0);
                positionHistory.Add(transform.position);
            }
        }

        switch (state)
        {
            case State.Wander:   UpdateWander();   break;
            case State.Approaching: UpdateApproaching(); break;
            case State.Charging: UpdateCharging(); break;
            case State.Sliding:  UpdateSliding();  break;
            case State.Braking:  UpdateBraking();  break;
            case State.Cooldown: UpdateCooldown(); break;
            case State.Crash:    UpdateCrash();    break;
        }
        UpdateAnimation();
    }

    // ---------- Target helpers ----------

    // Direction to target, flattened onto the ground plane
    private Vector3 GetFlatDirectionToTarget()
    {
        if (target == null) return Vector3.zero;
        Vector3 dir = target.position - transform.position;
        dir.y = 0f;
        return dir.normalized;
    }

    // Ground-plane distance, so height differences don't affect perception
    private float FlatDistanceToTarget()
    {
        if (target == null) return Mathf.Infinity;
        Vector3 offset = target.position - transform.position;
        offset.y = 0f;
        return offset.magnitude;
    }

    private void FaceTarget()
    {
        Vector3 dir = GetFlatDirectionToTarget();
        if (dir == Vector3.zero) return;

        Quaternion goal = Quaternion.LookRotation(dir, Vector3.up);
        body.MoveRotation(Quaternion.RotateTowards(
            body.rotation, goal, turnSpeed * Time.fixedDeltaTime));
    }

    // ---------- Wander ----------

    private void UpdateWander()
    {
        if (FlatDistanceToTarget() <= dashingDistance && floorCheck.IsGrounded())
        {
            SetState(State.Approaching);
            return;
        }

        stateTimer -= Time.fixedDeltaTime;
        if (stateTimer <= 0f) PickWanderDirection();

        Quaternion goal = Quaternion.LookRotation(wanderDir, Vector3.up);
        body.MoveRotation(Quaternion.RotateTowards(
            body.rotation, goal, wanderTurnSpeed * Time.fixedDeltaTime));

        Vector3 forward = FlatForward();
        if (Vector3.Angle(forward, wanderDir) > 5f)
        {
            StopMoving();
            return;
        }

        if (!floorCheck.HasFloorAhead(forward, floorCheck.ForwardOffset))
        {
            StopMoving();
            TurnAround(forward);
            return;
        }

        SetFlatVelocity(forward * wanderSpeed);
    }

    private void UpdateApproaching()
    {
        float distance = FlatDistanceToTarget();
        Vector3 directionToTarget = GetFlatDirectionToTarget();
        if (distance > dashingDistance ||
            !floorCheck.IsGrounded() ||
        !floorCheck.HasFloorAhead(directionToTarget, Mathf.Min(floorCheck.ForwardOffset, distance)))
        {
            StopMoving();
            SetState(State.Wander);
            return;
        }

        if (distance > chargeDistance)
        {
            FaceTarget();
            SetFlatVelocity(directionToTarget * (approachSpeed * 2f));
            return;
        }

        if (distance > trailingDistance)
        {
            StopMoving();
            SetState(State.Charging, chargeTime);
            return;
        }

        FaceTarget();
        SetFlatVelocity(directionToTarget * approachSpeed);
    }

    private void PickWanderDirection()
    {
        float angle = Random.Range(0f, 360f);
        wanderDir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
        stateTimer = Random.Range(wanderRetargetTime.x, wanderRetargetTime.y);
    }

    private void TurnAround(Vector3 currentForward)
    {
        wanderDir = Quaternion.Euler(0f, Random.Range(-60f, 60f), 0f) * -currentForward;
        stateTimer = Random.Range(wanderRetargetTime.x, wanderRetargetTime.y);
    }

    // ---------- Charging ----------

    private void UpdateCharging()
    {
        StopMoving();
        FaceTarget();                        // the telegraph: track the player while winding up
        stateTimer -= Time.fixedDeltaTime;

        if (stateTimer <= 0f) Launch();
    }

    private void Launch()
    {
        Vector3 dir = GetFlatDirectionToTarget();

        if (dir == Vector3.zero || !floorCheck.IsGrounded())
        {
            SetState(State.Wander);
            return;
        }

        slideDir = dir;
        turnAroundRotation = Quaternion.LookRotation(-slideDir, Vector3.up); // the 180 goal, set once
        transform.rotation = Quaternion.LookRotation(slideDir, Vector3.up);
        body.linearVelocity = slideDir * launchSpeed;   // body.velocity on older Unity
        SetState(State.Sliding);
    }

    // ---------- Sliding ----------

    private void UpdateSliding()
    {
        float speed = FlatVelocity().magnitude;

        if (speed < stopSpeed)
        {
            SetState(State.Cooldown, cooldownTime);
            return;
        }

        if (!floorCheck.HasFloorAhead(slideDir, floorCheck.ForwardOffset))
        {
            BeginBraking(speed, floorCheck.ForwardOffset);
        }
    }

    // ---------- Braking ----------

    private void BeginBraking(float speed, float edgeDistance)
    {
        // The edge could be up to one physics step closer than the probe suggests
        float stepTravel = speed * Time.fixedDeltaTime;
        float stopDistance = Mathf.Max(edgeDistance - stepTravel - safetyMargin, 0.1f);

        brakeAcceleration = (speed * speed) / (2f * stopDistance);   // a = v^2 / 2d, exact
        float stopTime = speed / brakeAcceleration;                  // t = v / a

        float angle = Quaternion.Angle(body.rotation, turnAroundRotation);
        brakeTurnSpeed = angle / stopTime;

        SetState(State.Braking);
    }

    private void UpdateBraking()
    {
        body.MoveRotation(Quaternion.RotateTowards(
            body.rotation, turnAroundRotation, brakeTurnSpeed * Time.fixedDeltaTime));

        if (Vector3.Dot(FlatVelocity(), slideDir) <= stopSpeed)
        {
            StopMoving();
            SetState(State.Cooldown, cooldownTime);
            return;
        }

        body.AddForce(-slideDir * brakeAcceleration, ForceMode.Acceleration);
    }

    // ---------- Cooldown ----------

    private void UpdateCooldown()
    {
        StopMoving();

        // Finish the 180 if braking (or friction) left it short
        body.MoveRotation(Quaternion.RotateTowards(
            body.rotation, turnAroundRotation, cooldownTurnSpeed * Time.fixedDeltaTime));

        stateTimer -= Time.fixedDeltaTime;
        if (stateTimer <= 0f) SetState(State.Wander);
    }

    // ---------- Crash -----------

    private void UpdateCrash()
    {
        StopMoving();
        stateTimer -= Time.fixedDeltaTime;
        if (stateTimer <= 0f) SetState(State.Wander);
    }

    // animation
    private void UpdateAnimation()
    {
        if (state == State.Charging)
        {
            animator.SetBool("sliding", true);
        }
        else if (state == State.Crash || state == State.Cooldown)
        {
            animator.SetBool("sliding", false);
        }
    }

    // ---------- Movement helpers ----------

    public void TeleportToOldestRecordedPosition()
    {
        body.position = positionHistory[0];
        body.linearVelocity = Vector3.zero;
    }

    private void SetFlatVelocity(Vector3 flat)
    {
        body.linearVelocity = new Vector3(flat.x, body.linearVelocity.y, flat.z);
    }

    private Vector3 FlatVelocity()
    {
        Vector3 velocity = body.linearVelocity;
        return new Vector3(velocity.x, 0f, velocity.z);
    }

    public void StopMoving() => SetFlatVelocity(Vector3.zero);

    private Vector3 FlatForward()
    {
        Vector3 f = body.rotation * Vector3.forward;
        f.y = 0f;
        return f.normalized;
    }
}