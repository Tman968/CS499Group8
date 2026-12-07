using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System.Collections.Generic;

/// <summary>
/// Reads one player's controls and moves their wizard.
///
/// Controls are assigned by how many gamepads are plugged in (see Start): Player 1 on WASD + mouse
/// or the first gamepad, Player 2 on the arrow keys or a gamepad. Input is read in Update; the
/// movement itself runs in FixedUpdate with traction: snappy on stone, sliding on frost and ice,
/// carried along by wind and blasts (ElementStatus drift) and lifted by updrafts.
///
/// Attacks: the starting orb staff fires one orb per press (WandShooter). A crafted elemental
/// staff pours while the attack is held; WandCaster reads AttackHeld and AimPoint from here, and
/// WandBelt reads WeaponSlotPicked and WeaponCycle to swap weapons. This runs before both
/// (DefaultExecutionOrder), so they always see this frame's input.
/// </summary>
[DefaultExecutionOrder(-50)]
public class PlayerMovement : MonoBehaviour
{
    [Header("Movement Settings")]
    public float moveSpeed = 8f;
    public float jumpForce = 12f;

    [Header("Traction")]
    [Tooltip("How fast the wizard reaches walking speed on solid ground (units/s^2). High, so control stays snappy.")]
    public float groundAcceleration = 90f;
    [Tooltip("Steering in the air (units/s^2).")]
    public float airAcceleration = 45f;
    [Tooltip("Traction on frost and ice (units/s^2). Low, so the wizard slides and overshoots.")]
    public float iceAcceleration = 7f;
    [Tooltip("How fast solid ground stops a shove from wind or a blast (fraction per second). Ice doesn't.")]
    public float groundDriftDamping = 7f;
    [Tooltip("Lift from wind and updrafts stops adding upward speed past this (units/s).")]
    public float maxLiftSpeed = 9f;

    private Rigidbody2D rb;
    private WizardAnimator wizard;
    private WandShooter shooter;
    private WandBelt belt;
    private PlayerCrosshair crosshair;
    private PlayerHealth health;
    private ElementStatus status;
    private bool isGrounded = true;
    private float moveInput;
    private bool jumpQueued;
    private float walkVelocity;
    private readonly RaycastHit2D[] groundHits = new RaycastHit2D[4];
    private bool wasGrounded = true;
    private float fallSpeed;    // fastest downward speed since leaving the ground, for the landing sound
    private bool mouseAttackHeld;
    private bool padClickOnHud;
    private bool mouseAiming;

    // Read by CameraFollow to track the height of the ground the player is standing on.
    public bool IsGrounded => isGrounded;

    /// <summary>True while the feet are on solid ground this physics step (not just since the last landing).</summary>
    public bool OnGround { get; private set; }

    /// <summary>True while standing on frost, an ice sheet or an ice block.</summary>
    public bool OnIce { get; private set; }

    /// <summary>The attack was pressed this frame (the orb staff fires on this).</summary>
    public bool AttackPressed { get; private set; }

    /// <summary>The attack is held down (an elemental staff pours while this is true).</summary>
    public bool AttackHeld { get; private set; }

    /// <summary>Weapon slot picked this frame: 0 the orb staff, 1-4 the fire, ice, lightning and wind staffs; -1 for none.</summary>
    public int WeaponSlotPicked { get; private set; } = -1;

    /// <summary>-1 or +1 to step through the weapons this frame, 0 for none.</summary>
    public int WeaponCycle { get; private set; }

    /// <summary>True when this player is on WASD + mouse, so the HUD can show the number keys.</summary>
    public bool UsesMainKeyboard => !useArrowKeys && (!useGamepad || IsSinglePlayerHybridP1);

    [Header("Player Assignment")]
    [Tooltip("Check this if this script instance represents Player 2.")]
    public bool isPlayerTwo = false;

    [Header("Controls Setup")]
    [Tooltip("Check this box on Player 2's script component so they use Arrow Keys instead of WASD (if using keyboard)")]
    public bool useArrowKeys = false;

    [Header("Controller Setup (PS4 / Xbox)")]
    [Tooltip("Check this to use a connected Gamepad instead of keyboard keys for this player.")]
    public bool useGamepad = false;

    [Tooltip("0 for the first plugged-in controller, 1 for the second controller.")]
    public int gamepadIndex = 0;

    private static List<PlayerMovement> activePlayers = new List<PlayerMovement>();
    private static bool isLoadingGameOver = false;

    private bool IsSinglePlayerHybridP1 =>
        !isPlayerTwo && !GameModeManager.IsMultiplayer && Gamepad.all.Count == 1;

