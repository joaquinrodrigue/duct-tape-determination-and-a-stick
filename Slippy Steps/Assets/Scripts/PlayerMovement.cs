using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CapsuleCollider))]
public class PlayerMovement : MonoBehaviour
{
    
    [Header("Movement")]
    [SerializeField] private float acceleration = 50f;
    [SerializeField] private float maxSpeed = 10.0f;
    [SerializeField] private float jumpSpeed = 8.0f;
    [SerializeField, Min(0f)] private float facingTurnSpeed = 720f;
    [SerializeField] private bool isWakingUp = false;

    [Header("Ragdoll Settings")]
    [SerializeField] private float ragdollSpinSpeed = 12f;
    [SerializeField] private float ragdollGroundWait = 1f;
    [SerializeField] private float standUpDuration = 0.25f;
    [SerializeField] private float groundCheckRadius = 0.2f;

    [Header("Input Actions")]
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private InputActionReference xAxisAction;
    [SerializeField] private InputActionReference yAxisAction;
    [SerializeField] private InputActionReference jumpAction;

    [Header("Components")]
    [SerializeField] private Rigidbody rb;
    [SerializeField] private ArduinoReceiver arduinoController;

    [Header("Layer Masks")]
    [SerializeField] private LayerMask groundLayer;

    [Header("Animator")]
    [SerializeField] private Animator animator;

    [Header("Particle Systems")]
    [SerializeField] private ParticleSystem flightTrail;
    [SerializeField] private ParticleSystem dustBurstPrefab;
    [SerializeField, Min(0f)] private float fastDustSpeed = 8f;
    [SerializeField, Min(0f)] private float turnDustMinSpeed = 3f;
    [SerializeField, Range(-1f, 1f)] private float turnDustDirectionDot = -0.85f;


    private Vector2 moveInput;
    private InputDevice inputDevice;
    private Transform movementCamera;
    private RubberbandController rubberbandController;
    private bool developerKeyboardControl;
    private InputAction xActionRuntime;
    private InputAction yActionRuntime;
    private InputAction jumpActionRuntime;

    private CapsuleCollider capsuleCollider;
    private PlayerVoiceAudio voiceAudio;
    private float capsuleHalfHeight;
    private float originalMass;
    private RigidbodyConstraints originalConstraints;
    private bool animatorWasEnabledBeforeRagdoll = true;
    private float ragdollStartTime;
    private float activeRagdollGroundWait;
    private Coroutine wakeupCoroutine;
    private bool wasAboveFastDustSpeed;
    private bool pendingFastDust;
    private bool wasTurning;
    private bool loggedMissingDustPrefab;

    public InputDevice InputDevice { get => inputDevice; set => inputDevice = value; }
    public Vector2 MoveInput { get => moveInput; }
    public bool JumpHeld { get; private set; }
    public bool JumpPressed { get; private set; }
    public bool IsRagdolled { get; private set; }

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Awake()
    {
        if(rb == null) 
            rb = GetComponent<Rigidbody>();
        originalMass = rb.mass;
        originalConstraints = rb.constraints;
        capsuleCollider = GetComponent<CapsuleCollider>();
        capsuleHalfHeight = capsuleCollider.height * 0.5f * transform.localScale.y;
        if (animator != null)
            animatorWasEnabledBeforeRagdoll = animator.enabled;
        voiceAudio = GetComponentInChildren<PlayerVoiceAudio>(true);
        if (voiceAudio == null)
            Debug.LogError("PlayerMovement requires a PlayerVoiceAudio component on the player.", this);
    }

    void Start()
    {
        if (developerKeyboardControl) return;

        xActionRuntime = playerInput.actions.FindAction(xAxisAction.action.name);
        yActionRuntime = playerInput.actions.FindAction(yAxisAction.action.name);
        jumpActionRuntime = playerInput.actions.FindAction(jumpAction.action.name);

        xActionRuntime.performed += OnXMoveEnter;
        xActionRuntime.canceled += OnXMoveExit;
        yActionRuntime.performed += OnYMoveEnter;
        yActionRuntime.canceled += OnYMoveExit;
        jumpActionRuntime.performed += OnJumpEnter;
        jumpActionRuntime.canceled += OnJumpExit;

        xActionRuntime.Enable();
        yActionRuntime.Enable();
        jumpActionRuntime.Enable();
    }

