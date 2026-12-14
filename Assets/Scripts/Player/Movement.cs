using System;
using System.Collections;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

public class Movement : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] protected float baseSpeed = 5f;
    [SerializeField] public float jumpPower = 50f;
    [SerializeField] protected int jumpsRemaining;
    [SerializeField] public int maxJumps = 2;
    [SerializeField] protected bool isFacingRight = true;
    protected float _horizontalInput = 0; // 0 is idle, -1 is left, 1 is right
    private bool jumpPressed;

    // Set by a tightrope while the player is bouncing on it. Called when Jump is pressed;
    // returns true if the rope used the press, in which case no normal jump happens.
    public Func<bool> JumpInterceptor;
    private float coyoteTime = 0.2f;
    private float coyoteTimeCounter;
    private float jumpBufferTime = 0.2f;
    private float jumpBufferCounter;
    private bool WantsToGlide = false;

    [Header("Physics")]
    [SerializeField] protected float gravity = 6f;
    [SerializeField] private float _friction = 200f;
    [SerializeField] protected float fallSpeedMultiplier = 2f;
    [SerializeField] protected float fastFallSpeed = 24f;
    [SerializeField] protected float maxFallSpeed = 18f;
    [SerializeField] protected float maxSpeed = 12f;
    [SerializeField] protected float mass = 1;
    [SerializeField] private float fallSpeedYDampingChangeThreshold;


    [Header("Glide Settings")]
    [SerializeField] protected float glideGravity = 2f;
    [SerializeField] protected float glideMaxFallSpeed = 4f;
    [SerializeField] protected float glideSpeedMultiplier = 1.2f;

    [Header("Wall Slide Settings")]
    private float wallJumpLockTimer;
    private float wallSlideCooldownTimer;
    [SerializeField] protected float wallSlideSpeed = 2f;
    [SerializeField] protected Vector2 wallJumpPower = new Vector2(30f, 45f);
    [SerializeField] private float wallJumpLockTime = 0.2f; // Controls how "long" to show player facing opposite direction of wall
    [SerializeField] private float wallSlideCooldown = 0.25f; // Avoid infinite wall climbing

    [Header("Edge Snap Settings")]
    [SerializeField] private float edgeSnapDistance = 0.3f; // Max sideways nudge onto a platform edge. 0 turns snapping off

    [Header("Animation")]
    public Animator animator;
    //Temporary colours for death animation
    [SerializeField] private static Color normalColour = new Color(1.0f, 1.0f, 1f, 1f);
    [SerializeField] private static Color deathColour = normalColour;

    [Header("Particle Effects")]
    public ParticleSystem dustFX;
    public ParticleSystem twirlFX;
    public ParticleSystem tightropeLaunchFX;
    public ParticleSystem deathFX;
    public ParticleSystem tightropeChargeFX;
    public ParticleSystem doubleJumpFX;

    [Header("Collision Variables")]
    [SerializeField] public Transform groundCheckPos;
    [SerializeField] public Vector2 groundCheckSize = new Vector2(0.5f, 0.05f);
    [SerializeField] public Vector2 groundCheckOffset = new Vector2(0f, 0f);
    [SerializeField] public LayerMask groundLayer;
    [SerializeField] public Transform wallCheckPos;
    [SerializeField] public Vector2 wallCheckSize = new Vector2(0.2f, 0.2f);
    [SerializeField] public Vector2 wallCheckOffset = new Vector2(0f, 0f);
    [SerializeField] public LayerMask wallLayer;
    // Player States
    public enum STATE { Grounded, Falling, WallSliding }
    public STATE _currentState = STATE.Falling;
    [HideInInspector]
    public STATE currentState
    {
        get => _currentState;
        protected set
        {
            if (_currentState == value)
            {
                return;
            }
            _currentState = value;
            switch (_currentState)
            {
                case STATE.Grounded:
                    break;
                case STATE.Falling:
                    break;
            }
        }
    }

    // Unity Components
    private Rigidbody2D _playerBody;
    private BoxCollider2D _playerCollider;
    private SpriteRenderer spriteRenderer;
    private PlayerInput playerInput;
    private InputAction _moveAction;
    private InputAction _jumpAction;
    private InputAction _fastFallAction;

    // Start is called before the first frame update
    protected void Start()
    {
        playerInput = GetComponent<PlayerInput>();
        _moveAction = playerInput.actions.FindAction("Move", true);
        _jumpAction = playerInput.actions.FindAction("Jump", true);
        _fastFallAction = playerInput.actions.FindAction("FastFall", true);
        playerInput.enabled = false;  // cannot move at start of level

        _playerBody = GetComponent<Rigidbody2D>();
        _playerCollider = GetComponent<BoxCollider2D>();
        spriteRenderer = GetComponent<SpriteRenderer>();

        fallSpeedYDampingChangeThreshold = CameraManager.Instance.fallSpeedYDampingChangeThreshold;

        Vector3 checkpoint = GameController.Instance.getLastCheckpointPosition();
        if (checkpoint != Vector3.zero)
        {
            transform.position = checkpoint;
        }

        // Disable player input until the curtains are fully open
        StartCoroutine(EnableMoveAfterCurtain(playerInput));
    }

    private IEnumerator EnableMoveAfterCurtain(PlayerInput ip)
    {
        Debug.Log("Entered starting coroutine");
        // Wait specfied time for curtain open animation to finish
        yield return new WaitForSecondsRealtime(2.8f);

        Debug.Log("Exited starting coroutine, player can move");
        ip.enabled = true;  // Re-enable inputs, player can now start playing
    }

    // Update is called once per frame
    protected void Update()
    {
        // Capture key-presses in Update to allow for simultaneous vertical and horizontal movement. 
        // Otherwise, can only jump in time with the fixed update, which eats inputs
        if (_jumpAction.WasPressedThisFrame())
        {
            jumpPressed = true;
        }

        // Adjust camara lerping based on fall speed. Very tight to player when falling, loose when rising
        if (_playerBody.velocity.y < fallSpeedYDampingChangeThreshold
            && !CameraManager.Instance.isLerpingYDamping
            && !CameraManager.Instance.lerpedFromPlayerFalling)  // Falling
        {
            CameraManager.Instance.LerpYDamping(true);
        }
        if (_playerBody.velocity.y >= 0f
            && CameraManager.Instance.lerpedFromPlayerFalling)  // Standing still/moving up
        {
            CameraManager.Instance.lerpedFromPlayerFalling = false;
            CameraManager.Instance.LerpYDamping(false);

        }

        if (GameController.Instance.getPlayerIsAlive() == false)
        {
            animator.SetFloat("yVelocity", 0);
            animator.SetFloat("magnitude", 0);
            animator.SetBool("isGliding", false);
            animator.SetBool("isGrounded", false);
            animator.SetBool("isSliding", false);
            animator.SetBool("isAlive", false);
            animator.SetBool("isSquashing", false);
            animator.SetBool("isFastFalling", false);
            spriteRenderer.color = deathColour;
        }
        else
        {
            animator.SetBool("isAlive", true);
            spriteRenderer.color = normalColour;
        }
    }

    protected virtual void FixedUpdate()
    {
        // Actually move in fixed update to avoid kinematic body glitches
        _horizontalInput = _moveAction.ReadValue<Vector2>().x;
        groundCheck();
        Flip();
        WallSlide();
        _ApplyGravity();
        TwirlSFXLoop();
        SlideSFXLoop();
        Jump();
        Move();
        EdgeSnap(); // After Jump so a jump this tick (upward velocity) never snaps

        animator.SetFloat("yVelocity", _playerBody.velocity.y);
        animator.SetFloat("magnitude", Mathf.Abs(_playerBody.velocity.x));
        animator.SetBool("isGliding", IsGliding());

        if (_fastFallAction.IsPressed() && currentState == STATE.Falling)
        {
            animator.SetBool("isFastFalling", true);
        }
        else
        {
            animator.SetBool("isFastFalling", false);
        }
    }

    private bool _wasTwirling = false;
    private bool _wasSliding = false;

    private void Move()
    {
        float speedMultiplier;

        if (IsGliding())
        {
            speedMultiplier = glideSpeedMultiplier;
        }
        else
        {
            speedMultiplier = 1f;
        }

        wallJumpLockTimer -= Time.deltaTime;

        Vector2 newVelocity = _playerBody.velocity;
        float baseVelocity = _horizontalInput * baseSpeed * Time.deltaTime * speedMultiplier;

        if (currentState == STATE.Falling)
        {
            // "Smooth" out direction changes in the air using friction
            newVelocity.x = Mathf.MoveTowards(newVelocity.x, baseVelocity, _friction * Time.fixedDeltaTime);
            Mathf.Clamp(newVelocity.x, -maxSpeed, maxSpeed);
            // Says "right", but _horizontalInput flips the direction left if player presses Left
            _playerBody.velocity = newVelocity;
        }
        else
        {
            _playerBody.velocity = new Vector2(baseVelocity, _playerBody.velocity.y);
        }
    }
    public void CallWalkSFX()
    {
        AudioController.Instance.PlayWalkSFX();
    }

    private void TwirlSFXLoop()
    {
        bool isTwirling = IsGliding();
        if (isTwirling && !_wasTwirling)
        {
            AudioController.Instance.PlayTwirlSFX();
            twirlFX.Play();
        }

        if (!isTwirling && _wasTwirling)
        {
            AudioController.Instance.StopTwirlSFX();
            twirlFX.Stop();
        }

        _wasTwirling = isTwirling;
    }
    private void SlideSFXLoop()
    {
        bool isSliding = IsWallSliding();
        if (isSliding && !_wasSliding)
        {
            AudioController.Instance.PlaySlideSFX();
        }

        if (!isSliding && _wasSliding)
        {
            AudioController.Instance.StopSlideSFX();
        }

        _wasSliding = isSliding;
    }

    private void _ApplyGravity()
    {
        if (currentState == STATE.Falling)
        {
            if (IsGliding())
            {
                // Reduced gravity while gliding
                _playerBody.gravityScale = glideGravity;

                // Prevent the player from falling faster than the glide speed
                _playerBody.velocity = new Vector2(
                    _playerBody.velocity.x,
                    Mathf.Max(_playerBody.velocity.y, -glideMaxFallSpeed)
                );

            }

            else
            {
                bool fastFalling = _fastFallAction.IsPressed();

                // Normal falling physics
                _playerBody.gravityScale = gravity * fallSpeedMultiplier;

                _playerBody.velocity = new Vector2(
                    _playerBody.velocity.x,
                    Mathf.Max(_playerBody.velocity.y, fastFalling ? -fastFallSpeed : -maxFallSpeed)
                );

            }
        }
        else if (currentState == STATE.WallSliding)
        {
            if (_playerBody.velocity.y <= -wallSlideSpeed) // Player is on the wall and falling
            {
                _playerBody.gravityScale = 0f;
                _playerBody.velocity = new Vector2(_playerBody.velocity.x, -wallSlideSpeed);
            }
            else // Player is on the wall but ascending i.e. jumped from ground next to the wall, proceed as regular jump
            {
                _playerBody.gravityScale = gravity * fallSpeedMultiplier;
            }
        }
        else
        {
            // Reset gravity when grounded
            _playerBody.gravityScale = gravity;
        }

    }

    public void Jump()
    {
        // Capture the key press in Update, then handle physics in FixedUpdate.
        if (jumpPressed)
        {
            jumpPressed = false;
            jumpBufferCounter = jumpBufferTime;

            // A tightrope can claim the press for a timed boost
            if (JumpInterceptor != null && JumpInterceptor())
            {
                jumpBufferCounter = 0f;
            }

        }

        if (jumpBufferCounter > 0f)
        {
            bool canRegularJump = currentState == STATE.Grounded || coyoteTimeCounter >= 0f;

            if (canRegularJump) // Check for regular ground jump
            {
                RegularJump();
                FinishJump();
            }
            else if (currentState == STATE.WallSliding) // Check for wall jump
            {
                WallJump();
                FinishJump();
            }
            // Gives coyote time on the first jump; double jumps work normally.
            else if (jumpsRemaining > 0) // Check for double jump/first jump off a ledge
            {
                RegularJump();
                FinishJump();
                doubleJumpFX.Play();
                coyoteTimeCounter = 0f;
            }

            else
            {
                jumpBufferCounter -= Time.fixedDeltaTime;
            }
        }

        // Holding Space tells Movement that the player wants to glide
        SetGliding(_jumpAction.IsPressed());
    }

    private void RegularJump()
    {
        _playerBody.velocity = new Vector2(_playerBody.velocity.x, jumpPower);
        jumpsRemaining--;
        animator.SetTrigger("jump"); // Wall jumps use their own trigger, so only set this here
    }

    private void FinishJump()
    {
        currentState = STATE.Falling;
        coyoteTimeCounter = 0f;
        animator.SetBool("isGrounded", false);
        AudioController.Instance.PlayJumpSFX();
        jumpBufferCounter = 0f;
    }

    public void WallJump()
    {
        animator.SetBool("isSliding", false);
        animator.SetTrigger("wallJump");
        float jumpDirection = isFacingRight ? -1f : 1f; // Opposite direction of wall
        _playerBody.velocity = new Vector2(wallJumpPower.x * jumpDirection, wallJumpPower.y);
        wallJumpLockTimer = wallJumpLockTime; // Reset wall jump duration
        wallSlideCooldownTimer = wallSlideCooldown;
        if (jumpDirection != transform.localScale.x) // Flip character direction
        {
            isFacingRight = !isFacingRight;
            Vector3 ls = transform.localScale;
            ls.x *= -1f;
            transform.localScale = ls;
        }
        dustFX.Play();
    }

    public void Bounce(float bounceVelocity)
    {
        currentState = STATE.Falling;
        animator.SetBool("isGrounded", false);
        animator.SetTrigger("jump");

        _playerBody.velocity = new Vector2(_playerBody.velocity.x, bounceVelocity);
        // Treat a bounce as a normal jump, reset coyote time
        jumpsRemaining = maxJumps - 1;
        coyoteTimeCounter = 0f;
        jumpBufferCounter = 0f;

        dustFX.Play();
    }

    public void LaunchFromTightrope(float launchVelocity, bool playJumpAnimation = true)
    {
        // Force the player into the air
        currentState = STATE.Falling;
        animator.SetBool("isGrounded", false);

        // Guaranteed upward velocity
        _playerBody.velocity = new Vector2(_playerBody.velocity.x, launchVelocity);

        // Give the player their air jumps after being launched
        jumpsRemaining = maxJumps - 1;

        // Prevent old grounded/coyote state from interfering
        coyoteTimeCounter = 0f;
        jumpBufferCounter = 0f;

        if (playJumpAnimation)
        {
            animator.SetTrigger("jump");
            tightropeChargeFX.Stop();
            tightropeLaunchFX.Play();
        }
    }

    public void SetGliding(bool gliding)
    {
        WantsToGlide = gliding; //called by Jump.cs 
    }

    private bool IsGliding()
    {
        return WantsToGlide
        && currentState == STATE.Falling
        && _playerBody.velocity.y < 0; // makes sure that glide only activates when the player is actually moving downwards

    }

    private bool IsWallSliding()
    {
        Vector2 offset = new Vector2(wallCheckOffset.x * Mathf.Sign(transform.localScale.x), wallCheckOffset.y);
        return Physics2D.OverlapBox(wallCheckPos.position + (Vector3)offset, wallCheckSize, 0f, wallLayer); // Check if colliding with wall
    }

    private void WallSlide()
    {
        if (wallSlideCooldownTimer > 0)
        {
            wallSlideCooldownTimer -= Time.deltaTime;
            if (currentState == STATE.WallSliding) currentState = STATE.Falling;
            animator.SetBool("isSliding", false);
        }
        else
        {
            if (IsWallSliding() && currentState != STATE.Grounded)
            {
                if (currentState != STATE.WallSliding) animator.SetTrigger("wallStick");
                currentState = STATE.WallSliding;
                jumpsRemaining = maxJumps - 1; // Reset to jump counter - 1
                _playerBody.velocity = new Vector2(_playerBody.velocity.x, Mathf.Clamp(_playerBody.velocity.y, -wallSlideSpeed, float.MaxValue)); // Control sliding speed
                animator.SetBool("isSliding", true);
                dustFX.Play();
            }
            else if (currentState == STATE.WallSliding)
            {
                currentState = STATE.Falling;
                animator.SetBool("isSliding", false);
            }
        }

    }

    private void groundCheck()
    {
        // Overlaps is calculated with an invisible box, not an invisible ray
        Vector2 offset = new Vector2(groundCheckOffset.x * Mathf.Sign(transform.localScale.x), groundCheckOffset.y);
        if (Physics2D.OverlapBox(groundCheckPos.position + (Vector3)offset, groundCheckSize, 0, groundLayer) && _playerBody.velocity.y <= 0.1f)
        {
            // Only change to Grounded if it wasn't already to avoid jump count errors
            if (currentState != STATE.Grounded)
            {
                animator.SetBool("isGrounded", true);
                animator.SetBool("isSliding", false); // Landing while sliding down a wall
                currentState = STATE.Grounded;  // fixes animator issues
                jumpsRemaining = maxJumps;
                coyoteTimeCounter = coyoteTime;
                dustFX.Play();
                AudioController.Instance.PlayLandSFX();
            }
        }
        else
        {
            if (currentState == STATE.Grounded) // Player doesn't overlap with ground but state says grounded? Fix state
            {
                animator.SetBool("isGrounded", false);  // fixes animator issues
                currentState = STATE.Falling;
            }
            // Avoid repeatedly assigning the same value to a variable every tick
            coyoteTimeCounter -= Time.fixedDeltaTime; // Update every tick
        }
    }

    // When the player is about to fall just past the edge of a platform they are steering towards,
    // nudge them sideways so they land on it instead.
    private void EdgeSnap()
    {
        bool isFallingInAir = currentState == STATE.Falling && _playerBody.velocity.y < 0f;
        if (edgeSnapDistance <= 0f || !isFallingInAir || _horizontalInput == 0f)
        {
            return;
        }

        Vector2 snapOffset = Vector2.right * Mathf.Sign(_horizontalInput) * edgeSnapDistance;
        Vector2 boxCenter = _playerCollider.bounds.center;
        Vector2 boxSize = _playerCollider.bounds.size;
        // Look two physics steps ahead so a fast fall can't skip past the platform top unnoticed
        float lookAheadDistance = -_playerBody.velocity.y * Time.fixedDeltaTime * 2f;

        // The player is already going to land on something, so no help is needed
        if (Physics2D.BoxCast(boxCenter, boxSize, 0f, Vector2.down, lookAheadDistance, groundLayer))
        {
            return;
        }

        // Never snap through a wall or into the side of a platform (this also covers the destination)
        if (Physics2D.BoxCast(boxCenter, boxSize, 0f, snapOffset, edgeSnapDistance, groundLayer | wallLayer))
        {
            return;
        }

        // Only snap if a platform is about to be under the player once nudged. Since this only looks a
        // short way down, it ignores platforms far below, and it never sees platforms above the player.
        if (Physics2D.BoxCast(boxCenter + snapOffset, boxSize, 0f, Vector2.down, lookAheadDistance, groundLayer))
        {
            _playerBody.position += snapOffset;
        }
    }

    private void Flip()
    {
        if (wallJumpLockTimer > 0f) return;
        if ((isFacingRight && _horizontalInput < 0) || (!isFacingRight && _horizontalInput > 0))
        {
            isFacingRight = !isFacingRight;
            Vector3 ls = transform.localScale;
            ls.x *= -1f;
            transform.localScale = ls;

            if (currentState == STATE.Grounded)
            {
                dustFX.Play();
            }
        }
    }

    public void playDeathFX()
    {
        deathFX.Play();
    }

    public void playTightropeChargeFX(float particleSpeed)
    {
        var tightropeEm = tightropeChargeFX.emission;

        // Customize the speed (fudged using rate over time) based on boost phase
        tightropeEm.rateOverTime = particleSpeed;

        tightropeChargeFX.Play();
    }

    public void stopTightropeChargeFX()
    {
        tightropeChargeFX.Stop();
    }

    public void setSquashAnimation(bool isSquashing)
    {
        animator.SetBool("isSquashing", isSquashing);
    }
    private void OnDrawGizmosSelected()
    {
        // Draws a bounding box for the ground detection collider
        // You can turn this off by deselcting Gizmos in the Scene view

        // Ground check gizmo
        Vector2 groundOffset = new Vector2(groundCheckOffset.x * Mathf.Sign(transform.localScale.x), groundCheckOffset.y);
        Gizmos.color = Color.white;
        Gizmos.DrawWireCube(groundCheckPos.position + (Vector3)groundOffset, groundCheckSize);

        // Wall check gizmo
        Vector2 wallOffset = new Vector2(wallCheckOffset.x * Mathf.Sign(transform.localScale.x), wallCheckOffset.y);
        Gizmos.color = Color.blue;
        Gizmos.DrawWireCube(wallCheckPos.position + (Vector3)wallOffset, wallCheckSize);
    }
}