    private void OnEnable()
    {
        // Reset the game-over flag when a new set of players becomes active.
        if (activePlayers.Count == 0)
        {
            isLoadingGameOver = false;
        }

        if (!activePlayers.Contains(this))
        {
            activePlayers.Add(this);
        }
    }

    private void OnDisable()
    {
        activePlayers.Remove(this);
    }

    void Start()
    {
        rb = GetComponent<Rigidbody2D>();
        wizard = GetComponent<WizardAnimator>();
        shooter = GetComponent<WandShooter>();
        belt = GetComponent<WandBelt>();
        crosshair = GetComponent<PlayerCrosshair>();
        health = GetComponent<PlayerHealth>();
        status = GetComponent<ElementStatus>();

        // No friction, so running into the side of a platform after a missed jump slides you
        // down it instead of pinning you to the wall. Movement sets velocity directly, so this
        // doesn't make the ground slippery.
        var slippery = new PhysicsMaterial2D("PlayerNoFriction")
        {
            friction = 0f,
            bounciness = 0f
        };

        foreach (var playerCollider in GetComponents<Collider2D>())
        {
            playerCollider.sharedMaterial = slippery;
        }

        // --- AUTOMATIC CONTROLLER & PLAYER ASSIGNMENT LOGIC ---
        int controllerCount = Gamepad.all.Count;

        if (controllerCount == 0)
        {
            // 0 Controllers: Player 1 uses keyboard, Player 2 uses arrow keys.
            if (!isPlayerTwo)
            {
                useGamepad = false;
                useArrowKeys = false;
            }
            else
            {
                useGamepad = false;
                useArrowKeys = true;
            }
        }
        else if (controllerCount == 1)
        {
            // 1 Controller:
            // - Single-Player P1: enables gamepad 0 while also allowing keyboard/mouse in Update().
            // - Multiplayer: Player 1 uses keyboard, Player 2 uses Gamepad 0.
            if (!isPlayerTwo)
            {
                if (!GameModeManager.IsMultiplayer)
                {
                    useGamepad = true;
                    gamepadIndex = 0;
                    useArrowKeys = false;
                }
                else
                {
                    useGamepad = false;
                    useArrowKeys = false;
                }
            }
            else
            {
                useGamepad = true;
                gamepadIndex = 0;
            }
        }
        else
        {
            // 2 or more Controllers: Player 1 uses Gamepad 0, Player 2 uses Gamepad 1.
            if (!isPlayerTwo)
            {
                useGamepad = true;
                gamepadIndex = 0;
            }
            else
            {
                useGamepad = true;
                gamepadIndex = 1;
            }
        }
    }