    void OnEnable()
    {
        xActionRuntime?.Enable();
        yActionRuntime?.Enable();
        jumpActionRuntime?.Enable();
    }
    
    void OnDisable()
    {
        xActionRuntime?.Disable();
        yActionRuntime?.Disable();
        jumpActionRuntime?.Disable();
    }

    public void EnableDeveloperKeyboardControl()
    {
        developerKeyboardControl = true;
        if (playerInput != null) playerInput.enabled = false;
    }

    public void SetRubberbandController(RubberbandController controller)
    {
        rubberbandController = controller;
    }

    public void SetMovementCamera(Camera camera)
    {
        if (camera == null)
        {
            Debug.LogError("PlayerMovement requires a camera to determine its movement direction.", this);
            return;
        }

        movementCamera = camera.transform;
    }

    private void OnXMoveEnter(InputAction.CallbackContext ctx)
    {
        moveInput.x = ctx.ReadValue<float>();
    }

    private void OnXMoveExit(InputAction.CallbackContext ctx)
    {
        moveInput.x = 0f;
    }

    private void OnYMoveEnter(InputAction.CallbackContext ctx)
    {
        moveInput.y = ctx.ReadValue<float>();
    }

    private void OnYMoveExit(InputAction.CallbackContext ctx)
    {
        moveInput.y = 0f;
    }

    private void OnJumpEnter(InputAction.CallbackContext ctx)
    {
        JumpHeld = true;
        if(IsRagdolled || isWakingUp) return;
        JumpPressed = true;
    }

    private void OnJumpExit(InputAction.CallbackContext ctx)
    {
        JumpHeld = false;
    }

    // Update is called once per frame
    void Update()
    {
        if (developerKeyboardControl)
            ReadDeveloperKeyboardInput();

        if (IsRagdolled && GroundCheck() && !isWakingUp)
        {
            Debug.Log("Ragdoll detected and grounded, starting wakeup sequence");
            if (wakeupCoroutine == null)
                wakeupCoroutine = StartCoroutine(RagdollWakeup());
        }
        if (IsRagdolled && !GroundCheck())
        {
            Debug.Log("Flight Trail Activated");
            flightTrail.Play();
        }
        if (!IsRagdolled || GroundCheck())
        {
            Debug.Log("Stopping flight trail");
            flightTrail.Stop();
        }
    }