    void Update()
    {
        // Check whether all players have died.
        CheckAllPlayersDead();

        AttackPressed = false;
        AttackHeld = false;
        WeaponSlotPicked = -1;
        WeaponCycle = 0;
        mouseAiming = false;

        // Do not allow a dead player to move.
        if (health != null && health.IsDead)
        {
            moveInput = 0f;
            return;
        }

        if (rb == null)
            return;

        moveInput = 0f;
        bool jumpPressed = false;

        // --- GAMEPAD INPUT ---
        if (useGamepad)
        {
            Gamepad pad = null;

            if (Gamepad.all.Count > gamepadIndex)
            {
                pad = Gamepad.all[gamepadIndex];
            }
            else if (Gamepad.current != null)
            {
                pad = Gamepad.current;
            }

            if (pad != null)
            {
                float stickX = pad.leftStick.x.ReadValue();

                if (Mathf.Abs(stickX) >= 0.2f)
                {
                    moveInput = Mathf.Sign(stickX);
                }

                if (pad.buttonSouth.wasPressedThisFrame)
                {
                    jumpPressed = true;
                }

                // Pulling the trigger with the crosshair on this player's HUD equips the staff or
                // drops the material under it, like a mouse click, and isn't an attack until let go.
                if (pad.rightTrigger.wasPressedThisFrame)
                {
                    padClickOnHud = crosshair != null && crosshair.TryClickHud();
                    if (!padClickOnHud) AttackPressed = true;
                }

                if (!pad.rightTrigger.isPressed)
                {
                    padClickOnHud = false;
                }
                else if (!padClickOnHud)
                {
                    AttackHeld = true;
                }

                // Bumpers step through the staffs this player has.
                if (pad.leftShoulder.wasPressedThisFrame) WeaponCycle = -1;
                if (pad.rightShoulder.wasPressedThisFrame) WeaponCycle = 1;
            }
        }

        // --- KEYBOARD INPUT (Primary or Hybrid Single-Player P1) ---
        if (!useGamepad || IsSinglePlayerHybridP1)
        {
            var keyboard = Keyboard.current;
            var mouse = Mouse.current;

            if (keyboard != null)
            {
                if (useArrowKeys)
                {
                    if (keyboard.leftArrowKey.isPressed)
                        moveInput = -1f;

                    if (keyboard.rightArrowKey.isPressed)
                        moveInput = 1f;

                    if (keyboard.upArrowKey.wasPressedThisFrame)
                        jumpPressed = true;

                    // Numpad 1-5 pick a staff; Right Shift steps to the next one.
                    if (keyboard.numpad1Key.wasPressedThisFrame) WeaponSlotPicked = 0;
                    if (keyboard.numpad2Key.wasPressedThisFrame) WeaponSlotPicked = 1;
                    if (keyboard.numpad3Key.wasPressedThisFrame) WeaponSlotPicked = 2;
                    if (keyboard.numpad4Key.wasPressedThisFrame) WeaponSlotPicked = 3;
                    if (keyboard.numpad5Key.wasPressedThisFrame) WeaponSlotPicked = 4;
                    if (keyboard.rightShiftKey.wasPressedThisFrame) WeaponCycle = 1;
                }
                else
                {
                    if (keyboard.aKey.isPressed)
                        moveInput = -1f;

                    if (keyboard.dKey.isPressed)
                        moveInput = 1f;

                    if (keyboard.wKey.wasPressedThisFrame)
                        jumpPressed = true;

                    // 1 is the orb staff, 2-5 the fire, ice, lightning and wind staffs; Q/E and
                    // the mouse wheel step through the ones this player has.
                    if (keyboard.digit1Key.wasPressedThisFrame) WeaponSlotPicked = 0;
                    if (keyboard.digit2Key.wasPressedThisFrame) WeaponSlotPicked = 1;
                    if (keyboard.digit3Key.wasPressedThisFrame) WeaponSlotPicked = 2;
                    if (keyboard.digit4Key.wasPressedThisFrame) WeaponSlotPicked = 3;
                    if (keyboard.digit5Key.wasPressedThisFrame) WeaponSlotPicked = 4;
                    if (keyboard.qKey.wasPressedThisFrame) WeaponCycle = -1;
                    if (keyboard.eKey.wasPressedThisFrame) WeaponCycle = 1;
                    if (mouse != null)
                    {
                        var scroll = mouse.scroll.ReadValue().y;
                        if (scroll > 0.5f) WeaponCycle = -1;
                        else if (scroll < -0.5f) WeaponCycle = 1;
                    }
                }

                // A click that starts on the HUD isn't an attack.
                bool clickedWorld =
                    mouse != null &&
                    mouse.leftButton.wasPressedThisFrame &&
                    (EventSystem.current == null ||
                    !EventSystem.current.IsPointerOverGameObject());

                if (mouse != null)
                {
                    if (clickedWorld) mouseAttackHeld = true;
                    if (!mouse.leftButton.isPressed) mouseAttackHeld = false;
                }

                if (keyboard.spaceKey.wasPressedThisFrame || clickedWorld)
                {
                    AttackPressed = true;
                }

                if (keyboard.spaceKey.isPressed || mouseAttackHeld)
                {
                    AttackHeld = true;
                }

                mouseAiming = mouseAttackHeld && !useArrowKeys;
            }
        }

        // --- JUMP --- (applied in FixedUpdate with the rest of the movement)
        if (jumpPressed && isGrounded && (status == null || !status.IsStunned))
        {
            jumpQueued = true;
        }

        // --- ORB STAFF ATTACK --- (crafted elemental staffs pour instead: see WandCaster)
        bool orbStaffInHand = belt == null || belt.StaffInHand;

        if (AttackPressed &&
            orbStaffInHand &&
            wizard != null &&
            shooter != null &&
            Camera.main != null &&
            (status == null || !status.IsStunned))
        {
            shooter.FireAt(AimPoint());
        }

        // --- FALL DEATH CHECK ---
        if (transform.position.y <= -8 &&
            health != null &&
            !health.IsDead)
        {
            health.DieFromFalling();
        }
    }

    /// <summary>
    /// Where this player is aiming, in world space: the mouse while attacking with it, else this
    /// player's crosshair, else straight ahead of the wizard.
    /// </summary>
    public Vector2 AimPoint()
    {
        var cam = Camera.main;
        var mouse = Mouse.current;
        if (mouseAiming && cam != null && mouse != null)
        {
            Vector3 screen = mouse.position.ReadValue();
            screen.z = -cam.transform.position.z;
            return cam.ScreenToWorldPoint(screen);
        }

        if (crosshair != null)
        {
            return crosshair.GetAimWorldPosition();
        }

        float facing = wizard != null && !wizard.FacingRight ? -1f : 1f;
        var from = wizard != null ? (Vector2)wizard.WeaponTip() : (Vector2)transform.position;
        return from + new Vector2(facing * 10f, 0f);
    }