    private void ReadDeveloperKeyboardInput()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            moveInput = Vector2.zero;
            JumpHeld = false;
            return;
        }

        moveInput = new Vector2(
            (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f),
            (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f));

        JumpHeld = keyboard.spaceKey.isPressed;
        if (keyboard.spaceKey.wasPressedThisFrame && !IsRagdolled && !isWakingUp)
            JumpPressed = true;
    }

    void FixedUpdate()
    {
        if(IsRagdolled) return;

        Vector3 moveDirection = GetCameraRelativeMoveDirection();
        Vector3 horizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        bool isGrounded = TryGetGroundHit(out RaycastHit groundHit);
        UpdateFacingDirection(horizontalVelocity);

        animator.SetFloat("Speed", MoveInput.sqrMagnitude > 0.001f ? 1f : 0f);
            
        if (JumpPressed)
        {
            wasAboveFastDustSpeed = horizontalVelocity.magnitude >= fastDustSpeed;
            pendingFastDust = false;
            wasTurning = false;
        }
        else
        {
            UpdateMovementDust(horizontalVelocity, moveDirection, isGrounded, groundHit);
        }

        if(horizontalVelocity.magnitude < maxSpeed || Vector3.Dot(moveDirection, horizontalVelocity) < 0f)
        {
            rb.AddForce(acceleration * moveDirection, ForceMode.Acceleration);
        }

        if (JumpPressed)
        {
            JumpPressed = false;
            if (isGrounded)
                SpawnDustBurst(groundHit);

            Vector3 jumpHorizontalVelocity = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            voiceAudio?.PlayJump(jumpHorizontalVelocity, moveInput);
            animator.SetTrigger("Jump");
            rb.linearVelocity = new Vector3(rb.linearVelocity.x, 0, rb.linearVelocity.z);
            rb.AddForce(Vector3.up * jumpSpeed, ForceMode.Impulse);
            TriggerRagdoll();
        }
        
    }

    private void UpdateFacingDirection(Vector3 horizontalVelocity)
    {
        if (animator == null || horizontalVelocity.sqrMagnitude < 0.01f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(-horizontalVelocity.normalized, Vector3.up);
        animator.transform.rotation = Quaternion.RotateTowards(
            animator.transform.rotation,
            targetRotation,
            facingTurnSpeed * Time.fixedDeltaTime);
    }

    public void TriggerRagdoll(Vector3? customSpinAxis = null, float? ragdollGroundWaitOverride = null)
    {
        if (!IsRagdolled && animator != null)
            animatorWasEnabledBeforeRagdoll = animator.enabled;

        if(wakeupCoroutine != null)
        {
            StopCoroutine(wakeupCoroutine);
            wakeupCoroutine = null;
        }

        isWakingUp = false;
        IsRagdolled = true;
        if (animator != null)
            animator.enabled = false;
        JumpPressed = false;
        ragdollStartTime = Time.time;
        activeRagdollGroundWait = Mathf.Max(0f, ragdollGroundWaitOverride ?? ragdollGroundWait);

        rb.constraints = RigidbodyConstraints.None;

        Vector3 moveDir = GetCameraRelativeMoveDirection();
        Vector3 spinAxis;
        if(customSpinAxis.HasValue && customSpinAxis.Value.sqrMagnitude > 0.001f)
        {
            spinAxis = customSpinAxis.Value.normalized;
        }
        else if(moveDir.sqrMagnitude > 0.001f)
        {
            Vector3  tumbleAxis = Vector3.Cross(Vector3.up, moveDir.normalized);
            spinAxis = (tumbleAxis + UnityEngine.Random.insideUnitSphere * 0.35f).normalized;
        }
        else
        {
            spinAxis = UnityEngine.Random.onUnitSphere;
        }

        rb.AddTorque(spinAxis * ragdollSpinSpeed, ForceMode.VelocityChange);

    }

    public void ReceiveEnemyHit(Vector3 knockbackImpulse, float massMultiplier)
    {
        voiceAudio?.PlayHit();
        ReceiveKnockback(knockbackImpulse, massMultiplier, null);
        rubberbandController?.ApplyImpactKnockback(rb, knockbackImpulse);
    }

    public void ReceiveLinkedKnockback(Vector3 knockbackImpulse, float ragdollGroundWaitOverride)
    {
        ReceiveKnockback(knockbackImpulse, 1f, ragdollGroundWaitOverride);
    }

    public void RespawnAt(Vector3 position, Quaternion rotation)
    {
        if (wakeupCoroutine != null)
            StopCoroutine(wakeupCoroutine);

        wakeupCoroutine = null;
        IsRagdolled = false;
        isWakingUp = false;
        JumpHeld = false;
        JumpPressed = false;
        moveInput = Vector2.zero;
        wasAboveFastDustSpeed = false;
        pendingFastDust = false;
        wasTurning = false;

        rb.mass = originalMass;
        rb.constraints = originalConstraints;
        rb.linearVelocity = Vector3.zero;
        rb.angularVelocity = Vector3.zero;
        rb.position = position;
        rb.rotation = rotation;

        RestoreAnimator();
    }

    private void ReceiveKnockback(Vector3 knockbackImpulse, float massMultiplier, float? ragdollGroundWaitOverride)
    {
        if (!IsRagdolled || isWakingUp)
            TriggerRagdoll(ragdollGroundWaitOverride: ragdollGroundWaitOverride);
        else if (ragdollGroundWaitOverride.HasValue)
            activeRagdollGroundWait = Mathf.Max(0f, ragdollGroundWaitOverride.Value);

        rb.mass = Mathf.Max(rb.mass, originalMass * Mathf.Max(1f, massMultiplier));
        rb.AddForce(knockbackImpulse, ForceMode.Impulse);
    }

    private Vector3 GetCameraRelativeMoveDirection()
    {
        if (movementCamera == null)
            return Vector3.zero;

        Quaternion cameraYaw = Quaternion.Euler(0f, movementCamera.eulerAngles.y, 0f);
        return (cameraYaw * new Vector3(-MoveInput.x, 0f, -MoveInput.y)).normalized;
    }

    public bool GetJumpPressed()
    {
        if(IsRagdolled) return false;
        return JumpPressed;
    }

    public bool GroundCheck()
    {
        Vector3 origin = transform.position + Vector3.up * 0.15f;
        Debug.DrawRay(origin, Vector3.down * (capsuleHalfHeight + groundCheckRadius), Color.red, 0.016f);
        return TryGetGroundHit(out _);
    }

    private bool TryGetGroundHit(out RaycastHit hit)
    {
        Vector3 origin = transform.position + Vector3.up * 0.15f;
        return Physics.SphereCast(
            origin,
            groundCheckRadius,
            Vector3.down,
            out hit,
            capsuleHalfHeight,
            groundLayer);
    }

    private void UpdateMovementDust(
        Vector3 horizontalVelocity,
        Vector3 moveDirection,
        bool isGrounded,
        RaycastHit groundHit)
    {
        float speed = horizontalVelocity.magnitude;
        bool movingFast = speed >= fastDustSpeed;
        if (movingFast && !wasAboveFastDustSpeed)
            pendingFastDust = true;
        else if (!movingFast)
            pendingFastDust = false;

        wasAboveFastDustSpeed = movingFast;

        if (!isGrounded)
        {
            wasTurning = false;
            return;
        }

        bool turning = speed >= turnDustMinSpeed
            && moveDirection.sqrMagnitude > 0.001f
            && Vector3.Dot(horizontalVelocity.normalized, moveDirection) < turnDustDirectionDot;
        bool justStartedTurning = turning && !wasTurning;
        wasTurning = turning;

        if (!pendingFastDust && !justStartedTurning)
            return;

        SpawnDustBurst(groundHit);
        pendingFastDust = false;
    }

    private void SpawnDustBurst(RaycastHit groundHit)
    {
        if (dustBurstPrefab == null)
        {
            if (!loggedMissingDustPrefab)
            {
                Debug.LogError("PlayerMovement requires a Dust Burst particle prefab.", this);
                loggedMissingDustPrefab = true;
            }

            return;
        }

        Quaternion groundRotation = Quaternion.FromToRotation(Vector3.up, groundHit.normal);
        ParticleSystem burst = Instantiate(dustBurstPrefab, groundHit.point, groundRotation);
        ParticleSystem.MainModule main = burst.main;
        Destroy(burst.gameObject, main.duration + main.startLifetime.constantMax);
    }

    private IEnumerator RagdollWakeup()
    {
        Debug.Log("Ragdoll waking up");

        isWakingUp = true;

        float waitEllapsed = 0f;
        while(waitEllapsed < activeRagdollGroundWait)
        {
            if(!GroundCheck())
            {
                isWakingUp = false;
                wakeupCoroutine = null;
                yield break;
            }
            waitEllapsed += Time.deltaTime;
            yield return null;
        }

        rb.angularVelocity = Vector3.zero;
        rb.constraints = RigidbodyConstraints.FreezeRotation;

        Quaternion startRotation = rb.rotation;
        Quaternion uprightRotation = Quaternion.Euler(0f, transform.rotation.eulerAngles.y, 0f);
        
        float startY = rb.position.y;
        float targetY = startY;
        if (Physics.Raycast(rb.position + Vector3.up * (capsuleHalfHeight + 0.5f), Vector3.down, out RaycastHit hit, capsuleHalfHeight * 2f + 1.5f, groundLayer))
        {
            targetY = Mathf.Max(startY, hit.point.y + capsuleHalfHeight + 0.02f);
        }

        float elapsed = 0f;
        while(elapsed < standUpDuration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / standUpDuration);
            float smoothT = t * t * (3f - 2f * t);

            rb.MoveRotation(Quaternion.Slerp(startRotation, uprightRotation, smoothT));

            Vector3 nextPos = rb.position;
            nextPos.y = Mathf.Max(nextPos.y, Mathf.Lerp(startY, targetY, smoothT));
            rb.MovePosition(nextPos);

            yield return new WaitForFixedUpdate();
        }
        
        rb.MoveRotation(uprightRotation);
        IsRagdolled = false;
        isWakingUp = false;
        JumpPressed = false;
        rb.mass = originalMass;
        RestoreAnimator();
    }

    private void RestoreAnimator()
    {
        if (animator == null)
            return;

        animator.ResetTrigger("Jump");
        animator.SetFloat("Speed", 0f);
        animator.enabled = animatorWasEnabledBeforeRagdoll;
    }
}