    void FixedUpdate()
    {
        if (rb == null) return;

        var dt = Time.fixedDeltaTime;
        var v = rb.linearVelocity;
        var drift = status != null ? status.Drift : 0f;
        var dead = health != null && health.IsDead;

        // What the wizard is standing on decides how much grip he has.
        var grounded = CheckGround(out var feet);
        var surface = grounded ? SurfaceGrid.Probe(feet) : default;
        OnIce = grounded && surface.slippery;
        OnGround = grounded;

        // Landing: a soft step down, a thump, or a heavy crunch after a long fall.
        if (!grounded) fallSpeed = Mathf.Max(fallSpeed, -v.y);
        else if (!wasGrounded && !dead)
        {
            if (fallSpeed > 15f) Sfx.Play("land_heavy", feet);
            else if (fallSpeed > 4f) Sfx.Play("land", feet, Mathf.InverseLerp(4f, 15f, fallSpeed) * 0.6f + 0.4f);
            else if (fallSpeed > 1f) Sfx.Footstep(feet, 0.7f);
            fallSpeed = 0f;
        }
        wasGrounded = grounded;

        // Walking is tracked apart from drift (wind, blasts), so a gust can carry the wizard along
        // without his own steering cancelling it out. Solid ground soon stops a shove; ice doesn't.
        walkVelocity = v.x - drift;
        if (status != null && grounded && !OnIce) status.DampDrift(groundDriftDamping, dt);
        var control = dead ? 0f : status != null ? status.MoveMultiplier : 1f;
        var target = moveInput * moveSpeed * control;
        var accel = !grounded ? airAcceleration : OnIce ? iceAcceleration : groundAcceleration;
        if (control <= 0f && grounded && !OnIce) accel = groundAcceleration * 0.5f;
        walkVelocity = Mathf.MoveTowards(walkVelocity, target, accel * dt);
        v.x = walkVelocity + drift;

        if (dead) v.x = 0f;

        if (jumpQueued)
        {
            jumpQueued = false;
            if (!dead)
            {
                v.y = jumpForce;
                isGrounded = false; // Prevent mid-air jumping
                Sfx.Play("jump", feet);
            }
        }

        // Updrafts, gusts and wand recoil push up and down.
        if (status != null)
        {
            var lift = status.ConsumeLift();
            if (lift > 0f) lift = Mathf.Min(lift, Mathf.Max(0f, maxLiftSpeed - v.y));
            v.y += lift;
        }

        rb.linearVelocity = v;
    }

    // A short cast down from the bottom of the collider for solid ground.
    bool CheckGround(out Vector2 feet)
    {
        var col = GetComponent<Collider2D>();
        var bounds = col.bounds;
        feet = new Vector2(bounds.center.x, bounds.min.y);
        if (!col.enabled || rb.linearVelocity.y > 0.5f) return false;
        var filter = new ContactFilter2D { useTriggers = false };
        var n = Physics2D.BoxCast(new Vector2(bounds.center.x, bounds.min.y + 0.1f), new Vector2(bounds.size.x * 0.8f, 0.05f),
                                  0f, Vector2.down, filter, groundHits, 0.15f);
        for (var i = 0; i < n; i++)
        {
            if (groundHits[i].rigidbody == rb || groundHits[i].normal.y < 0.5f) continue;
            return true;
        }
        return false;
    }

    // Checks whether every active player has died.
    private static void CheckAllPlayersDead()
    {
        if (isLoadingGameOver || activePlayers.Count == 0)
            return;

        bool foundAlivePlayer = false;

        foreach (var player in activePlayers)
        {
            if (player == null)
                continue;

            PlayerHealth playerHealth =
                player.GetComponent<PlayerHealth>();

            // A player without a PlayerHealth component is treated as alive.
            if (playerHealth == null || !playerHealth.IsDead)
            {
                foundAlivePlayer = true;
                break;
            }
        }

        // Only load the GameMenu when no active player is alive.
        if (!foundAlivePlayer)
        {
            isLoadingGameOver = true;

            if (ScoreManager.Instance != null)
            {
                ScoreManager.Instance.SaveHighScore();
                ScoreManager.Instance.ReportCompletedRun();
            }

            SceneManager.LoadScene("GameMenu");
        }
    }

    // Detects when the player lands on a surface.
    void OnCollisionEnter2D(Collision2D collision)
    {
        foreach (ContactPoint2D contact in collision.contacts)
        {
            if (contact.normal.y > 0.5f)
            {
                isGrounded = true;
                break;
            }
        }
    }
}
